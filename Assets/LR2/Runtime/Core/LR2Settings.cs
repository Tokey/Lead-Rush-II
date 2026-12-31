using System;
using UnityEngine;

namespace LR2.Core
{
    /// <summary>
    /// Player preferences (persisted in PlayerPrefs). UI menus write here; gameplay systems read and listen to
    /// <see cref="Changed"/>. Call <see cref="Apply"/> after editing to push engine-level settings.
    /// </summary>
    public static class LR2Settings
    {
        public static event Action Changed;

        private const string Prefix = "LR2.";

        public static float MouseSensitivity { get => GetF("v2.MouseSensitivity", 1.0f); set => SetF("v2.MouseSensitivity", Mathf.Clamp(value, 0.05f, 10f)); }
        public static float AdsSensitivityMultiplier { get => GetF("v2.AdsSens", 0.75f); set => SetF("v2.AdsSens", Mathf.Clamp(value, 0.1f, 2f)); }
        /// <summary>HORIZONTAL field of view in degrees (CoD/BF convention). Cameras need the vertical angle: use <see cref="VerticalFov"/>.</summary>
        public static float FieldOfView { get => GetF("FOV", 90f); set => SetF("FOV", Mathf.Clamp(value, 65f, 120f)); }

        /// <summary>Aspect ratio the horizontal FOV setting is measured on (16:9, like CoD and Battlefield).</summary>
        public const float FovReferenceAspect = 16f / 9f;

