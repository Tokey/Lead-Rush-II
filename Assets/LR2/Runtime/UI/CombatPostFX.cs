using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.UI
{
    /// <summary>
    /// Screen-space damage feedback through HDRP post: red vignette + chromatic punch on hits, desaturation at low
    /// health, near-miss suppression flicker. Builds its own high-priority runtime Volume.
    /// <para>
    /// B272 (user 12-16: "darken and blur and decolor the vision when killed"): when the own soldier dies, the picture loses its
    /// light, its sharpness and its colour. The blow comes within two tenths of a second, then the view sinks on, with the last
    /// beats of the heart in it, until the killcam cuts in (one second later) or the soldier is back. No two deaths are the same.
    /// Off in scripted runs, so that their pictures stay comparable (<c>-lr2DeathVision</c> switches it on there).
    /// </para>
    /// </summary>
    public class CombatPostFX : MonoBehaviour
    {
        [SerializeField] private float hitVignette = 0.42f;
        [SerializeField] private float hitAberration = 0.6f;
        [SerializeField] private float lowHealthDesaturation = -55f;
        [SerializeField] private float suppressionVignette = 0.18f;

        private Volume _volume;
        private Vignette _vignette;
        private ChromaticAberration _aberration;
        private ColorAdjustments _color;
        private MotionBlur _motionBlur;
        private FilmGrain _filmGrain;
        private Combatant _player;
        private float _hit, _suppression;
        private float _appliedVig = -1f, _appliedAb = -1f, _appliedSat = float.NaN, _appliedContrast = -1f;

        // ------------------------------------------------------------------ B272: the view of the dead
        private static readonly float[] BeatAt = { 0.40f, 1.18f, 2.15f, 3.4f };
        private static readonly float[] BeatSize = { 1f, 0.7f, 0.42f, 0.2f };
        private static readonly Color HitColor = new Color(0.45f, 0f, 0f);

        private DepthOfField _blur;
        private bool _deathVisionOn;
        private float _fall, _thud;           // how far the body is down (0..1), and the blow of the head on the floor
        private bool _landed;
        private float _deadMost;              // B300: the most the view was gone in this death (log)
        private float _ground;                // B303: 0..1 since the body hit the ground: the colour goes and the blur comes with it
        private LR2.Characters.SoldierController _dying;
        private float _deadFor = -1f;       // seconds since the own soldier died, -1 = alive or in the killcam
        private bool _sawReplay;
        private float _wake;                // 1 to 0 after the respawn: the eyes open again
        private float _deathSeed, _deathPace = 1f, _deathStrength = 1f;
        private float _appliedBlur = -1f, _appliedExposure = float.NaN;

        // hud28 (user 12-18 06:04 and 06:05, with a photo through an EOTech, the housing soft and the target sharp: "do a bit of dof like this
        // too", then "this is too much do less"): while aiming the eye is on the target, so what is close (the sight's housing,
        // the gun, the hands) goes a little out of focus, with the gun's own aiming blend. The mark of the sight is drawn after
        // the post effects (LR2SightMarks) and stays sharp. Near range: full blur closer than 0.12 m, none past 0.5 m; at most
        // 1.3 px of HDRP's near blur (the photo's is several times that). <c>-lr2AimBlur n</c> sets the most, 0 = off.
        private const float AimBlurFrom = 0.12f, AimBlurTo = 0.5f;
        private static float? s_aimBlurMax;
        private static float AimBlurMax => s_aimBlurMax ??= Mathf.Clamp(LR2RunFlags.Number("-lr2AimBlur", 1.3f), 0f, 8f);
        private float _appliedNear = -1f;

        /// <summary>0..1: how far the view of the own dead soldier has gone dark. 0 while alive, in the killcam and in scripted runs.</summary>
        public static float DeathVision { get; private set; }

        private void Awake()
        {
            s_last = this;
            var go = new GameObject("[LR2 Combat PostFX]");
            go.transform.SetParent(transform, false);
            _volume = go.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = 100f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "CombatPostFX (runtime)";
            _vignette = profile.Add<Vignette>(false);
            _vignette.color.Override(new Color(0.45f, 0f, 0f));
            _vignette.intensity.Override(0f);
            _vignette.smoothness.Override(0.85f);
            _vignette.active = false;
            _aberration = profile.Add<ChromaticAberration>(false);
            _aberration.intensity.Override(0f);
            _aberration.active = false;
            _color = profile.Add<ColorAdjustments>(false);
            _color.saturation.Override(0f);
            _color.contrast.Override(0f);
            _color.active = false;
            _deathVisionOn = !LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2DeathVision");
            if (_deathVisionOn)
            {
                _color.postExposure.Override(0f);
                _vignette.center.Override(new Vector2(0.5f, 0.5f));
                _blur = profile.Add<DepthOfField>(true);    // everything from the eye on is out of focus
                _blur.quality.levelAndOverride = (0, true);
                _blur.focusMode.value = DepthOfFieldMode.Manual;
                _blur.nearFocusStart.value = 0f;
                _blur.nearFocusEnd.value = 0f;
                _blur.farFocusStart.value = 0f;
                _blur.farFocusEnd.value = 0.4f;
                // User 12-17 20:46 on the first pictures: "the blur quality is shit why". A quarter of the render resolution with 6
                // samples turned a wide blur into squares (an eighth of the screen with DLSS at 50 %). Full resolution and the most
                // samples: the cost does not matter in the view of the dead.
                _blur.farSampleCount = 8;
                _blur.resolution = DepthOfFieldResolution.Full;
                _blur.highQualityFiltering = true;
                _blur.physicallyBased = false;
                _blur.active = false;
            }
            _motionBlur = profile.Add<MotionBlur>(false);
            _motionBlur.intensity.Override(0.25f);
            // 12-19 (user: "the game looks softer"): moving things still blur, but turning the view smears the whole picture for
            // a frame in a fast shooter. The camera's own turn is held to a trace of blur, its movement to a little.
            _motionBlur.specialCameraClampMode.Override(CameraClampMode.SeparateTranslationAndRotation);
            _motionBlur.cameraRotationVelocityClamp.Override(0.004f);
            _motionBlur.cameraTranslationVelocityClamp.Override(0.02f);
            _motionBlur.active = false;
            // 12-19 (user: "remove film grain."): this volume sits above every map, bodycam and menu volume (priority 100), so
            // a grain of 0 here takes the grain out of all of them, whatever an older saved setting or profile says.
            _filmGrain = profile.Add<FilmGrain>(false);
            _filmGrain.intensity.Override(0f);
            _filmGrain.active = true;
            // B300 (user 12-18: "i dont see the death blacoout effect anymore"): the volume's own instance, not sharedProfile.
            // SkyCloudMotion read .profile of every volume with a sharedProfile, which clones it; the death view then wrote to a
            // profile nobody rendered (the hud22 check in the player's game: the view got exposure 0.10 while this set -1.94).
            _volume.profile = profile;
            SyncSettingsEffects();
            LR2Settings.Changed += SyncSettingsEffects;
            GameEvents.Hit += OnHit;
            GameEvents.NearMiss += OnNearMiss;
            GunBloodFX.EnsureInstance();
        }

        private void OnDestroy()
        {
            DeathVision = 0f;
            if (LR2.World.LR2Bokeh.Instance != null) LR2.World.LR2Bokeh.Set(0f, 1f, 0f, 0f, 1f, 0f);   // B334: no blur left over
            LR2Settings.Changed -= SyncSettingsEffects;
            GameEvents.Hit -= OnHit;
            GameEvents.NearMiss -= OnNearMiss;
            if (_volume != null && _volume.HasInstantiatedProfile()) Destroy(_volume.profile);
        }

        private void SyncSettingsEffects()
        {
            if (_motionBlur != null)
            {
                bool on = LR2Settings.MotionBlur;
                _motionBlur.active = on;
                _motionBlur.intensity.value = on ? 0.25f : 0f;
            }
        }

        private void OnHit(HitEvent e)
        {
            if (_player != null && e.victim == _player && e.damage > 0f) _hit = Mathf.Min(1f, _hit + e.damage / 35f);
        }

        private void OnNearMiss(NearMissEvent e)
        {
            if (_player != null && e.listener == _player) _suppression = Mathf.Min(1f, _suppression + 0.35f);
        }

        private void Update()
        {
            if (_player == null) _player = Combatant.FindLocalPlayer();
            float dt = Time.unscaledDeltaTime;
            _hit = Mathf.MoveTowards(_hit, 0f, dt * 2.2f);
            _suppression = Mathf.MoveTowards(_suppression, 0f, dt * 1.2f);
            float health = _player != null && _player.Health != null ? _player.Health.Normalized : 1f;
            bool alive = _player == null || _player.IsAlive;
            float low = alive ? Mathf.Clamp01((0.5f - health) / 0.5f) : 1f;
            float beat = UpdateDeathVision(alive, dt);
            float dead = DeathVision;
            if (_deathVisionOn && !alive) low = 0f;     // the grade of the last health points gives way to the one below
            if (LR2.World.KillcamDirector.IsPlaying)
            {
                // B14.1: the replay is the killer's healthy view; the dead victim's red/grey low-health grade must not leak in
                low = 0f;
                _hit = 0f;
                _suppression = 0f;
            }

            float vigPulse = low > 0.25f && alive ? (0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * 5.2f)) : 1f;
            float vig = Mathf.Clamp01(_hit * hitVignette + low * 0.32f * vigPulse + _suppression * suppressionVignette);
            float ab = Mathf.Clamp01(_hit * hitAberration + _suppression * 0.25f + low * 0.08f);
            float sat = Mathf.Lerp(0f, lowHealthDesaturation, low);
            float contrast = Mathf.Lerp(0f, 12f, Mathf.Clamp01(_hit + low * 0.5f));
            if (_deathVisionOn)
            {
                float wake = _wake * _wake;
                float away = Mathf.Max(dead, wake * 0.5f);
                // the light goes late: at half of the way the picture has lost a third of its light, not half (the first test of
                // 12-17 was nearly black 0.6 s after the hit)
                float gone = Mathf.Pow(dead, 1.5f);
                vig = Mathf.Clamp01(Mathf.Max(vig * (1f - dead), gone * 0.56f + beat * 0.10f + wake * 0.22f));
                ab = Mathf.Clamp01(ab + (_deadFor >= 0f ? 0.65f * Mathf.Exp(-_deadFor / 0.30f) : 0f) * dead + dead * 0.10f);
                // B303 (user 12-18 03:3x: "the screen should go b/w once the player has hit the ground. the blur should aslo follow."):
                // until the body is down the colour only fades a little; when it hits the ground the picture turns black and white
                // within a third of a second, and the blur comes with it
                float bw = Mathf.Max(_ground, wake * 0.5f);
                sat = Mathf.Lerp(sat, -100f, Mathf.Max(bw, Mathf.Clamp01(away * 1.1f) * 0.35f));
                contrast = Mathf.Lerp(contrast, 16f, dead);
                // in HDRP's colours the red of the hit turns black with the light that goes
                if (vig != _appliedVig) _vignette.color.value = Color.Lerp(HitColor, Color.black, Mathf.Clamp01(away * 1.6f));
                // the field of view closes from the edges, and not evenly
                _vignette.center.value = new Vector2(0.5f + (Mathf.PerlinNoise(_deathSeed, Time.unscaledTime * 0.7f) - 0.5f) * 0.10f * dead,
                    0.5f + (Mathf.PerlinNoise(_deathSeed + 7.3f, Time.unscaledTime * 0.6f) - 0.5f) * 0.10f * dead);
                float exposure = -1.95f * _deathStrength * gone - 0.30f * beat - 1.0f * wake;
                float blur = Mathf.Clamp(2.5f * dead + 12f * _ground + 2.5f * beat + 5f * wake, 0f, 16f);
                if (Mathf.Abs(exposure) < 0.002f) exposure = 0f;
                if (blur < 0.05f) blur = 0f;
                if (exposure != _appliedExposure)
                {
                    _appliedExposure = exposure;
                    _color.postExposure.value = exposure;
                    _appliedSat = float.NaN;    // the component is switched below
                }
                float aim = 0f;
                if (alive && !LR2.World.KillcamDirector.IsPlaying && _player != null && AimBlurMax > 0f
                    && _player.TryGetComponent(out LR2.Characters.SoldierController sc) && sc.ActiveFirearm != null)
                    aim = Mathf.Clamp01(sc.ActiveFirearm.AdsEased);
                float near = AimBlurMax * aim * aim * (3f - 2f * aim) * (1f - dead);
                if (near < 0.02f) near = 0f;
                if (blur != _appliedBlur || Mathf.Abs(near - _appliedNear) > 0.01f || (near == 0f) != (_appliedNear == 0f))
                {
                    _appliedBlur = blur;
                    _appliedNear = near;
                    if (LR2.World.LR2Bokeh.Enabled)
                    {
                        // B334: the disc bokeh at half size instead of HDRP's depth of field (the death view lagged)
                        LR2.World.LR2Bokeh.Set(0f, 0.4f, blur, AimBlurFrom, AimBlurTo, near);
                        _blur.active = false;
                    }
                    else
                    {
                        _blur.farMaxBlur = blur;
                        _blur.nearMaxBlur = near;
                        _blur.nearFocusStart.value = near > 0f ? AimBlurFrom : 0f;
                        _blur.nearFocusEnd.value = near > 0f ? AimBlurTo : 0f;
                        _blur.active = blur > 0f || near > 0f;
                    }
                }
            }

            if (vig != _appliedVig)
            {
                _appliedVig = vig;
                _vignette.intensity.value = vig;
                _vignette.active = vig > 0.001f;
            }
            if (ab != _appliedAb)
            {
                _appliedAb = ab;
                _aberration.intensity.value = ab;
                _aberration.active = ab > 0.001f;
            }
            if (sat != _appliedSat || contrast != _appliedContrast)
            {
                _appliedSat = sat;
                _appliedContrast = contrast;
                _color.saturation.value = sat;
                _color.contrast.value = contrast;
                _color.active = Mathf.Abs(sat) > 0.01f || contrast > 0.05f || _color.postExposure.value != 0f;
            }
        }

        /// <summary>
        /// hud22 check (user 12-18: no blackout on death, no bullet trails in hud21; the values above are set, the picture does not
        /// show them): what the view camera really gets. The volumes HDRP blends for it, after their priority, and what came out.
        /// </summary>
        /// <summary>The check above for the picture runs (LR2PairShots "dying").</summary>
        public static void LogViewCheck() { if (s_last != null) s_last.LogWhatTheViewGets(); }
        private static CombatPostFX s_last;

        private void LogWhatTheViewGets()
        {
            try
            {
                var cam = Camera.main;
                if (cam == null) { Debug.Log("[LR2] Death view check: no view camera"); return; }
                var hd = cam.GetComponent<HDAdditionalCameraData>();
                var sb = new System.Text.StringBuilder();
                sb.Append(System.FormattableString.Invariant($"[LR2] Death view check: camera {cam.name} layer {cam.gameObject.layer} culling {cam.cullingMask:X} volume mask {(hd != null ? ((int)hd.volumeLayerMask).ToString("X") : "none")} anchor {(hd != null && hd.volumeAnchorOverride != null ? hd.volumeAnchorOverride.name : "camera")}, custom frame settings {(hd != null && hd.customRenderingSettings)}"));
                sb.Append(System.FormattableString.Invariant($"; post on {(hd == null || !hd.customRenderingSettings || hd.renderingPathCustomFrameSettings.IsEnabled(FrameSettingsField.Postprocess))}"));
                var hdc = HDCamera.GetOrCreate(cam);
                var stack = hdc != null ? hdc.volumeStack : null;
                if (stack != null)
                {
                    var ca = stack.GetComponent<ColorAdjustments>();
                    var dof = stack.GetComponent<DepthOfField>();
                    var vg = stack.GetComponent<Vignette>();
                    sb.Append(System.FormattableString.Invariant($"; the view gets: exposure {ca.postExposure.value:0.00}, saturation {ca.saturation.value:0}, blur {dof.farMaxBlur:0.0} ({dof.focusMode.value}), edge {vg.intensity.value:0.00}"));
                }
                foreach (var v in FindObjectsByType<Volume>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    var prof = v.HasInstantiatedProfile() ? v.profile : v.sharedProfile;
                    sb.Append(System.FormattableString.Invariant($" | {v.name}: priority {v.priority:0}, weight {v.weight:0.00}, global {v.isGlobal}, layer {v.gameObject.layer}, on {v.isActiveAndEnabled}"));
                    if (prof != null)
                        foreach (var c in prof.components)
                            if (c != null && c.active && (c is ColorAdjustments || c is DepthOfField || c is Vignette || c is ChromaticAberration || c is Exposure))
                                sb.Append(' ').Append(c.GetType().Name);
                }
                Debug.Log(sb.ToString());
            }
            catch (System.Exception e) { Debug.Log("[LR2] Death view check failed: " + e.Message); }
        }

        /// <summary>Moves <see cref="DeathVision"/> on and returns the beat of the heart in it (0 between the beats).</summary>
        private float UpdateDeathVision(bool alive, float dt)
        {
            bool replay = LR2.World.KillcamDirector.IsPlaying;
            if (!_deathVisionOn || _player == null || alive || replay)
            {
                // B300: one line per death in the player's log (user 12-18 03:04: "i dont see the death blacoout effect anymore")
                if (_deadFor >= 0f) LogWhatTheViewGets();
                if (_deadFor >= 0f)
                    Debug.Log(System.FormattableString.Invariant($"[LR2] Death view: ended after {_deadFor:0.00} s by {(replay ? "the killcam" : alive ? "the respawn" : "nothing")}, most {_deadMost:0.00}, light {_appliedExposure:0.00} stops, blur {_appliedBlur:0.0}, edge {_appliedVig:0.00}, grade on {_color.active}, volume on {_volume.isActiveAndEnabled}, weight {_volume.weight:0.00}, cameras {Camera.allCamerasCount}, view {(Camera.main != null ? Camera.main.name : "none")}"));
                if (replay) _sawReplay = true;
                else if (alive)
                {
                    if (_deadFor >= 0f || _sawReplay) _wake = 1f;
                    _sawReplay = false;
                }
                _deadFor = -1f;
                _ground = 0f;
                DeathVision = 0f;
                _wake = replay ? 0f : Mathf.MoveTowards(_wake, 0f, dt / 0.34f);
                return 0f;
            }
            _wake = 0f;
            if (_deadFor < 0f)
            {
                _deadFor = _sawReplay ? 4f : 0f;    // after the killcam the view is already gone
                _deadMost = 0f;
                _ground = _sawReplay ? 1f : 0f;
                Debug.Log(System.FormattableString.Invariant($"[LR2] Death view: starts{(_sawReplay ? " after the killcam" : "")}, death voice {LR2.Characters.PainVoice.OwnDeathVoiceSeconds:0.00} s"));
                _fall = _sawReplay ? 1f : 0f;
                _landed = _sawReplay;
                _thud = 0f;
                _dying = _player.GetComponent<LR2.Characters.SoldierController>();
                _deathSeed = Random.value * 100f;
                _deathPace = Random.Range(0.86f, 1.18f);
                _deathStrength = Random.Range(0.93f, 1.08f);
            }
            else _deadFor += dt;
            float t = _deadFor * _deathPace;
            float beat = 0f;
            for (int i = 0; i < BeatAt.Length; i++)
            {
                float x = (t - BeatAt[i]) / 0.13f;
                if (x > 0f) beat += BeatSize[i] * x * Mathf.Exp(1f - x);
            }
            // User 12-17 20:25: "not gradual. happens so fast doesnt feel like dying.... it sholuld feel like my soldier is dying and on
            // the floor. as the ragdol gets on the floor." The hit itself takes a twelfth of the view at once. A third goes with the
            // body on its way to the floor, the rest ebbs away over four seconds. The head meeting the floor is one more blow.
            float down = _dying != null && _dying.DeathFall > 0f ? _dying.DeathFall : Mathf.Clamp01(t / 0.9f);
            if (_dying != null && LR2.Characters.LR2Execution.TryGetVictimProgress(_dying, out float exP))
            {
                _ground = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1.0f, exP));
                DeathVision = Mathf.Clamp01(0.14f + 0.80f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.18f, 0.92f, exP)));
                _deadMost = Mathf.Max(_deadMost, DeathVision);
                return 0f;
            }
            _fall = Mathf.Max(_fall, Mathf.MoveTowards(_fall, down, dt * 2.4f));
            if (!_landed && _fall > 0.9f) { _landed = true; _thud = 1f; }
            if (_landed) _ground = Mathf.MoveTowards(_ground, 1f, dt / 0.3f);
            _thud = Mathf.MoveTowards(_thud, 0f, dt / 0.32f);
            float shock = 0.08f * (1f - Mathf.Exp(-t / 0.06f));
            // B288 (user 12-18: "do the dark grey thing till the sfx"): with the death voice the rest ebbs away over the groan, so the
            // picture is dark and grey just as the groan dies out, and stays so until the killcam; without a voice over four seconds
            float voice = LR2.Characters.PainVoice.OwnDeathVoiceSeconds;
            float ebb = voice > 0.3f ? _deadFor / voice : t / 4.0f;
            DeathVision = Mathf.Clamp01(shock + 0.32f * Mathf.SmoothStep(0f, 1f, _fall) + 0.60f * Mathf.SmoothStep(0f, 1f, ebb));
            _deadMost = Mathf.Max(_deadMost, DeathVision);
            return beat + _thud * _thud * 0.8f;
        }
    }
}
