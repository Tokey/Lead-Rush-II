using System.Collections.Generic;
using LR2.Audio;
using LR2.Core;
using LR2.FX;
using LR2.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LR2.UI
{
    /// <summary>Settings screen bound to LR2Settings (used in the main menu and the pause menu).</summary>
    public class SettingsPanel : MonoBehaviour
    {
        [Header("Controls")]
        public Slider sensitivity;
        public Slider adsSensitivity;
        public Toggle invertY;
        public Toggle toggleAim;
        public Toggle toggleSprint;
        public Toggle autoSprint;

        [Header("View")]
        public Slider fieldOfView;
        public Slider cameraShake;
        public Toggle bodycamLook;
        public Slider bodycamMotion;
        public Toggle motionBlur;
        public Toggle filmGrain;
        public Toggle minimapBottom;   // B96
        public Toggle minimapNorthUp;  // B331 stage 3
        public Button minimapZoomPrev, minimapZoomNext;
        public TMP_Text minimapZoomValue;
        public Slider hudMotion;       // B243
        public Slider lookStrength;    // B238
        public Toggle flagVisuals;     // B244
        public Toggle weaponEffects;   // B242

        [Header("Audio")]
        public Slider masterVolume;
        public Slider sfxVolume;
        public Slider musicVolume;
        public Slider uiVolume;
        public Toggle hitmarkerSound;

        [Header("Graphics")]
        public Toggle vsync;
        public Toggle showFps;
        public Toggle rayTracing;
        public Toggle neuralRendering;   // B336: DLSS 5 mod switch (only live when the mod is in the game folder)
        public Button qualityPrev, qualityNext;
        public TMP_Text qualityValue;
        public Button antiAliasingPrev, antiAliasingNext;
        public TMP_Text antiAliasingValue;
        public Button upscalerPrev, upscalerNext;
        public TMP_Text upscalerValue;
        public TMP_Text upscalerStatusNote;
        public Button frameLimitPrev, frameLimitNext;
        public TMP_Text frameLimitValue;
        [Header("Lighting (B213)")]
        public Button skyPrev, skyNext;
        public TMP_Text skyValue;
        public Toggle globalIllumination;
        public Toggle rtSunShadows;

        [Header("Display (B258 to B262)")]
        public Button frameGenPrev, frameGenNext;
        public TMP_Text frameGenValue;
        public Toggle frameWarp;
        [System.NonSerialized] public Toggle gsync;     // B388: made by AddGSyncRow; not in the prefab, so a library alone can be swapped
        public Button reflexPrev, reflexNext;
        public TMP_Text reflexValue;
        public TMP_Text smoothnessNote;
        public Toggle hdrOutput;
        public Button hdrPeakPrev, hdrPeakNext;
        public TMP_Text hdrPeakValue;
        public Button hdrPaperPrev, hdrPaperNext;
        public TMP_Text hdrPaperValue;
        public Button upscalerQualityPrev, upscalerQualityNext;
        public TMP_Text upscalerQualityValue;
        public Button rtQualityPrev, rtQualityNext;
        public TMP_Text rtQualityValue;
        public TMP_Text hdrNote;

        [Header("Gameplay & Accessibility")]
        public Button botDifficultyPrev, botDifficultyNext;
        public TMP_Text botDifficultyValue;
        public Button botTeamModePrev, botTeamModeNext;
        public TMP_Text botTeamModeValue;
        public Button botDebugHudPrev, botDebugHudNext;
        public TMP_Text botDebugHudValue;
        public Button hitmarkerStylePrev, hitmarkerStyleNext;
        public TMP_Text hitmarkerStyleValue;
        public Button colorBlindPrev, colorBlindNext;
        public TMP_Text colorBlindValue;
        public Toggle grenadeIndicator;
        public Toggle laserSight;
        public Toggle lensStreak;   // B278
        public Toggle deepLook;     // B337
        [Header("LLM Integration (B151)")]
        public Button llmModePrev, llmModeNext;
        public TMP_Text llmModeValue;
        public Button llmTeamsPrev, llmTeamsNext;
        public TMP_Text llmTeamsValue;
        public Button llmIntervalPrev, llmIntervalNext;
        public TMP_Text llmIntervalValue;
        public TMP_Text llmKeyStatus;

        [Header("Tabs & Keybinds (B44)")]
        public GameObject[] tabPanels;
        public Button[] tabButtons;
        public Button resetBindingsButton;
        public TMP_Text rebindStatusText;
        public List<KeybindSlot> keybindSlots = new List<KeybindSlot>();

        [System.Serializable]
        public struct KeybindSlot
        {
            public string actionName;
            public Button button;
            public TMP_Text label;
        }

        [Header("Actions (optional)")]
        public Button resetDefaultsButton;

        [Header("Value labels (optional)")]
        public TMP_Text sensitivityValue;
        public TMP_Text adsSensitivityValue;
        public TMP_Text fovValue;
        public TMP_Text cameraShakeValue;
        public TMP_Text bodycamMotionValue;
        public TMP_Text hudMotionValue;
        public TMP_Text lookStrengthValue;
        public TMP_Text masterVolumeValue;
        public TMP_Text sfxVolumeValue;
        public TMP_Text musicVolumeValue;
        public TMP_Text uiVolumeValue;

        private static readonly int[] FrameLimits = { 0, 60, 120, 144, 165, 240 };
        private static readonly string[] AaLabels = { "OFF", "FXAA", "SMAA", "TAA" };
        private static readonly string[] SkyLabels = { "PHYSICAL", "HDRI" };
        private static readonly string[] UpscalerLabels = { "NATIVE", "STP", "TAAU", "FSR 1.0", "DLSS", "FSR 2", "AUTO" };
        private static readonly string[] FrameGenLabels = { "OFF", "2X", "3X", "4X" };
        private static readonly string[] ReflexLabels = { "OFF", "ON", "ON + BOOST" };
        private static readonly string[] UpscalerQualityLabels = { "AUTO", "QUALITY", "BALANCED", "PERFORMANCE", "ULTRA PERFORMANCE" };
        private static readonly string[] RtQualityLabels = { "LIGHT (FAST)", "FULL (SLOW)" };
        private static readonly int[] PeakSteps = { 0, 300, 400, 500, 600, 800, 1000, 1200, 1500, 2000, 3000, 4000 };
        private static readonly int[] PaperSteps = { 0, 80, 100, 120, 140, 160, 180, 200, 220, 240, 260, 280, 300, 350, 400 };
        private static readonly string[] ColorBlindLabels = { "STANDARD", "COLOR-BLIND SAFE" };
        private static readonly string[] HitmarkerStyleLabels = { "SLEEK VECTOR", "MINIMAL TACTICAL", "CLASSIC BOLD" };
        private static readonly string[] MinimapZoomLabels = { "CLOSE 30 M", "NORMAL 40 M", "WIDE 55 M" };
        private static readonly string[] DifficultyLabels = { "RECRUIT", "REGULAR", "HARDENED", "VETERAN", "GOD", "ADAPTIVE" };
        private static readonly string[] BotDebugHudLabels = { "OFF", "FOLLOWED BOT", "ALL BOTS" };
        private static readonly string[] LlmModeLabels = { "OFF (RULES)", "COMMANDER (MACRO)", "TACTICAL MICRO", "AVATAR PILOT", "PERSON (OWN PLANS)" };
        private static readonly string[] LlmTeamLabels = { "NONE", "ALPHA TEAM", "BRAVO TEAM", "BOTH TEAMS" };
        private static readonly string[] LlmIntervalLabels = { "5s (FAST)", "8s (TACTICAL)", "12s (MACRO)", "18s (LIGHT)" };
        private bool _loading;
        private int _activeTab;
        private UnityEngine.InputSystem.InputActionRebindingExtensions.RebindingOperation _activeRebind;
        private CanvasGroup _ownerGroup;
        private float _lastVolPreviewAt = -10f;

        private static bool? s_settingsFix;
        public static bool SettingsFixEnabled => s_settingsFix ??= !LR2RunFlags.HasFlag("-lr2NoSettingsFix");
        public static bool IsRebinding { get; private set; }
        public static int RebindClosedFrame { get; private set; } = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetQolStatics()
        {
            s_settingsFix = null;
            IsRebinding = false;
            RebindClosedFrame = -1;
        }

        public void OnPanelOpened()
        {
            if (!SettingsFixEnabled) return;
            Load();
            _nextNotes = 0f;
        }

        public void OnPanelClosed()
        {
            if (!SettingsFixEnabled) return;
            CancelActiveRebind();
            LR2Settings.Save();
        }

        public void CancelActiveRebind()
        {
            if (_activeRebind == null) return;
            var op = _activeRebind;
            _activeRebind = null;
            IsRebinding = false;
            RebindClosedFrame = Time.frameCount;
            op.Cancel();
            if (!SettingsFixEnabled) op.Dispose();
            RefreshKeybindLabels();
        }

        private void PreviewVolume(bool sfx)
        {
            if (!SettingsFixEnabled || _loading || Time.unscaledTime - _lastVolPreviewAt < 0.18f) return;
            _lastVolPreviewAt = Time.unscaledTime;
            var cs = LR2CommonSounds.Instance;
            if (cs == null) return;
            var set = sfx ? cs.ammoPickup : cs.uiClick;
            if (set == null || !set.IsValid) return;
            var src = LR2QolAudio.Play2D(set, sfx ? 0.55f : 1f);
            if (sfx && src != null) src.ignoreListenerPause = true;
        }

        private static int Nearest(int[] steps, int value)
        {
            int best = 0;
            for (int i = 1; i < steps.Length; i++) if (Mathf.Abs(steps[i] - value) < Mathf.Abs(steps[best] - value)) best = i;
            return best;
        }

        private static int WrapStep(int cur, int count, int delta) => count > 0 ? (cur + delta % count + count) % count : 0;

        private void OnEnable()
        {
            LR2Settings.Changed -= OnSettingsChanged;
            LR2Settings.Changed += OnSettingsChanged;
            Load();
            SelectTab(0);
        }

        private void OnSettingsChanged()
        {
            if (_loading) return;
            UpdateUpscalerNote();
            UpdateLabels();
        }

        public void Load()
        {
            _loading = true;
            Set(sensitivity, 0.1f, 5f, LR2Settings.MouseSensitivity);
            Set(adsSensitivity, 0.3f, 1.5f, LR2Settings.AdsSensitivityMultiplier);
            Set(fieldOfView, 65f, 120f, LR2Settings.FieldOfView, true);
            Set(cameraShake, 0f, 1f, LR2Settings.CameraShake);
            Set(bodycamMotion, 0f, 1.5f, LR2Settings.BodycamMotion);
            Set(hudMotion, 0f, 1f, LR2Settings.HudMotion);
            Set(lookStrength, 0f, 1f, LR2Settings.LookStrength);
            Set(masterVolume, 0f, 1f, LR2Settings.MasterVolume);
            Set(sfxVolume, 0f, 1f, LR2Settings.SfxVolume);
            Set(musicVolume, 0f, 1f, LR2Settings.MusicVolume);
            Set(uiVolume, 0f, 1f, LR2Settings.UiVolume);
            if (invertY != null) invertY.isOn = LR2Settings.InvertY;
            if (toggleAim != null) toggleAim.isOn = LR2Settings.ToggleAim;
            if (toggleSprint != null) toggleSprint.isOn = LR2Settings.ToggleSprint;
            if (autoSprint != null) autoSprint.isOn = LR2Settings.AutoSprint;
            if (_autoRoll != null) _autoRoll.isOn = LR2Settings.AutoRoll;
            if (bodycamLook != null) bodycamLook.isOn = LR2Settings.BodycamLook;
            if (motionBlur != null) motionBlur.isOn = LR2Settings.MotionBlur;
            if (filmGrain != null) filmGrain.isOn = LR2Settings.FilmGrain;
            if (minimapBottom != null) minimapBottom.isOn = LR2Settings.MinimapBottom;
            if (minimapNorthUp != null) minimapNorthUp.isOn = LR2Settings.MinimapNorthUp;
            if (flagVisuals != null) flagVisuals.isOn = LR2Settings.FlagVisuals;
            if (weaponEffects != null) weaponEffects.isOn = PlayerPrefs.GetInt(LR2WeaponFxSettings.PrefKey, 1) != 0;
            if (hitmarkerSound != null) hitmarkerSound.isOn = LR2Settings.HitmarkerSound;
            if (grenadeIndicator != null) grenadeIndicator.isOn = LR2Settings.GrenadeIndicator;
            if (vsync != null) vsync.isOn = LR2Settings.VSync;
            if (showFps != null) showFps.isOn = LR2Settings.ShowFps;
            if (laserSight != null) laserSight.isOn = LR2Settings.LaserEnabled;
            if (lensStreak != null) lensStreak.isOn = LR2Settings.LensStreak;
            if (deepLook != null) deepLook.isOn = LR2Settings.DeepLook;
            if (neuralRendering != null)
            {
                neuralRendering.interactable = LR2NeuralRendering.Available;
                neuralRendering.SetIsOnWithoutNotify(LR2NeuralRendering.Enabled);
            }
            if (rayTracing != null)
            {
                bool supported = GraphicsPresetContract.SupportsRayTracing;
                rayTracing.interactable = supported;
                rayTracing.isOn = supported && LR2Settings.RayTracing;
            }
            if (frameWarp != null)
            {
                frameWarp.interactable = LR2PresentNative.Ready && !LR2GSync.Active;
                frameWarp.isOn = LR2Settings.FrameWarp && !LR2GSync.Active;
            }
            if (gsync != null)
            {
                gsync.interactable = LR2GSync.Possible;
                gsync.isOn = LR2GSync.Possible && LR2Settings.GSync;
            }
            if (hdrOutput != null) hdrOutput.isOn = LR2Settings.HdrOutput;
            if (globalIllumination != null) globalIllumination.isOn = LR2Settings.GlobalIllumination;
            if (rtSunShadows != null)
            {
                rtSunShadows.interactable = GraphicsPresetContract.SupportsRayTracing;
                rtSunShadows.isOn = LR2Settings.RtSunShadows;
            }
            UpdateUpscalerNote();
            UpdateLlmKeyNote();
            UpdateLabels();
            RefreshKeybindLabels();
            _loading = false;
        }

        private void UpdateUpscalerNote()
        {
            if (upscalerStatusNote != null)
                upscalerStatusNote.text = LR2.Game.ExperimentSessionRunner.PlainWorld && LR2Settings.RayTracing
                    ? "RAY TRACING IS OFF IN THIS SESSION: ALL ITS MATCHES RUN IN THE PLAIN WORLD OF THE BOT TESTS."
                    : LR2RayTracingController.RuntimeDxrSuppressed && LR2Settings.RayTracing
                    ? "RAY TRACING IS PAUSED: THE FRAME RATE WAS TOO LOW. SWITCH IT OFF AND ON TO TRY AGAIN."
                    : UpscalerBackend.GetCapabilitiesNote();
        }

        private float _nextNotes;

        private void Update()
        {
            if (SettingsFixEnabled && _ownerGroup != null && _ownerGroup.alpha < 0.5f) return;
            if (smoothnessNote == null || Time.unscaledTime < _nextNotes) return;
            _nextNotes = Time.unscaledTime + 0.5f;
            UpdateDisplayNotes();
        }

        /// <summary>B259 to B262: what the four display features do on this machine, in plain words.</summary>
        private void UpdateDisplayNotes()
        {
            if (smoothnessNote != null)
            {
                string gen = !LR2PresentNative.Ready
                    ? "FRAME GENERATION, FRAME WARP AND REFLEX NEED WINDOWS WITH DIRECT3D 12."
                    : "FRAME GENERATION shows up to four pictures for each one the game renders, on every graphics card. It adds no input delay, and it only fills what the display can show."
                      + "\nFRAME WARP turns the finished picture to the newest mouse position right before it is shown.";
                string reflex = !LR2PresentNative.Ready ? "" : LR2PresentNative.Reflex
                    ? "\nREFLEX keeps the game from queueing frames. BOOST keeps the card's clock up."
                    : "\nREFLEX needs an NVIDIA card.";
                if (LR2GSync.Active)
                    gen = "G-SYNC IS ON. The game runs as fast as it can. Below the refresh rate of the display, the display follows the game, so nothing tears. FRAME GENERATION and FRAME WARP show pictures at the fixed rate of the display, so they are off meanwhile.";
                var st = LR2FramePresenter.Last;
                string now = st.shown > 0 && !LR2GSync.Active ? $"\n\nLAST MATCH: {st.renderedFps:0} rendered and {st.shownFps:0} shown frames a second, mouse to display {st.mouseToDisplayMs:0} ms." : "";
                smoothnessNote.text = gen + reflex + now;
            }
            if (hdrNote != null)
                hdrNote.text = LR2HdrOutput.Active
                    ? $"HDR IS ON. White {LR2HdrOutput.PaperWhite:0} nits, brightest spot {LR2HdrOutput.Peak:0} nits. The display reports {(LR2HdrOutput.ReportedPeak > 0 ? LR2HdrOutput.ReportedPeak + " nits" : "nothing")}. Leave Auto HDR and RTX HDR off for this game."
                    : LR2HdrOutput.Available ? "HDR IS OFF."
                    : "HDR NEEDS A DISPLAY THAT WINDOWS RUNS IN HDR (Windows settings, System, Display, Use HDR).";
        }

        /// <summary>Public build (LR2Edition): the LLM rows of the Gameplay tab are hidden and the right column says what is left.</summary>
        private void HideLlmRows()
        {
            if (LR2Edition.Research || llmModeValue == null) return;
            string[] names = { "LlmRight", "LlmKeyStatus", "Label_LLM CONTROL MODE", "Slot_LLM CONTROL MODE", "Label_LLM TEAMS", "Slot_LLM TEAMS",
                               "Label_DECISION CADENCE", "Slot_DECISION CADENCE" };
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (System.Array.IndexOf(names, t.name) >= 0) t.gameObject.SetActive(false);
                else if (t.name == "PlayRight" && t.TryGetComponent<TMP_Text>(out var h)) h.text = "MATCH OPTIONS";
                else if (t.name == "MatchHint" && t.TryGetComponent<TMP_Text>(out var m)) m.text = "Mode, map, bots, score and time limit are set in SKIRMISH.";
            }
        }

        private void UpdateLlmKeyNote()
        {
            if (!LR2Edition.Research) return;
            if (llmKeyStatus == null) return;
            llmKeyStatus.text = LR2.AI.LLM.GroqClient.HasKey
                ? "GROQ KEY FOUND: THE LLM BOTS CAN PLAY."
                : "NO GROQ KEY. Save groq_api_key.txt in AppData/LocalLow/DefaultCompany/Lead Rush II.";
        }

        private static readonly string[] ChatToneLabels = { "LOBBY", "CLEAN", "OFF" };
        private Button _chatTonePrev, _chatToneNext;
        private TMP_Text _chatToneValue;

        /// <summary>B388: the row for G-Sync, a copy of FRAME WARP under REFLEX (the prefab has none yet).</summary>
        private void AddGSyncRow()
        {
            const string like = "FRAME WARP", key = "G-SYNC";
            if (gsync != null || frameWarp == null || reflexValue == null) return;
            var slot = frameWarp.transform.parent as RectTransform;
            var root = slot != null ? slot.parent as RectTransform : null;
            var label = root != null ? root.Find("Label_" + like) as RectTransform : null;
            var last = root != null ? root.Find("Label_NVIDIA REFLEX") as RectTransform : null;
            if (label == null || last == null || slot.name != "Slot_" + like) return;
            float step = label.anchoredPosition.y - last.anchoredPosition.y;
            var newLabel = Instantiate(label, root);
            var newSlot = Instantiate(slot, root);
            newLabel.name = "Label_" + key;
            newSlot.name = "Slot_" + key;
            newLabel.anchoredPosition = label.anchoredPosition + Vector2.down * (2f * step);
            newSlot.anchoredPosition = slot.anchoredPosition + Vector2.down * (2f * step);
            if (newLabel.TryGetComponent<TMP_Text>(out var text)) text.text = key;
            gsync = newSlot.GetComponentInChildren<Toggle>(true);
            if (smoothnessNote != null) smoothnessNote.rectTransform.anchoredPosition += Vector2.down * step;
        }

        /// <summary>CHAT TONE on the GAMEPLAY tab, copied from the row MINIMAP RANGE, so that the prefab stays as it is. In the right column
        /// below the LLM rows, or in their place in the edition that has none.</summary>
        private void AddChatRow()
        {
            const string like = "MINIMAP RANGE", key = "CHAT TONE";
            if (minimapZoomValue == null || _chatToneValue != null) return;
            var slot = minimapZoomValue.transform.parent as RectTransform;
            var root = slot != null ? slot.parent : null;
            var label = root != null ? root.Find("Label_" + like) as RectTransform : null;
            if (label == null || slot.name != "Slot_" + like) return;
            float y = LR2Edition.Research ? -640f : -372f;
            var right = root.Find("Label_LLM CONTROL MODE") as RectTransform;
            if (right == null) return;
            float left = right.anchoredPosition.x;
            var newLabel = Instantiate(label, root);
            var newSlot = Instantiate(slot, root);
            newLabel.name = "Label_" + key;
            newSlot.name = "Slot_" + key;
            newLabel.anchoredPosition = new Vector2(left, y);
            newSlot.anchoredPosition = new Vector2(left + slot.anchoredPosition.x - label.anchoredPosition.x, y);
            if (newLabel.TryGetComponent<TMP_Text>(out var text)) text.text = key;
            var buttons = newSlot.GetComponentsInChildren<Button>(true);
            if (buttons.Length == 2) { _chatTonePrev = buttons[0]; _chatToneNext = buttons[1]; }
            var value = newSlot.Find(minimapZoomValue.name);
            if (value != null) _chatToneValue = value.GetComponent<TMP_Text>();
            HookStep(_chatTonePrev, _chatToneNext, () => LR2Settings.ChatTone, () => ChatToneLabels.Length, i => LR2Settings.ChatTone = i);
        }

        private Button _rollPrev, _rollNext;
        private TMP_Text _rollValue;
        private Toggle _autoRoll;
        private static readonly string[] RollViewLabels = { "FULL", "REDUCED", "OFF" };
        private Button _gorePrev, _goreNext;
        private TMP_Text _goreValue;
        private static readonly string[] GoreLabels = { "OFF", "BLOOD", "FULL" };

        /// <summary>ROLL VIEW and AUTO ROLL on the GAMEPLAY tab, under CHAT TONE, copied from the rows MINIMAP RANGE and CAPTURE TOWER.</summary>
        private void AddRollRows()
        {
            if (minimapZoomValue == null || flagVisuals == null || _rollValue != null) return;
            var zoomSlot = minimapZoomValue.transform.parent as RectTransform;
            var root = zoomSlot != null ? zoomSlot.parent : null;
            var right = root != null ? root.Find("Label_LLM CONTROL MODE") as RectTransform : null;
            if (right == null) return;
            float y = (LR2Edition.Research ? -640f : -372f) - 55f;
            var view = CopyRow(root, "MINIMAP RANGE", zoomSlot, "ROLL VIEW", new Vector2(right.anchoredPosition.x, y));
            if (view != null)
            {
                var buttons = view.GetComponentsInChildren<Button>(true);
                if (buttons.Length == 2) { _rollPrev = buttons[0]; _rollNext = buttons[1]; }
                var value = view.Find(minimapZoomValue.name);
                if (value != null) _rollValue = value.GetComponent<TMP_Text>();
                HookStep(_rollPrev, _rollNext, () => LR2Settings.RollView, () => RollViewLabels.Length, i => LR2Settings.RollView = i);
            }
            var auto = CopyRow(root, "CAPTURE TOWER", flagVisuals.transform.parent as RectTransform, "AUTO ROLL", new Vector2(right.anchoredPosition.x, y - 55f));
            if (auto != null) _autoRoll = auto.GetComponentInChildren<Toggle>(true);
        }

        /// <summary>GORE on the GAMEPLAY tab, under AUTO ROLL, copied from MINIMAP RANGE. Kept absent with -lr2NoDismember.</summary>
        private void AddGoreRow()
        {
            if (!LR2Dismember.Enabled || minimapZoomValue == null || _goreValue != null) return;
            var zoomSlot = minimapZoomValue.transform.parent as RectTransform;
            var root = zoomSlot != null ? zoomSlot.parent : null;
            var right = root != null ? root.Find("Label_LLM CONTROL MODE") as RectTransform : null;
            if (right == null) return;
            float left = right.anchoredPosition.x;
            var zoomLabel = root.Find("Label_MINIMAP RANGE") as RectTransform;
            float slotDx = zoomLabel != null ? zoomSlot.anchoredPosition.x - zoomLabel.anchoredPosition.x : 0f;
            float y;
            if (LR2Edition.Research)
            {
                // tighten the 4 right-column rows below LLM to 48 px spacing so all stay inside RightColCard (-803 bottom)
                ShiftRow(root, "CHAT TONE", left, slotDx, -622f);
                ShiftRow(root, "ROLL VIEW", left, slotDx, -670f);
                ShiftRow(root, "AUTO ROLL", left, slotDx, -718f);
                y = -766f;
            }
            else
            {
                y = -372f - 165f;
            }
            var slot = CopyRow(root, "MINIMAP RANGE", zoomSlot, "GORE", new Vector2(left, y));
            if (slot == null) return;
            var buttons = slot.GetComponentsInChildren<Button>(true);
            if (buttons.Length == 2) { _gorePrev = buttons[0]; _goreNext = buttons[1]; }
            var value = slot.Find(minimapZoomValue.name);
            if (value != null) _goreValue = value.GetComponent<TMP_Text>();
            HookStep(_gorePrev, _goreNext, () => LR2Settings.Gore, () => GoreLabels.Length, i => LR2Settings.Gore = i);
        }

        private static void ShiftRow(Transform root, string key, float left, float slotDx, float y)
        {
            var lbl = root.Find("Label_" + key) as RectTransform;
            var slt = root.Find("Slot_" + key) as RectTransform;
            if (lbl != null) lbl.anchoredPosition = new Vector2(left, y);
            if (slt != null) slt.anchoredPosition = new Vector2(left + slotDx, y);
        }

        private static RectTransform CopyRow(Transform root, string like, RectTransform slot, string key, Vector2 at)
        {
            var label = root.Find("Label_" + like) as RectTransform;
            if (label == null || slot == null || slot.parent != root) return null;
            var newLabel = Instantiate(label, root);
            var newSlot = Instantiate(slot, root);
            newLabel.name = "Label_" + key;
            newSlot.name = "Slot_" + key;
            newLabel.anchoredPosition = at;
            newSlot.anchoredPosition = new Vector2(at.x + slot.anchoredPosition.x - label.anchoredPosition.x, at.y);
            if (newLabel.TryGetComponent<TMP_Text>(out var text)) text.text = key;
            return newSlot;
        }

        private void Awake()
        {
            _ownerGroup = GetComponentInParent<CanvasGroup>();
            AddChatRow();
            AddRollRows();
            AddGoreRow();
            AddGSyncRow();
            Polish();
            Hook(sensitivity, v => LR2Settings.MouseSensitivity = v);
            Hook(adsSensitivity, v => LR2Settings.AdsSensitivityMultiplier = v);
            Hook(fieldOfView, v => LR2Settings.FieldOfView = v);
            Hook(cameraShake, v => LR2Settings.CameraShake = v);
            Hook(bodycamMotion, v => LR2Settings.BodycamMotion = v);
            Hook(hudMotion, v => LR2Settings.HudMotion = v);
            Hook(lookStrength, v => LR2Settings.LookStrength = v);
            Hook(masterVolume, v => { LR2Settings.MasterVolume = v; AudioListener.volume = v; PreviewVolume(false); });
            Hook(sfxVolume, v => { LR2Settings.SfxVolume = v; PreviewVolume(true); });
            Hook(musicVolume, v => LR2Settings.MusicVolume = v);
            Hook(uiVolume, v => { LR2Settings.UiVolume = v; PreviewVolume(false); });
            Hook(invertY, v => LR2Settings.InvertY = v);
            Hook(toggleAim, v => LR2Settings.ToggleAim = v);
            Hook(toggleSprint, v => LR2Settings.ToggleSprint = v);
            Hook(autoSprint, v => LR2Settings.AutoSprint = v);
            Hook(_autoRoll, v => LR2Settings.AutoRoll = v);
            Hook(bodycamLook, v => LR2Settings.BodycamLook = v);
            Hook(motionBlur, v => LR2Settings.MotionBlur = v);
            Hook(filmGrain, v => LR2Settings.FilmGrain = v);
            Hook(minimapBottom, v => LR2Settings.MinimapBottom = v);
            Hook(minimapNorthUp, v => LR2Settings.MinimapNorthUp = v);
            Hook(flagVisuals, v => LR2Settings.FlagVisuals = v);
            Hook(weaponEffects, v => { LR2WeaponFxSettings.SetEnabled(v); LR2Settings.Save(); });
            Hook(hitmarkerSound, v => LR2Settings.HitmarkerSound = v);
            Hook(grenadeIndicator, v => LR2Settings.GrenadeIndicator = v);
            Hook(vsync, v => { LR2Settings.VSync = v; LR2Settings.Apply(); });
            Hook(showFps, v => LR2Settings.ShowFps = v);
            Hook(laserSight, v => LR2Settings.LaserEnabled = v);
            Hook(deepLook, v => LR2Settings.DeepLook = v);
            Hook(lensStreak, v => { LR2Settings.LensStreak = v; LR2.FX.LR2LensStreak.Apply(v); });
            Hook(neuralRendering, v => { LR2NeuralRendering.Enabled = v; Load(); });
            Hook(rayTracing, v => { LR2Settings.RayTracing = v && GraphicsPresetContract.SupportsRayTracing; LR2Settings.Apply(); });
            // B213: the preset is stored as a preset and mapped to the engine level by name (it used to be stored as the level
            // index, which inverted LOW and HIGH); ULTRA is High Fidelity with ray tracing switched on
            HookStep(qualityPrev, qualityNext, () => LR2Settings.GraphicsPreset,
                () => 4, i =>
                {
                    LR2Settings.GraphicsPreset = i;
                    if (i == (int)LR2GraphicsPreset.Ultra && GraphicsPresetContract.SupportsRayTracing)
                    {
                        LR2Settings.RayTracing = true;
                        if (rayTracing != null) rayTracing.SetIsOnWithoutNotify(true);
                    }
                    LR2Settings.Apply();
                    Load();   // the level changed: refresh the ray tracing toggles and labels
                });
            Hook(frameWarp, v => LR2Settings.FrameWarp = v);
            Hook(gsync, v => { LR2Settings.GSync = v; LR2Settings.Apply(); Load(); _nextNotes = 0f; });
            Hook(hdrOutput, v => { LR2Settings.HdrOutput = v; _nextNotes = 0f; });
            HookStep(frameGenPrev, frameGenNext, () => LR2Settings.FrameGeneration - 1, () => FrameGenLabels.Length, i => LR2Settings.FrameGeneration = i + 1);
            HookStep(reflexPrev, reflexNext, () => LR2Settings.ReflexMode, () => ReflexLabels.Length, i => LR2Settings.ReflexMode = i);
            HookStep(hdrPeakPrev, hdrPeakNext, () => Nearest(PeakSteps, LR2Settings.HdrPeakNits), () => PeakSteps.Length, i => { LR2Settings.HdrPeakNits = PeakSteps[i]; _nextNotes = 0f; });
            HookStep(hdrPaperPrev, hdrPaperNext, () => Nearest(PaperSteps, LR2Settings.HdrPaperWhite), () => PaperSteps.Length, i => { LR2Settings.HdrPaperWhite = PaperSteps[i]; _nextNotes = 0f; });
            HookStep(upscalerQualityPrev, upscalerQualityNext, () => LR2Settings.UpscalerQuality, () => UpscalerQualityLabels.Length, i => { LR2Settings.UpscalerQuality = i; LR2Settings.Apply(); });
            HookStep(rtQualityPrev, rtQualityNext, () => LR2Settings.RtQuality, () => RtQualityLabels.Length, i => LR2Settings.RtQuality = i);
            Hook(globalIllumination, v => LR2Settings.GlobalIllumination = v);
            Hook(rtSunShadows, v => LR2Settings.RtSunShadows = v);
            HookStep(skyPrev, skyNext, () => LR2Settings.SkyMode, () => SkyLabels.Length, i => LR2Settings.SkyMode = i);
            HookStep(upscalerPrev, upscalerNext, () => Mathf.Clamp(LR2Settings.UpscalerMode, 0, UpscalerLabels.Length - 1),
                () => UpscalerLabels.Length, i => { LR2Settings.UpscalerMode = i; LR2Settings.Apply(); });
            HookStep(antiAliasingPrev, antiAliasingNext, () => Mathf.Clamp(LR2Settings.AntiAliasing, 0, AaLabels.Length - 1),
                () => AaLabels.Length, i => { LR2Settings.AntiAliasing = i; LR2Settings.Apply(); });
            HookStep(frameLimitPrev, frameLimitNext, () => Mathf.Max(0, System.Array.IndexOf(FrameLimits, LR2Settings.FrameRateLimit)),
                () => FrameLimits.Length, i => { LR2Settings.FrameRateLimit = FrameLimits[i]; LR2Settings.Apply(); });
            HookStep(colorBlindPrev, colorBlindNext, () => Mathf.Clamp(LR2Settings.ColorBlindMode, 0, ColorBlindLabels.Length - 1),
                () => ColorBlindLabels.Length, i => LR2Settings.ColorBlindMode = i);
            HookStep(hitmarkerStylePrev, hitmarkerStyleNext, () => Mathf.Clamp(LR2Settings.HitmarkerStyle, 0, HitmarkerStyleLabels.Length - 1),
                () => HitmarkerStyleLabels.Length, i => LR2Settings.HitmarkerStyle = i);
            HookStep(minimapZoomPrev, minimapZoomNext, () => LR2Settings.MinimapZoom, () => MinimapZoomLabels.Length, i => LR2Settings.MinimapZoom = i);
            HookStep(botDifficultyPrev, botDifficultyNext, () => Mathf.Clamp(LR2Settings.BotDifficulty, 0, DifficultyLabels.Length - 1),
                () => DifficultyLabels.Length, i => LR2Settings.BotDifficulty = i);
            HookStep(botTeamModePrev, botTeamModeNext, () => Mathf.Clamp(LR2Settings.BotTeamMode, 0, LR2Session.BotTeamModeLabels.Length - 1),
                () => LR2Session.BotTeamModeLabels.Length, i => LR2Settings.BotTeamMode = i);
            HookStep(botDebugHudPrev, botDebugHudNext, () => Mathf.Clamp(LR2Settings.BotDebugHudMode, 0, BotDebugHudLabels.Length - 1),
                () => BotDebugHudLabels.Length, i => LR2Settings.BotDebugHudMode = i);
            HideLlmRows();
            if (LR2Edition.Research)
            {
            HookStep(llmModePrev, llmModeNext, () => Mathf.Clamp(LR2Settings.LlmMode, 0, LlmModeLabels.Length - 1),
                () => LlmModeLabels.Length, i => LR2Settings.LlmMode = i);
            HookStep(llmTeamsPrev, llmTeamsNext, () => Mathf.Clamp(LR2Settings.LlmTeams, 0, LlmTeamLabels.Length - 1),
                () => LlmTeamLabels.Length, i => LR2Settings.LlmTeams = i);
            HookStep(llmIntervalPrev, llmIntervalNext, () => Mathf.Clamp(LR2Settings.LlmIntervalIndex, 0, LlmIntervalLabels.Length - 1),
                () => LlmIntervalLabels.Length, i => LR2Settings.LlmIntervalIndex = i);
            }
            if (resetDefaultsButton != null) resetDefaultsButton.onClick.AddListener(ResetDefaults);
            if (resetBindingsButton != null) resetBindingsButton.onClick.AddListener(ResetKeybinds);
            if (tabButtons != null)
            {
                for (int t = 0; t < tabButtons.Length; t++)
                {
                    int tabIndex = t;
                    if (tabButtons[t] != null) tabButtons[t].onClick.AddListener(() => SelectTab(tabIndex));
                }
            }
            for (int k = 0; k < keybindSlots.Count; k++)
            {
                var slot = keybindSlots[k];
                if (slot.button != null && !string.IsNullOrEmpty(slot.actionName))
                    slot.button.onClick.AddListener(() => StartRebind(slot));
            }
        }

        public void SelectTab(int index)
        {
            if (SettingsFixEnabled) CancelActiveRebind();
            if (tabPanels == null || tabPanels.Length == 0) return;
            _activeTab = Mathf.Clamp(index, 0, tabPanels.Length - 1);
            for (int i = 0; i < tabPanels.Length; i++)
            {
                if (tabPanels[i] != null) tabPanels[i].SetActive(i == _activeTab);
                if (tabButtons != null && i < tabButtons.Length && tabButtons[i] != null)
                {
                    LR2UIPolish.Tab(tabButtons[i], i == _activeTab);
                }
            }
            // AUDIO has one column: its card stands in the middle and the empty right card is hidden
            bool single = _activeTab == AudioTab;
            LR2UIPolish.Place(_leftCard, single ? 0f : -420f, CardY);
            LR2UIPolish.Place(_rightCard, 420f, CardY);
            if (_rightCard != null) _rightCard.gameObject.SetActive(!single);
        }

        // ------------------------------------------------------------------ look
        private const int AudioTab = 5;
        private const float CardY = -490f, TabShift = -14f;
        private Transform _leftCard, _rightCard;

        /// <summary>The panel as it leaves the prefab, brought to the look of the rest of the menus (LR2UIPolish): only places, sizes and colours.</summary>
        private void Polish()
        {
            var t = transform;
            _leftCard = t.Find("LeftColCard");
            _rightCard = t.Find("RightColCard");
            foreach (var card in new[] { _leftCard, _rightCard })
            {
                if (card == null) continue;
                var rt = (RectTransform)card;
                rt.sizeDelta = new Vector2(720f, 626f);
                if (card.TryGetComponent<Image>(out var bg)) bg.color = LR2UIPolish.Card;
            }
            if (tabButtons != null)
                foreach (var b in tabButtons)
                {
                    LR2UIPolish.Button(b, false, 20f);
                    if (b != null) b.gameObject.AddComponent<LR2FocusMark>();
                }
            if (tabPanels != null)
                for (int i = 0; i < tabPanels.Length; i++)
                {
                    if (tabPanels[i] == null) continue;
                    var root = (RectTransform)tabPanels[i].transform;
                    LR2UIPolish.Rows(root, 664f, i == 4 ? 39f : 46f);
                    root.anchoredPosition = new Vector2(i == AudioTab ? 420f : 0f, TabShift);
                }
            LR2UIPolish.Button(resetDefaultsButton, false, 24f);
            LR2UIPolish.Place(resetDefaultsButton, -165f, -338f);
            var back = t.Find("Button_Back");
            if (back != null && back.TryGetComponent<Button>(out var bb))
            {
                LR2UIPolish.Button(bb, false, 24f);
                LR2UIPolish.Place(bb, 165f, -338f);
            }
            if (resetBindingsButton != null)
            {
                LR2UIPolish.Button(resetBindingsButton, false, 18f);
                LR2UIPolish.Place(resetBindingsButton, 551f, -164f); // under the right column, below its last key
                ((RectTransform)resetBindingsButton.transform).sizeDelta = new Vector2(402f, 40f);
            }
            if (rebindStatusText != null)
            {
                rebindStatusText.fontSize = 18f;
                rebindStatusText.rectTransform.anchoredPosition = new Vector2(-420f, -752f);
                rebindStatusText.rectTransform.sizeDelta = new Vector2(664f, 28f);
                rebindStatusText.text = "CLICK A KEY TO CHANGE IT. ESC CANCELS.";
            }
            foreach (var note in new[] { smoothnessNote, hdrNote, upscalerStatusNote })
                if (note != null) { note.fontSize = 18f; note.color = new Color(1f, 1f, 1f, 0.74f); }
            if (upscalerStatusNote != null) { upscalerStatusNote.enableAutoSizing = true; upscalerStatusNote.fontSizeMin = 16f; upscalerStatusNote.fontSizeMax = 18f; }
            if (tabPanels != null && tabPanels.Length > 0 && tabPanels[0] != null)
            {
                var hint = tabPanels[0].transform.Find("MatchHint");
                if (hint != null && hint.TryGetComponent<TMP_Text>(out var ht)) ht.color = new Color(1f, 1f, 1f, 0.74f);
            }
        }

        /// <summary>The key list on the CONTROLS tab, from the keys that are really bound (the text in the prefab named old keys).</summary>
        private void RefreshControlsList()
        {
            var hint = tabPanels != null && tabPanels.Length > 3 && tabPanels[3] != null ? tabPanels[3].transform.Find("CtrlHint") : null;
            if (hint == null || !hint.TryGetComponent<TMP_Text>(out var text)) return;
            string K(string action)
            {
                string k = LR2Bindings.GetDisplayString(action, 0);
                return string.IsNullOrEmpty(k) ? "-" : k.ToUpperInvariant();
            }
            var sb = new System.Text.StringBuilder(1200);
            void Line(string what, string keys) => sb.Append("<color=#FFFFFFB0>").Append(what).Append("</color><pos=52%>").Append(keys).Append('\n');
            Line("Move", K("Move") + ", A, S, D");
            Line("Sprint", K("Sprint"));
            Line("Jump, climb", K("Jump"));
            Line("Crouch, hold crouch", K("Crouch") + ", " + K("CrouchHold"));
            Line("Slide", K("CrouchHold") + " twice");
            Line("Prone", K("Prone"));
            Line("Lean left, right", K("LeanLeft") + ", " + K("LeanRight"));
            Line("Fire, aim", K("Fire") + ", " + K("Aim"));
            Line("Reload, fire mode", K("Reload") + ", " + K("FireMode"));
            Line("Grenade", K("Grenade"));
            Line("Switch sight, laser", K("CycleScope") + ", " + K("Laser"));
            Line("Look at the weapon", K("Inspect"));
            Line("Quick knife", K("Melee"));
            Line("Weapons, knife", K("Slot1") + ", " + K("Slot2") + ", " + K("Slot3"));
            Line("Ammo box", K("Interact"));
            Line("Squad orders, chat", K("OrderWheel") + ", T");
            Line("Full map, scoreboard", K("Map") + ", TAB");
            text.text = sb.ToString();
            text.fontSize = 20f;
            text.lineSpacing = 24f;
            text.color = new Color(1f, 1f, 1f, 0.94f);
            text.rectTransform.sizeDelta = new Vector2(664f, 560f);
        }

        private void StartRebind(KeybindSlot slot)
        {
            if (SettingsFixEnabled) CancelActiveRebind();
            else
            {
                _activeRebind?.Dispose();
                _activeRebind = null;
            }
            if (slot.label != null) slot.label.text = "...";
            if (rebindStatusText != null) rebindStatusText.text = $"PRESS ANY KEY FOR {slot.actionName.ToUpperInvariant()} (ESC CANCELS)";
            if (SettingsFixEnabled) IsRebinding = true;
            _activeRebind = LR2Bindings.BeginRebind(slot.actionName, 0,
                display =>
                {
                    _activeRebind = null;
                    IsRebinding = false;
                    RebindClosedFrame = Time.frameCount;
                    if (slot.label != null) slot.label.text = display.ToUpperInvariant();
                    if (SettingsFixEnabled) RefreshControlsList();
                    if (rebindStatusText != null) rebindStatusText.text = $"BOUND {slot.actionName.ToUpperInvariant()} TO [{display.ToUpperInvariant()}]";
                },
                () =>
                {
                    _activeRebind = null;
                    IsRebinding = false;
                    RebindClosedFrame = Time.frameCount;
                    RefreshKeybindLabels();
                    if (rebindStatusText != null) rebindStatusText.text = "NOT CHANGED. CLICK A KEY TO CHANGE IT.";
                });
        }

        public void ResetKeybinds()
        {
            if (SettingsFixEnabled) CancelActiveRebind();
            else
            {
                _activeRebind?.Dispose();
                _activeRebind = null;
            }
            LR2Bindings.ResetToDefaults();
            RefreshKeybindLabels();
            if (rebindStatusText != null) rebindStatusText.text = "KEYBINDS RESET TO DEFAULTS";
        }

        private void RefreshKeybindLabels()
        {
            for (int i = 0; i < keybindSlots.Count; i++)
            {
                var slot = keybindSlots[i];
                if (slot.label != null && !string.IsNullOrEmpty(slot.actionName))
                {
                    string key = LR2Bindings.GetDisplayString(slot.actionName, 0);
                    slot.label.text = string.IsNullOrEmpty(key) ? "-" : key.ToUpperInvariant();
                }
            }
            RefreshControlsList();
        }

        private void HookStep(Button prev, Button next, System.Func<int> getIndex, System.Func<int> getCount, System.Action<int> applyIndex)
        {
            void Step(int delta)
            {
                if (_loading) return;
                int count = getCount();
                if (count <= 0) return;
                applyIndex(WrapStep(getIndex(), count, delta));
                UpdateLabels();
            }
            if (prev != null) prev.onClick.AddListener(() => Step(-1));
            if (next != null) next.onClick.AddListener(() => Step(1));
        }

        private void OnDisable()
        {
            LR2Settings.Changed -= OnSettingsChanged;
            if (SettingsFixEnabled) CancelActiveRebind();
            else
            {
                _activeRebind?.Dispose();
                _activeRebind = null;
            }
            LR2Settings.Save();
        }

        private static void Set(Slider s, float min, float max, float value, bool whole = false)
        {
            if (s == null) return;
            s.minValue = min;
            s.maxValue = max;
            s.wholeNumbers = whole;
            s.value = value;
        }

        private void Hook(Slider s, System.Action<float> apply)
        {
            if (s == null) return;
            s.onValueChanged.AddListener(v =>
            {
                if (_loading) return;
                apply(v);
                UpdateLabels();
            });
        }

        private void Hook(Toggle t, System.Action<bool> apply)
        {
            if (t == null) return;
            t.onValueChanged.AddListener(v => { if (!_loading) apply(v); });
        }

        private void UpdateLabels()
        {
            if (sensitivityValue != null) sensitivityValue.text = LR2Settings.MouseSensitivity.ToString("0.00");
            if (adsSensitivityValue != null) adsSensitivityValue.text = LR2Settings.AdsSensitivityMultiplier.ToString("0.00x");
            if (fovValue != null) fovValue.text = Mathf.RoundToInt(LR2Settings.FieldOfView).ToString();
            if (cameraShakeValue != null) cameraShakeValue.text = Mathf.RoundToInt(LR2Settings.CameraShake * 100f) + "%";
            if (bodycamMotionValue != null) bodycamMotionValue.text = Mathf.RoundToInt(LR2Settings.BodycamMotion * 100f) + "%";
            if (hudMotionValue != null) hudMotionValue.text = Mathf.RoundToInt(LR2Settings.HudMotion * 100f) + "%";
            if (lookStrengthValue != null) lookStrengthValue.text = Mathf.RoundToInt(LR2Settings.LookStrength * 100f) + "%";
            if (masterVolumeValue != null) masterVolumeValue.text = Mathf.RoundToInt(LR2Settings.MasterVolume * 100f) + "%";
            if (sfxVolumeValue != null) sfxVolumeValue.text = Mathf.RoundToInt(LR2Settings.SfxVolume * 100f) + "%";
            if (musicVolumeValue != null) musicVolumeValue.text = Mathf.RoundToInt(LR2Settings.MusicVolume * 100f) + "%";
            if (uiVolumeValue != null) uiVolumeValue.text = Mathf.RoundToInt(LR2Settings.UiVolume * 100f) + "%";
            if (qualityValue != null)
                qualityValue.text = GraphicsPresetContract.Label((LR2GraphicsPreset)LR2Settings.GraphicsPreset);
            if (skyValue != null)
                skyValue.text = SkyLabels[Mathf.Clamp(LR2Settings.SkyMode, 0, SkyLabels.Length - 1)];
            if (upscalerValue != null)
                upscalerValue.text = UpscalerLabels[Mathf.Clamp(LR2Settings.UpscalerMode, 0, UpscalerLabels.Length - 1)];
            if (frameGenValue != null)
                frameGenValue.text = !LR2PresentNative.Ready ? "NOT AVAILABLE" : LR2GSync.Active ? "OFF (G-SYNC)" : FrameGenLabels[LR2Settings.FrameGeneration - 1];
            if (SettingsFixEnabled)
            {
                bool fgOn = LR2PresentNative.Ready && !LR2GSync.Active;
                if (frameGenPrev != null) frameGenPrev.interactable = fgOn;
                if (frameGenNext != null) frameGenNext.interactable = fgOn;
                bool rxOn = LR2PresentNative.Reflex;
                if (reflexPrev != null) reflexPrev.interactable = rxOn;
                if (reflexNext != null) reflexNext.interactable = rxOn;
                bool rtOn = GraphicsPresetContract.SupportsRayTracing && LR2Settings.RayTracing;
                if (rtQualityPrev != null) rtQualityPrev.interactable = rtOn;
                if (rtQualityNext != null) rtQualityNext.interactable = rtOn;
            }
            if (reflexValue != null)
                reflexValue.text = LR2PresentNative.Reflex ? ReflexLabels[LR2Settings.ReflexMode] : "NOT AVAILABLE";
            if (hdrPeakValue != null)
                hdrPeakValue.text = LR2Settings.HdrPeakNits > 0 ? LR2Settings.HdrPeakNits + " NITS" : "AUTO";
            if (hdrPaperValue != null)
                hdrPaperValue.text = LR2Settings.HdrPaperWhite > 0 ? LR2Settings.HdrPaperWhite + " NITS" : "AUTO (AS WINDOWS)";
            if (upscalerQualityValue != null)
                upscalerQualityValue.text = UpscalerQualityLabels[LR2Settings.UpscalerQuality];
            if (rtQualityValue != null)
                rtQualityValue.text = RtQualityLabels[LR2Settings.RtQuality];
            if (antiAliasingValue != null)
                antiAliasingValue.text = AaLabels[Mathf.Clamp(LR2Settings.AntiAliasing, 0, AaLabels.Length - 1)];
            if (frameLimitValue != null)
            {
                int f = LR2Settings.FrameRateLimit;
                frameLimitValue.text = f <= 0 ? "UNLIMITED" : f + " FPS";
            }
            if (colorBlindValue != null)
                colorBlindValue.text = ColorBlindLabels[Mathf.Clamp(LR2Settings.ColorBlindMode, 0, ColorBlindLabels.Length - 1)];
            if (hitmarkerStyleValue != null)
                hitmarkerStyleValue.text = HitmarkerStyleLabels[Mathf.Clamp(LR2Settings.HitmarkerStyle, 0, HitmarkerStyleLabels.Length - 1)];
            if (minimapZoomValue != null)
                minimapZoomValue.text = MinimapZoomLabels[LR2Settings.MinimapZoom];
            if (_rollValue != null)
                _rollValue.text = RollViewLabels[LR2Settings.RollView];
            if (_goreValue != null)
                _goreValue.text = GoreLabels[LR2Settings.Gore];
            if (_chatToneValue != null)
                _chatToneValue.text = ChatToneLabels[LR2Settings.ChatTone];
            if (botDifficultyValue != null)
                botDifficultyValue.text = DifficultyLabels[Mathf.Clamp(LR2Settings.BotDifficulty, 0, DifficultyLabels.Length - 1)];
            if (botTeamModeValue != null)
                botTeamModeValue.text = LR2Session.BotTeamModeLabels[Mathf.Clamp(LR2Settings.BotTeamMode, 0, LR2Session.BotTeamModeLabels.Length - 1)];
            if (botDebugHudValue != null)
                botDebugHudValue.text = BotDebugHudLabels[Mathf.Clamp(LR2Settings.BotDebugHudMode, 0, BotDebugHudLabels.Length - 1)];
            if (llmModeValue != null)
                llmModeValue.text = LlmModeLabels[Mathf.Clamp(LR2Settings.LlmMode, 0, LlmModeLabels.Length - 1)];
            if (llmTeamsValue != null)
                llmTeamsValue.text = LlmTeamLabels[Mathf.Clamp(LR2Settings.LlmTeams, 0, LlmTeamLabels.Length - 1)];
            if (llmIntervalValue != null)
                llmIntervalValue.text = LlmIntervalLabels[Mathf.Clamp(LR2Settings.LlmIntervalIndex, 0, LlmIntervalLabels.Length - 1)];
        }

        public void ResetDefaults()
        {
            LR2WeaponFxSettings.SetEnabled(true);
            LR2Settings.ResetToDefaults();
            if (SettingsFixEnabled) LR2.FX.LR2LensStreak.Apply(LR2Settings.LensStreak);
            LR2Settings.Save();
            LR2Settings.Apply();
            Load();
        }
    }
}