        /// <summary>
        /// Vertical camera angle for a HORIZONTAL FOV setting, using Hor+ scaling: the setting is measured on a 16:9 screen and the
        /// vertical angle is kept for every aspect ratio. Ultrawide screens therefore see more to the sides instead of getting a
        /// zoomed-in picture, and 16:9 screens are unchanged. <paramref name="aspect"/> is ignored on purpose (kept for callers).
        /// </summary>
        public static float VerticalFov(float horizontalDegrees, float aspect) =>
            Camera.HorizontalToVerticalFieldOfView(Mathf.Clamp(horizontalDegrees, 1f, 179f), FovReferenceAspect);
        public static bool InvertY { get => GetB("InvertY", false); set => SetB("InvertY", value); }
        /// <summary>Camera shake intensity 0..1 (shots, hits taken, near misses, reload jolts, landings). Default 1.</summary>
        public static float CameraShake { get => GetF("v3.CameraShake", 1f); set => SetF("v3.CameraShake", Mathf.Clamp01(value)); }
        /// <summary>View-camera anti-aliasing: 0 off, 1 FXAA, 2 SMAA, 3 TAA (default). Applied by ViewCameraQuality.</summary>
        public static int AntiAliasing { get => Mathf.Clamp(Mathf.RoundToInt(GetF("v3.AntiAliasing", 3f)), 0, 3); set => SetF("v3.AntiAliasing", Mathf.Clamp(value, 0, 3)); }
        /// <summary>HDRP upscaler mode: 0 Native (100%), 1 STP, 2 TAAU, 3 FSR 1.0, 4 DLSS (when plugin+RTX available), 5 FSR 2 (when plugin
        /// available), 6 Auto (B258: DLSS, else STP). Auto is the default for a player; the old default was Native, and native
        /// 3440x1440 with ray tracing ran at 24 frames per second on an RTX 3080. Handled by UpscalerBackend.</summary>
        public static int UpscalerMode
        {
            get => Mathf.Clamp(GetI("v3.Upscaler", LR2RunFlags.IsAutomatedRun ? 0 : (int)LR2UpscalerKind.Auto), 0, (int)LR2UpscalerKind.Auto);
            set => SetI("v3.Upscaler", Mathf.Clamp(value, 0, (int)LR2UpscalerKind.Auto));
        }
        /// <summary>B258: how far below the screen's resolution the upscaler starts: 0 Auto, 1 Quality (67 %), 2 Balanced (58 %), 3 Performance (50 %), 4 Ultra (33 %).</summary>
        public static int UpscalerQuality { get => Mathf.Clamp(GetI("v15.UpscalerQuality", 0), 0, 4); set => SetI("v15.UpscalerQuality", Mathf.Clamp(value, 0, 4)); }
        /// <summary>B258: 0 light (default: bounce light, sun shadows and reflections on smooth surfaces are ray traced), 1 full (reflections on
        /// every surface at full resolution and ray-traced ambient occlusion on top, about twice the cost).</summary>
        public static int RtQuality { get => Mathf.Clamp(GetI("v15.RtQuality", 0), 0, 1); set => SetI("v15.RtQuality", Mathf.Clamp(value, 0, 1)); }
        /// <summary>B260: most pictures shown for each rendered one, 1 (off) to 4. The generated pictures carry the newest rendered one on along
        /// its motion (LR2FramePresenter), so they add no delay. Windows player with Direct3D 12 only.</summary>
        public static int FrameGeneration { get => Mathf.Clamp(GetI("v17.FrameGen", 2), 1, 4); set => SetI("v17.FrameGen", Mathf.Clamp(value, 1, 4)); }
        /// <summary>B262: turns the finished picture to the newest mouse position right before it is shown.</summary>
        public static bool FrameWarp { get => GetB("v16.FrameWarp", true); set => SetB("v16.FrameWarp", value); }
        /// <summary>B261: NVIDIA Reflex Low Latency: 0 off, 1 on, 2 on + Boost (default; does nothing on other cards).</summary>
        public static int ReflexMode { get => Mathf.Clamp(GetI("v16.Reflex", 2), 0, 2); set => SetI("v16.Reflex", Mathf.Clamp(value, 0, 2)); }
        /// <summary>B388: the display follows the game (LR2GSync); frame generation and frame warp are off meanwhile. Does nothing where the driver has no G-Sync.</summary>
        public static bool GSync { get => GetB("v23.GSync", true); set => SetB("v23.GSync", value); }
        /// <summary>B259: real HDR output when Windows runs the display in HDR (LR2HdrOutput).</summary>
        public static bool HdrOutput { get => GetB("v16.Hdr", true); set => SetB("v16.Hdr", value); }
        /// <summary>B259: brightest spot the display can show, in nits. 0 = what the display reports, else 600.</summary>
        public static int HdrPeakNits { get => Mathf.Clamp(GetI("v16.HdrPeak", 0), 0, 4000); set => SetI("v16.HdrPeak", Mathf.Clamp(value, 0, 4000)); }
        /// <summary>B259: brightness of white paper and of the HUD, in nits. 0 = the same as white in Windows.</summary>
        public static int HdrPaperWhite { get => Mathf.Clamp(GetI("v16.HdrPaper", 0), 0, 400); set => SetI("v16.HdrPaper", Mathf.Clamp(value, 0, 400)); }
        /// <summary>Color-blind-safe hitmarker palette: 0 Standard, 1 Color-Blind Safe (HitmarkerPalette).</summary>
        public static int ColorBlindMode { get => Mathf.Clamp(GetI("v3.ColorBlind", 0), 0, 1); set => SetI("v3.ColorBlind", Mathf.Clamp(value, 0, 1)); }
        public static float MasterVolume { get => GetF("MasterVol", 0.9f); set => SetF("MasterVol", Mathf.Clamp01(value)); }
        public static float SfxVolume { get => GetF("SfxVol", 1f); set => SetF("SfxVol", Mathf.Clamp01(value)); }
        public static float MusicVolume { get => GetF("MusicVol", 0.55f); set => SetF("MusicVol", Mathf.Clamp01(value)); }
        public static float UiVolume { get => GetF("UiVol", 0.8f); set => SetF("UiVol", Mathf.Clamp01(value)); }
        /// <summary>Pre-B213 key: the quality index picked through the preset selector (it was an inverted mapping). Read only
        /// to migrate it into <see cref="GraphicsPreset"/>; the engine level now comes from <see cref="GraphicsPresetContract"/>.</summary>
        public static int QualityLevel { get => GetI("Quality", -1); set => SetI("Quality", value); }
        /// <summary>B213: LOW / MEDIUM / HIGH / ULTRA (0..3), mapped by name to Performant / Balanced / High Fidelity / High Fidelity
        /// with ray tracing. Old saves keep the label the player saw (their old Quality value was the preset index).</summary>
        public static int GraphicsPreset
        {
            get
            {
                int p = GetI("v13.GraphicsPreset", -1);
                if (p < 0) p = QualityLevel >= 0 ? Mathf.Clamp(QualityLevel, 0, 3) : 2;
                return Mathf.Clamp(p, 0, 3);
            }
            set => SetI("v13.GraphicsPreset", Mathf.Clamp(value, 0, 3));
        }
        /// <summary>B213: 0 physical sky (procedural clouds), 1 the map's CC0 HDRI sky. Command line: -lr2Sky Physical|Hdri.</summary>
        public static int SkyMode { get => Mathf.Clamp(GetI("v13.SkyMode", 1), 0, 1); set => SetI("v13.SkyMode", Mathf.Clamp(value, 0, 1)); }
        /// <summary>B213: global illumination (ray traced with DXR, screen-space otherwise where the quality level supports it).</summary>
        public static bool GlobalIllumination { get => GetB("v13.GlobalIllumination", true); set => SetB("v13.GlobalIllumination", value); }
        /// <summary>B213: ray-traced sun shadows when DXR is on.</summary>
        public static bool RtSunShadows { get => GetB("v13.RtSunShadows", true); set => SetB("v13.RtSunShadows", value); }
        /// <summary>B213: scale on the HDRI sky's lux (1 = the sky-to-sun ratio measured from the HDRI).</summary>
        public static float SkyBrightness { get => GetF("v13.SkyBrightness", 1f); set => SetF("v13.SkyBrightness", Mathf.Clamp(value, 0.25f, 3f)); }
        /// <summary>B238: strength of the runtime colour grade and lens layer (LR2LookDirector), 0 = off, 1 = full. Command line: -lr2NoLook, -lr2Look.</summary>
        public static float LookStrength { get => Mathf.Clamp01(GetF("v14.LookStrength", 1f)); set => SetF("v14.LookStrength", Mathf.Clamp01(value)); }
        /// <summary>B244: the extra flag zone visuals (cloth flag, progress ring, timer ring, world marker).</summary>
        public static bool FlagVisuals { get => GetB("v14.FlagVisuals", true); set => SetB("v14.FlagVisuals", value); }
        public static bool VSync { get => GetB("VSync", false); set => SetB("VSync", value); }
        public static int FrameRateLimit { get => GetI("FpsLimit", 0); set => SetI("FpsLimit", Mathf.Max(0, value)); }
        public static bool ShowFps { get => GetB("ShowFps", false); set => SetB("ShowFps", value); }
        public static bool MotionBlur { get => GetB("v2.MotionBlur", false); set => SetB("v2.MotionBlur", value); }
        public static bool FilmGrain { get => GetB("FilmGrain", true); set => SetB("FilmGrain", value); }
        private static int _botDebugHudCliOverride = -1;
        private static int? _cachedBotDebugHudMode;
        private static bool? _cachedMinimapBottom;

        /// <summary>B96 (user 11-19 00:13): BF6-style minimap at the bottom-left above the health bar (default); off = top-left.</summary>
        public static bool MinimapBottom
        {
            get => _cachedMinimapBottom ??= GetB("v5.MinimapBottom", true);
            set
            {
                _cachedMinimapBottom = value;
                SetB("v5.MinimapBottom", value);
            }
        }
        private static bool? _cachedMinimapNorthUp;
        private static int? _cachedMinimapZoom;

        /// <summary>
        /// B331 stage 3: the minimap keeps north up (on) or turns with the player (off, the default). A scripted run
        /// always starts from the default and never writes the player's choice, so a check or a bench picture cannot
        /// depend on what the player picked.
        /// </summary>
        public static bool MinimapNorthUp
        {
            get => _cachedMinimapNorthUp ??= !LR2RunFlags.IsAutomatedRun && GetB("v19.MinimapNorthUp", false);
            set
            {
                _cachedMinimapNorthUp = value;
                if (LR2RunFlags.IsAutomatedRun) Notify(); else SetB("v19.MinimapNorthUp", value);
            }
        }

        /// <summary>B331 stage 3: minimap range, 0 close (30 m), 1 normal (40 m, the default), 2 wide (55 m).</summary>
        public static int MinimapZoom
        {
            get => _cachedMinimapZoom ??= LR2RunFlags.IsAutomatedRun ? 1 : Mathf.Clamp(GetI("v19.MinimapZoom", 1), 0, 2);
            set
            {
                int v = Mathf.Clamp(value, 0, 2);
                _cachedMinimapZoom = v;
                if (LR2RunFlags.IsAutomatedRun) Notify(); else SetI("v19.MinimapZoom", v);
            }
        }

        private static int? _cachedRollView;
        private static bool? _cachedAutoRoll;
        private static int? _cachedGore;

        /// <summary>Violence level: 0 off (little blood), 1 blood (as before dismemberment), 2 full (with dismemberment, default).
        /// A scripted run starts from the default and never writes the player's choice.</summary>
        public static int Gore
        {
            get => _cachedGore ??= LR2RunFlags.IsAutomatedRun ? 2 : Mathf.Clamp(GetI("v26.Gore", 2), 0, 2);
            set
            {
                int v = Mathf.Clamp(value, 0, 2);
                _cachedGore = v;
                if (LR2RunFlags.IsAutomatedRun) Notify(); else SetI("v26.Gore", v);
            }
        }

        /// <summary>How far the eye goes with a roll: 0 full (the default), 1 reduced, 2 off. It never turns over. A scripted run starts
        /// from the default and never writes the player's choice.</summary>
        public static int RollView
        {
            get => _cachedRollView ??= LR2RunFlags.IsAutomatedRun ? 0 : Mathf.Clamp(GetI("v25.RollView", 0), 0, 2);
            set
            {
                int v = Mathf.Clamp(value, 0, 2);
                _cachedRollView = v;
                if (LR2RunFlags.IsAutomatedRun) Notify(); else SetI("v25.RollView", v);
            }
        }

        /// <summary>Roll at every landing that allows one, without the crouch key.</summary>
        public static bool AutoRoll
        {
            get => _cachedAutoRoll ??= !LR2RunFlags.IsAutomatedRun && GetB("v25.AutoRoll", false);
            set
            {
                _cachedAutoRoll = value;
                if (LR2RunFlags.IsAutomatedRun) Notify(); else SetB("v25.AutoRoll", value);
            }
        }

        /// <summary>What the bots write in the chat: 0 lobby (default: swear words with a star, insults), 1 clean (neither), 2 off.</summary>
        public static int ChatTone { get => Mathf.Clamp(GetI("v22.ChatTone", 0), 0, 2); set => SetI("v22.ChatTone", Mathf.Clamp(value, 0, 2)); }

        /// <summary>Metres from the player to the minimap rim at the chosen zoom.</summary>
        public static float MinimapRangeMeters => MinimapZoom == 0 ? 30f : MinimapZoom == 2 ? 55f : 40f;
        /// <summary>12-19 (user, after trying both: "RT on vs off.... very minimal difference. lets go with off"): ray tracing is off
        /// unless the player turns it on. New key, so a saved "on" from before that call starts off once.</summary>
        public static bool RayTracing { get => GetB("v19.RayTracing", false); set => SetB("v19.RayTracing", value); }
        public static bool HitmarkerSound { get => GetB("HitmarkerSound", true); set => SetB("HitmarkerSound", value); }
        /// <summary>Hitmarker visual design: 0 Sleek Vector (default), 1 Minimal Tactical, 2 Classic Bold.</summary>
        public static int HitmarkerStyle { get => Mathf.Clamp(GetI("v10.HitmarkerStyle", 0), 0, 2); set => SetI("v10.HitmarkerStyle", Mathf.Clamp(value, 0, 2)); }
        /// <summary>Proximity and off-screen directional frag grenade threat indicator.</summary>
        public static bool GrenadeIndicator { get => GetB("v10.GrenadeIndicator", true); set => SetB("v10.GrenadeIndicator", value); }
        /// <summary>Weapon laser sight. Lasers are enabled for every firearm by default; L or the settings toggle can disable them.</summary>
        public static bool LaserEnabled { get => GetB("v4.LaserEnabled", true); set => SetB("v4.LaserEnabled", value); }
        /// <summary>B278: the horizontal lens streak on the brightest lights (LR2LensStreak, after keijiro's Kino).</summary>
        public static bool LensStreak { get => GetB("v18.LensStreak", true); set => SetB("v18.LensStreak", value); }
        /// <summary>B337: the picture of the game without DLSS 5 brought closer to the one with it (LR2NeuralLook).</summary>
        public static bool DeepLook { get => GetB("v20.DeepLook", true); set => SetB("v20.DeepLook", value); }
        /// <summary>Bot difficulty tier: 0 Recruit, 1 Regular, 2 Hardened, 3 Veteran, 4 God, 5 Adaptive Spectrum.</summary>
        public static int BotDifficulty { get => Mathf.Clamp(GetI("v10.BotDifficulty", 1), 0, 5); set => SetI("v10.BotDifficulty", Mathf.Clamp(value, 0, 5)); }
        /// <summary>Bot team alignment in CTF/multi-bot modes: 0 Squads (Allies vs Enemies), 1 Free-For-All, 2 All Bots Same Team, 3 All Bots On Player Team, 4 Half & Half (50/50 Split).</summary>
        public static int BotTeamMode { get => Mathf.Clamp(GetI("v3.BotTeamMode", 0), 0, 4); set => SetI("v3.BotTeamMode", Mathf.Clamp(value, 0, 4)); }
        /// <summary>Bodycam lens look (distortion, grain, aberration, grade).</summary>
        public static bool BodycamLook { get => GetB("v2.BodycamLook", false); set => SetB("v2.BodycamLook", value); }
        /// <summary>B136q: Controls menu input behavior toggles.</summary>
        public static bool ToggleAim { get => GetB("v4.ToggleAim", false); set => SetB("v4.ToggleAim", value); }
        public static bool ToggleSprint { get => GetB("v4.ToggleSprint", false); set => SetB("v4.ToggleSprint", value); }
        public static bool AutoSprint { get => GetB("v4.AutoSprint", false); set => SetB("v4.AutoSprint", value); }
        /// <summary>B151: Groq LLM integration depth: 0 Off (Rules only), 1 Commander (Macro), 2 Tactical Micro, 3 Avatar Pilot (Action Chunking), 4 Person
        /// (12-22). LLM bots play as persons with Off too. New key: a saved 1 was what the lobby itself had set for the first LLM bot.</summary>
        public static int LlmMode { get => Mathf.Clamp(GetI("v21.LlmMode", 0), 0, 4); set => SetI("v21.LlmMode", Mathf.Clamp(value, 0, 4)); }
        /// <summary>B151: Teams commanded by LLM when LlmMode > 0: 0 None, 1 Alpha Team, 2 Bravo Team, 3 Both Teams.</summary>
        public static int LlmTeams { get => Mathf.Clamp(GetI("v6.LlmTeams", 1), 0, 3); set => SetI("v6.LlmTeams", Mathf.Clamp(value, 0, 3)); }
        /// <summary>B151: Groq decision cadence index: 0=5s, 1=8s, 2=12s, 3=18s.</summary>
        public static int LlmIntervalIndex { get => Mathf.Clamp(GetI("v6.LlmInterval", 1), 0, 3); set => SetI("v6.LlmInterval", Mathf.Clamp(value, 0, 3)); }
        public static float LlmIntervalSeconds => LlmIntervalIndex == 0 ? 5f : LlmIntervalIndex == 1 ? 8f : LlmIntervalIndex == 2 ? 12f : 18f;
        /// <summary>B155: Zero-stutter in-RAM telemetry CSV recording for human &amp; bots.</summary>
        public static bool RecordTelemetry { get => GetB("v7.RecordTelemetry", true); set => SetB("v7.RecordTelemetry", value); }
        /// <summary>B212: with telemetry, also write the lossless full-body pose log (Pose_*.lr2p) the replays play back.</summary>
        public static bool RecordPoses { get => GetB("v12.RecordPoses", true); set => SetB("v12.RecordPoses", value); }
        /// <summary>B212: pose samples a second (0 = every rendered frame). Command line: -lr2PoseHz N, -lr2NoPoses.</summary>
        public static int PoseHz { get => Mathf.Clamp(GetI("v12.PoseHz", 60), 0, 240); set => SetI("v12.PoseHz", Mathf.Clamp(value, 0, 240)); }
        /// <summary>B190: preferred camera when watching an AI vs AI match (0 chase, 1 eye, 2 free).</summary>
        public static int SpectatorViewMode { get => Mathf.Clamp(GetI("v9.SpectatorViewMode", 0), 0, 2); set => SetI("v9.SpectatorViewMode", Mathf.Clamp(value, 0, 2)); }
        /// <summary>B181: Non-persisted session override from -botDebugHud CLI flag or automated audits (-1 = unused).</summary>
        public static int BotDebugHudCliOverride
        {
            get => _botDebugHudCliOverride;
            set
            {
                int clamped = value < 0 ? -1 : Mathf.Clamp(value, 0, 2);
                if (_botDebugHudCliOverride == clamped) return;
                _botDebugHudCliOverride = clamped;
                Notify();
            }
        }

        /// <summary>B181/B185: AI vs AI bot debug HUD mode (0 = Off, 1 = Followed bot default, 2 = All bots).</summary>
        public static int BotDebugHudMode
        {
            get => _botDebugHudCliOverride >= 0 ? _botDebugHudCliOverride : (_cachedBotDebugHudMode ??= Mathf.Clamp(GetI("v8.BotDebugHudMode", 1), 0, 2));
            set
            {
                int clamped = Mathf.Clamp(value, 0, 2);
                if (_botDebugHudCliOverride >= 0)
                {
                    if (_botDebugHudCliOverride == clamped) return;
                    _botDebugHudCliOverride = clamped;
                    Notify();
                    return;
                }
                if (_cachedBotDebugHudMode == clamped) return;
                _cachedBotDebugHudMode = clamped;
                SetI("v8.BotDebugHudMode", clamped);
            }
        }
        /// <summary>Bodycam camera motion (head bob, inertia sway, handheld shake). On by default (user asked for visible bodycam motion);
        /// new v3 key so an old saved 0 from the v2 default doesn't keep it off.</summary>
        public static float BodycamMotion { get => GetF("v3.BodycamMotion", 1f); set => SetF("v3.BodycamMotion", Mathf.Clamp(value, 0f, 1.5f)); }
        /// <summary>B243: strength of the HUD reaction motion (LR2.UI.HudLife): ammo kick, bar ghost, kill feed slide, crosshair kick, turn lag. 0 = off (reduce motion), 1 = full. Default 1.</summary>
        public static float HudMotion { get => GetF("v14.HudMotion", 1f); set => SetF("v14.HudMotion", Mathf.Clamp01(value)); }
        public static string PlayerName { get => PlayerPrefs.GetString(Prefix + "PlayerName", "Operator"); set { PlayerPrefs.SetString(Prefix + "PlayerName", value); Notify(); } }

        /// <summary>Pushes engine-level settings (quality, vsync, frame cap, master volume).</summary>
        public static void Apply()
        {
            // B213: -lr2Quality pins the level for this run; otherwise the preset decides it by level name
            int q = LR2GraphicsCli.QualityIndex;
            if (q < 0) q = GraphicsPresetContract.ResolveQualityIndex((LR2GraphicsPreset)GraphicsPreset);
            if (q >= 0 && q < QualitySettings.names.Length && QualitySettings.GetQualityLevel() != q)
            {
                QualitySettings.SetQualityLevel(q, true);
                // another HDRP asset is active now (other SSGI/SSR/DXR support): re-apply the lighting for it
                if (LR2RayTracingController.Instance != null) LR2RayTracingController.ApplyAll();
            }
            ApplyVSync();
            Application.targetFrameRate = LR2GraphicsCli.FpsCap > 0 ? LR2GraphicsCli.FpsCap : FrameRateLimit > 0 ? FrameRateLimit : -1;
            AudioListener.volume = MuteForRun ? 0f : MasterVolume;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void MuteAtStartup() { if (MuteForRun) AudioListener.volume = 0f; }

        static int _muteForRun = -1;
        /// <summary>Background test runs make no sound (user 12-13): -lr2Mute, any -lr2AimBench or -lr2SbsCheck run, or batch mode.</summary>
        public static bool MuteForRun
        {
            get
            {
                if (_muteForRun < 0)
                {
                    bool mute = Application.isBatchMode;
                    foreach (var a in System.Environment.GetCommandLineArgs())
                        if (string.Equals(a, "-lr2Mute", System.StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(a, "-lr2SbsCheck", System.StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(a, "-lr2AimBench", System.StringComparison.OrdinalIgnoreCase)) { mute = true; break; }
                    _muteForRun = mute ? 1 : 0;
                }
                return _muteForRun == 1;
            }
        }

        public static void ResetToDefaults()
        {
            foreach (var key in new[] { "MouseSensitivity", "v2.MouseSensitivity", "AdsSens", "v2.AdsSens", "FOV", "InvertY",
                         "v3.CameraShake", "v3.AntiAliasing", "v3.Upscaler", "v3.ColorBlind",
                         "MasterVol", "SfxVol", "MusicVol", "UiVol", "Quality", "VSync", "FpsLimit", "ShowFps",
                         "MotionBlur", "v2.MotionBlur", "FilmGrain", "RayTracing", "v19.RayTracing", "HitmarkerSound", "v10.HitmarkerStyle", "v10.GrenadeIndicator", "v3.LaserEnabled", "v4.LaserEnabled", "BotDifficulty", "v10.BotDifficulty", "v3.BotTeamMode",
                         "v4.ToggleAim", "v4.ToggleSprint", "v4.AutoSprint",
                         "v6.LlmMode", "v21.LlmMode", "v6.LlmTeams", "v6.LlmInterval", "v7.RecordTelemetry", "v12.RecordPoses", "v12.PoseHz", "v13.GraphicsPreset", "v13.SkyMode", "v13.GlobalIllumination", "v13.RtSunShadows", "v13.SkyBrightness", "v14.LookStrength", "v14.FlagVisuals", "BotDebugHudMode", "v8.BotDebugHudMode", "v9.SpectatorViewMode",
                         "BodycamLook", "v2.BodycamLook", "BodycamMotion", "v2.BodycamMotion", "v3.BodycamMotion", "v14.HudMotion", "v18.LensStreak", "v20.DeepLook", "v15.UpscalerQuality", "v15.RtQuality",
                         "v23.GSync", "v17.FrameGen", "v16.FrameWarp", "v16.Reflex", "v16.Hdr", "v16.HdrPeak", "v16.HdrPaper",
                         "v5.MinimapBottom", "v19.MinimapNorthUp", "v19.MinimapZoom", "v22.ChatTone", "v26.Gore" })
                PlayerPrefs.DeleteKey(Prefix + key);
            _cachedBotDebugHudMode = null;
            _cachedMinimapBottom = null;
            _cachedMinimapNorthUp = null;
            _cachedMinimapZoom = null;
            _cachedGore = null;
            if (!LR2RunFlags.HasFlag("-lr2NoSettingsFix"))
            {
                PlayerPrefs.DeleteKey(Prefix + "v25.RollView");
                PlayerPrefs.DeleteKey(Prefix + "v25.AutoRoll");
                _cachedRollView = null;
                _cachedAutoRoll = null;
            }
            _botDebugHudCliOverride = -1;
            Notify();
        }

        public static void Save() => PlayerPrefs.Save();

        /// <summary>
        /// B333: the player's V-sync choice. SetQualityLevel loads the level's own vSyncCount, so every quality switch
        /// (the settings, the performance governor stepping down or back) must call this after it.
        /// </summary>
        public static void ApplyVSync() => QualitySettings.vSyncCount = VSync ? 1 : 0;

        private static float GetF(string k, float d) => PlayerPrefs.GetFloat(Prefix + k, d);
        /// <summary>True when the player picked an upscaler; false while the game chooses (Auto).</summary>
        public static bool UpscalerModeSaved => PlayerPrefs.HasKey(Prefix + "v3.Upscaler");
        /// <summary>Forgets the saved upscaler, for a check that had to switch it.</summary>
        public static void ForgetUpscalerMode() { PlayerPrefs.DeleteKey(Prefix + "v3.Upscaler"); Notify(); }

        private static int GetI(string k, int d) => PlayerPrefs.GetInt(Prefix + k, d);
        private static bool GetB(string k, bool d) => PlayerPrefs.GetInt(Prefix + k, d ? 1 : 0) != 0;
        private static void SetF(string k, float v) { PlayerPrefs.SetFloat(Prefix + k, v); Notify(); }
        private static void SetI(string k, int v) { if (k == "v8.BotDebugHudMode" || k == "BotDebugHudMode") _cachedBotDebugHudMode = v; PlayerPrefs.SetInt(Prefix + k, v); Notify(); }
        private static void SetB(string k, bool v) { if (k == "v5.MinimapBottom") _cachedMinimapBottom = v; PlayerPrefs.SetInt(Prefix + k, v ? 1 : 0); Notify(); }
        private static void Notify() => Changed?.Invoke();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Changed = null;
            _botDebugHudCliOverride = -1;
            _cachedBotDebugHudMode = null;
            _cachedMinimapBottom = null;
            _cachedMinimapNorthUp = null;
            _cachedMinimapZoom = null;
            _cachedRollView = null;
            _cachedAutoRoll = null;
            _cachedGore = null;
        }
    }
}
