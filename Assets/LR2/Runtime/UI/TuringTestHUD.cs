using System;
using System.Collections.Generic;
using System.Text;
using LR2.AI;
using LR2.Core;
using LR2.Game;
using LR2.World;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LR2.UI
{
    /// <summary>
    /// Live in-match HUD overlay, Practice calibration cards, Blind Verdict rating form,
    /// and Ground-Truth Reveal Scorecard for Lead Rush II Turing Test sessions.
    /// </summary>
    [DisallowMultipleComponent]
    public class TuringTestHUD : MonoBehaviour
    {
        private static TuringTestHUD _instance;
        public static TuringTestHUD Instance => _instance;

        private static readonly Color PanelBg = new Color(0.055f, 0.068f, 0.088f, 0.94f);
        private static readonly Color SubCardBg = new Color(0.082f, 0.098f, 0.125f, 0.95f);
        private static readonly Color ChipBg = new Color(0.11f, 0.135f, 0.175f, 0.92f);
        private static readonly Color ChipActiveBg = new Color(0.95f, 0.65f, 0.16f, 0.24f);
        private static readonly Color Accent = new Color(0.95f, 0.65f, 0.16f, 1f);
        private static readonly Color Cyan = new Color(0.36f, 0.80f, 0.96f, 1f);
        private static readonly Color Green = new Color(0.32f, 0.86f, 0.56f, 1f);
        private static readonly Color Red = new Color(0.96f, 0.42f, 0.36f, 1f);
        private static readonly Color Purple = new Color(0.75f, 0.56f, 1f, 1f);
        private static readonly Color TextCol = new Color(0.94f, 0.96f, 0.98f, 1f);
        private static readonly Color DimCol = new Color(0.62f, 0.68f, 0.76f, 1f);

        private static readonly string[] CueLabels =
        {
            "AIM JITTER",
            "FLICK ARCS",
            "REACTION SPEED",
            "STRAFE / MOVE",
            "RECOIL CONTROL",
            "TARGET SWITCH"
        };

        private static readonly string[] ConfidenceTags =
        {
            "1 GUESS",
            "2 LOW",
            "3 MED",
            "4 HIGH",
            "5 SURE"
        };

        private UITheme _theme;
        private Canvas _canvas;
        private GameObject _topBar;
        private GameObject _practicePanel;
        private GameObject _verdictPanel;
        private GameObject _scorecardPanel;

        private TMP_Text _topTitleText;
        private TMP_Text _topMetaText;
        private TMP_Text _topTimerText;
        private Image _topBarStripe;

        private TMP_Text _practiceTitle;
        private TMP_Text _practiceBody;
        private TMP_Text _practiceNextHint;
        private Image _practiceStripe;

        private TMP_Text _verdictHeader;
        private TMP_Text _verdictWatchedText;
        private Button _humanChoiceBtn;
        private Button _botChoiceBtn;
        private Image _humanChoiceBg;
        private Image _botChoiceBg;
        private Slider _likenessSlider;
        private TMP_Text _likenessValueText;
        private readonly Button[] _confBtns = new Button[5];
        private readonly Image[] _confBgs = new Image[5];
        private readonly List<(Button btn, Image bg, string cue)> _cueChips = new List<(Button, Image, string)>();
        private TMP_InputField _notesInput;
        private TMP_Text _verdictWarningText;
        private Button _submitVerdictBtn;

        private TMP_Text _scoreKpiAcc;
        private TMP_Text _scoreKpiHuman;
        private TMP_Text _scoreKpiBot;
        private TMP_Text _scoreKpiFool;
        private TMP_Text _scoreMeansText;
        private TMP_Text _scorePathsText;
        private RectTransform _scoreRowsContent;

        private int _lastTrialIdx = -999;
        private string _lastSceneName = "";
        private MatchManager _lastMatchManager;
        private float _watchedSeconds;
        private bool _forcedEnded;
        private bool _practicePopulated;
        private bool _verdictPopulated;
        private bool _scorecardPopulated;
        private bool _advancing;

        // 12-11 loops (TuringTestRunner.LoopActive): the clip replays until rated, with the verdict card docked bottom-right
        private bool _loopVerdictOpen, _docked, _panelHidden;
        private float _noReplayFor;
        /// <summary>True while the docked loop card is shown: SpectatorCamera then leaves the cursor free (review).</summary>
        public static bool CursorFree { get; private set; }
        private int _loopPasses;
        private int _lastWatchedSec = -1, _lastLoopPasses = -1;
        private string _lastTopTitle, _lastTopMeta;
        private int _lastTopTimerKey = int.MinValue;
        private Image _verdictDim, _cueFlash, _progressFill;
        private RectTransform _verdictCard;
        private TMP_Text _cueLabel;
        private float _cueAt = -9f;

        private bool? _chosenHuman;
        private int _confidence = 3;
        private readonly HashSet<string> _selectedCues = new HashSet<string>();

        public bool IsBannerVisible => _canvas != null && _canvas.enabled && _topBar != null && _topBar.activeInHierarchy;
        public bool IsPracticeVisible => _practicePanel != null && _practicePanel.activeSelf;
        public bool IsVerdictVisible => _verdictPanel != null && _verdictPanel.activeSelf;
        public bool IsScorecardVisible => _scorecardPanel != null && _scorecardPanel.activeSelf;
        public string CurrentScorecardSummaryText => _scoreMeansText != null ? _scoreMeansText.text : "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { _instance = null; CursorFree = false; }

        public static TuringTestHUD Ensure()
        {
            if (_instance != null)
            {
                _instance.BuildIfNeeded();
                return _instance;
            }
            var go = new GameObject("LR2_TuringTestHUD");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<TuringTestHUD>();
            _instance.BuildIfNeeded();
            return _instance;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);
            BuildIfNeeded();
        }

        private void BuildIfNeeded()
        {
            if (_canvas != null) return;
            _theme = Resources.Load<UITheme>("LR2/UITheme");

            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 120;
            _canvas.additionalShaderChannels = AdditionalCanvasShaderChannels.TexCoord1;

            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;   // B224: 1920 x 1080 units always fit, also on an ultrawide screen

            gameObject.AddComponent<GraphicRaycaster>();
            var root = (RectTransform)transform;

            BuildTopBar(root);
            BuildPracticePanel(root);
            BuildVerdictPanel(root);
            BuildScorecardPanel(root);
            BuildLoopCue(root);

            _topBar.SetActive(false);
            _practicePanel.SetActive(false);
            _verdictPanel.SetActive(false);
            _scorecardPanel.SetActive(false);
            _canvas.enabled = false;
        }

        private void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var existing = FindFirstObjectByType<EventSystem>();
            if (existing != null) return;
            var go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            DontDestroyOnLoad(go);
        }

        private void Update()
        {
            CursorFree = false;
            if (_canvas == null) return;

            string sceneName = SceneManager.GetActiveScene().name;
            if (!TuringTestRunner.IsSessionActive || sceneName == LR2Session.MenuScene)
            {
                _canvas.enabled = false;
                _lastTrialIdx = -999;
                return;
            }

            _canvas.enabled = true;
            var spec = TuringTestRunner.CurrentTrial;

            var curMm = MatchManager.Instance;
            if (_lastTrialIdx != TuringTestRunner.CurrentTrialIndex || _lastSceneName != sceneName || _lastMatchManager != curMm)
            {
                _lastTrialIdx = TuringTestRunner.CurrentTrialIndex;
                _lastSceneName = sceneName;
                _lastMatchManager = curMm;
                _watchedSeconds = 0f;
                _forcedEnded = false;
                _practicePopulated = false;
                _verdictPopulated = false;
                _scorecardPopulated = false;
                _advancing = false;
                _chosenHuman = null;
                _confidence = 3;
                _loopVerdictOpen = false;
                _panelHidden = false;
                _loopPasses = 0;
                _noReplayFor = 0f;
                _cueAt = -9f;
                SetDocked(false);
                _selectedCues.Clear();
                if (_likenessSlider != null) _likenessSlider.SetValueWithoutNotify(50f);
                if (_notesInput != null) _notesInput.text = "";
                RefreshLikenessText(50f);
                RefreshVerdictChoiceVisuals();
                RefreshConfidenceVisuals();
                RefreshCueVisuals();
                if (_verdictWarningText != null) _verdictWarningText.text = "";
            }

            if (TuringTestRunner.IsScorecardReady)
            {
                ShowOnly(_scorecardPanel);
                if (!_scorecardPopulated) PopulateScorecard();
                UnlockCursorForOverlay();
                return;
            }

            var mm = MatchManager.Instance;
            UpdateLoopCue();

            // 12-11 loop: a replayed trial's clip starts again when it ends, until the judge rates it
            var rep = TelemetryMatchReplayer.Instance;
            // review: a looping trial whose replay never started would sit on a 1 h clock; rate it after 5 s instead
            if (TuringTestRunner.LoopActive && !TelemetryMatchReplayer.IsPlaying && !_forcedEnded && !_advancing
                && mm != null && mm.State == MatchState.Playing)
            {
                _noReplayFor += Time.unscaledDeltaTime;
                if (_noReplayFor > 5f)
                {
                    Debug.LogWarning("[LR2 Turing] The replay did not start; this trial is rated now instead of looping.");
                    FinishCurrentTrialEarly();
                }
            }
            else _noReplayFor = 0f;
            if (TuringTestRunner.LoopActive && rep != null && TelemetryMatchReplayer.IsPlaying && !_forcedEnded && !_advancing
                && (mm == null || mm.State != MatchState.Ended))
            {
                bool paused = Time.timeScale < 0.01f;
                if (!paused)
                {
                    if (rep.Finished)
                    {
                        if (rep.ClipDuration <= 1f)
                        {
                            // review: a clip under 1 s would restart every frame; rate it on the normal card instead
                            _forcedEnded = true;
                            if (mm != null && mm.State != MatchState.Ended) mm.EndMatch();
                            return;
                        }
                        _loopVerdictOpen = true;
                        _loopPasses++;
                        rep.SeekTo(rep.ClipStartT);
                        Cue($"CLIP ENDED  ·  REPLAYING FROM THE START  ·  REPLAY {_loopPasses}");
                    }
                    var kb = Keyboard.current;
                    // review: H types into the notes box, so it only hides the card when no text field has focus
                    bool typing = _notesInput != null && _notesInput.isFocused;
                    if (kb != null && kb.f8Key.wasPressedThisFrame) { _loopVerdictOpen = true; _panelHidden = false; }
                    if (kb != null && !typing && kb.hKey.wasPressedThisFrame && _loopVerdictOpen) _panelHidden = !_panelHidden;
                    if ((mm == null || mm.State == MatchState.Playing) && !rep.Holding) _watchedSeconds += Time.unscaledDeltaTime;
                }
                CursorFree = _loopVerdictOpen && !_panelHidden;
                if (_loopVerdictOpen)
                {
                    EnsureEventSystem();
                    UnlockCursorForOverlay();
                    if (!_verdictPopulated) PopulateVerdictCard(spec);
                    if (_verdictWatchedText != null)
                    {
                        int watchedSec = Mathf.RoundToInt(_watchedSeconds);
                        if (watchedSec != _lastWatchedSec || _loopPasses != _lastLoopPasses)
                        {
                            _lastWatchedSec = watchedSec;
                            _lastLoopPasses = _loopPasses;
                            _verdictWatchedText.text = $"WATCHED {watchedSec}s · REPLAY {_loopPasses} · [H] HIDE";
                        }
                    }
                    ShowDocked();
                }
                else ShowOnly(_topBar);
                UpdateTopBar(spec, mm);
                return;
            }

            bool ended = _forcedEnded || (mm != null && mm.State == MatchState.Ended);

            if (ended)
            {
                EnsureEventSystem();
                UnlockCursorForOverlay();
                if (spec != null && spec.isPractice)
                {
                    ShowOnly(_practicePanel);
                    if (!_practicePopulated) PopulatePracticeCard(spec);
                }
                else
                {
                    ShowOnly(_verdictPanel);
                    if (!_verdictPopulated) PopulateVerdictCard(spec);
                }
                return;
            }

            ShowOnly(_topBar);
            if (Time.timeScale > 0.01f && (mm == null || mm.State == MatchState.Playing) && !TelemetryMatchReplayer.IsHolding)
                _watchedSeconds += Time.unscaledDeltaTime;

            UpdateTopBar(spec, mm);

            // a clip that ran out of its match before the time was up ends the trial, or the soldiers would stand still until then
            if (Keyboard.current != null && Keyboard.current.f8Key.wasPressedThisFrame || rep != null && rep.Finished)
                FinishCurrentTrialEarly();
        }

        private void ShowOnly(GameObject active)
        {
            if (active != _topBar) SetDocked(false);
            if (_topBar != null) _topBar.SetActive(active == _topBar);
            if (_practicePanel != null) _practicePanel.SetActive(active == _practicePanel);
            if (_verdictPanel != null) _verdictPanel.SetActive(active == _verdictPanel);
            if (_scorecardPanel != null) _scorecardPanel.SetActive(active == _scorecardPanel);
        }

        private static void UnlockCursorForOverlay()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void FinishCurrentTrialEarly()
        {
            if (!TuringTestRunner.IsSessionActive || TuringTestRunner.IsScorecardReady) return;
            // a looping trial is rated over the running clip: dock the card instead of ending the match
            if (TuringTestRunner.LoopActive && TelemetryMatchReplayer.IsPlaying) { _loopVerdictOpen = true; _panelHidden = false; return; }
            _forcedEnded = true;
            var mm = MatchManager.Instance;
            if (mm != null && mm.State != MatchState.Ended)
                mm.EndMatch();
            UnlockCursorForOverlay();
        }

        public void AdvancePracticeForAudit()
        {
            if (_advancing) return;
            _advancing = true;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            TuringTestRunner.RecordRatingAndAdvance(null);
        }

        public void SubmitVerdictForAudit(bool guessedHuman, float likeness0to100, int confidence1to5, string cues = "AUDIT", string notes = "")
        {
            if (_advancing) return;
            _chosenHuman = guessedHuman;
            _confidence = Mathf.Clamp(confidence1to5, 1, 5);
            if (_likenessSlider != null) _likenessSlider.SetValueWithoutNotify(Mathf.Clamp(likeness0to100, 0f, 100f));
            _selectedCues.Clear();
            if (!string.IsNullOrEmpty(cues)) _selectedCues.Add(cues);
            if (_notesInput != null) _notesInput.text = notes ?? "";
            SubmitVerdict();
        }

        // ------------------------------------------------------------------ Builders
        private void BuildTopBar(RectTransform root)
        {
            var bar = Img(root, "TuringTopBar", PanelBg);
            Anchor(bar.rectTransform, 0.255f, 0.838f, 0.745f, 0.905f);
            _topBar = bar.gameObject;
            _topBarStripe = AddAccentStripe(bar.rectTransform, Accent);

            _topTitleText = Label(bar.rectTransform, "TURING TEST", 18f, TextCol, true);
            Anchor(_topTitleText.rectTransform, 0.020f, 0.48f, 0.61f, 0.94f);

            _topMetaText = Label(bar.rectTransform, "", 13f, DimCol);
            Anchor(_topMetaText.rectTransform, 0.020f, 0.06f, 0.61f, 0.48f);

            _topTimerText = Label(bar.rectTransform, "01:00", 22f, Accent, true);
            _topTimerText.alignment = TextAlignmentOptions.Center;
            Anchor(_topTimerText.rectTransform, 0.615f, 0.08f, 0.775f, 0.92f);

            var finishBtn = Btn(bar.rectTransform, "[F8] RATE NOW", 15f, FinishCurrentTrialEarly,
                new Color(Accent.r, Accent.g, Accent.b, 0.90f), new Color(0.06f, 0.06f, 0.06f));
            Anchor((RectTransform)finishBtn.transform, 0.785f, 0.14f, 0.985f, 0.86f);

            // 12-11: where the clip is (amber in its last 3 s), so the judge sees it end and restart
            var track = Img(bar.rectTransform, "ClipProgress", new Color(1f, 1f, 1f, 0.16f));
            Anchor(track.rectTransform, 0.015f, 0.0f, 0.985f, 0.06f);
            _progressFill = Img(track.rectTransform, "Fill", new Color(1f, 1f, 1f, 0.85f));
            Anchor(_progressFill.rectTransform, 0f, 0f, 0f, 1f);
        }

        /// <summary>12-11 (user: "make sure the viewer knows when the vid ends, when it restarts"): a short dark flash and a
        /// line in the middle of the screen whenever a looping clip starts again.</summary>
        private void BuildLoopCue(RectTransform root)
        {
            _cueFlash = Img(root, "LoopFlash", new Color(0f, 0f, 0f, 0f));
            Stretch(_cueFlash.rectTransform);
            var box = Img(root, "LoopCue", new Color(0.03f, 0.04f, 0.05f, 0.86f));
            Anchor(box.rectTransform, 0.30f, 0.62f, 0.70f, 0.68f);
            _cueLabel = Label(box.rectTransform, "", 20f, TextCol, true);
            _cueLabel.alignment = TextAlignmentOptions.Center;
            Stretch(_cueLabel.rectTransform);
            _cueFlash.gameObject.SetActive(false);
            box.gameObject.SetActive(false);
        }

        private void Cue(string text)
        {
            _cueAt = Time.unscaledTime;
            if (_cueLabel != null) _cueLabel.text = text;
        }

        private void UpdateLoopCue()
        {
            if (_cueFlash == null || _cueLabel == null) return;
            float ca = Time.unscaledTime - _cueAt;
            bool on = ca >= 0f && ca < 1.8f;
            var box = _cueLabel.transform.parent.gameObject;
            if (box.activeSelf != on) box.SetActive(on);
            bool flash = ca >= 0f && ca < 0.35f;
            if (_cueFlash.gameObject.activeSelf != flash) _cueFlash.gameObject.SetActive(flash);
            if (flash) _cueFlash.color = new Color(0f, 0f, 0f, 0.6f * (1f - ca / 0.35f));
            if (on)
            {
                float a = ca < 1.4f ? 1f : 1f - (ca - 1.4f) / 0.4f;
                _cueLabel.alpha = a;
                box.GetComponent<Image>().color = new Color(0.03f, 0.04f, 0.05f, 0.86f * a);
            }
        }

        /// <summary>Docked: the card is shrunk into the bottom-right corner over a looping clip, with no dimming, so the clip
        /// stays visible while the judge decides.</summary>
        private void SetDocked(bool docked)
        {
            if (_docked == docked || _verdictCard == null) return;
            _docked = docked;
            if (_verdictDim != null)
            {
                _verdictDim.color = new Color(0.02f, 0.025f, 0.035f, docked ? 0f : 0.82f);
                _verdictDim.raycastTarget = !docked;
            }
            if (docked)
            {
                _verdictCard.anchorMin = new Vector2(0.485f, -0.128f);
                _verdictCard.anchorMax = new Vector2(1.105f, 0.672f);
                _verdictCard.localScale = Vector3.one * 0.63f;
            }
            else
            {
                _verdictCard.anchorMin = new Vector2(0.19f, 0.10f);
                _verdictCard.anchorMax = new Vector2(0.81f, 0.90f);
                _verdictCard.localScale = Vector3.one;
            }
            _verdictCard.offsetMin = _verdictCard.offsetMax = Vector2.zero;
        }

        private void ShowDocked()
        {
            if (_topBar != null) _topBar.SetActive(true);
            if (_practicePanel != null) _practicePanel.SetActive(false);
            if (_scorecardPanel != null) _scorecardPanel.SetActive(false);
            bool show = _loopVerdictOpen && !_panelHidden;
            if (_verdictPanel != null && _verdictPanel.activeSelf != show) _verdictPanel.SetActive(show);
            SetDocked(true);
        }

        private void BuildPracticePanel(RectTransform root)
        {
            var dim = Img(root, "PracticeOverlay", new Color(0.02f, 0.025f, 0.035f, 0.78f));
            Stretch(dim.rectTransform);
            _practicePanel = dim.gameObject;

            var card = Img(dim.rectTransform, "PracticeCard", PanelBg);
            Anchor(card.rectTransform, 0.24f, 0.20f, 0.76f, 0.80f);
            _practiceStripe = AddAccentStripe(card.rectTransform, Cyan);

            var badge = Label(card.rectTransform, "CALIBRATION BRIEFING · PRACTICE PHASE", 14f, Cyan, true);
            Anchor(badge.rectTransform, 0.04f, 0.89f, 0.96f, 0.96f);

            _practiceTitle = Label(card.rectTransform, "PRACTICE COMPLETE", 30f, TextCol, true);
            Anchor(_practiceTitle.rectTransform, 0.04f, 0.77f, 0.96f, 0.885f);

            var bodyCard = Img(card.rectTransform, "PracticeBodyBox", SubCardBg);
            Anchor(bodyCard.rectTransform, 0.04f, 0.26f, 0.96f, 0.74f);
            _practiceBody = Label(bodyCard.rectTransform, "", 18f, TextCol);
            _practiceBody.textWrappingMode = TextWrappingModes.Normal;
            _practiceBody.alignment = TextAlignmentOptions.TopLeft;
            Anchor(_practiceBody.rectTransform, 0.03f, 0.05f, 0.97f, 0.95f);

            _practiceNextHint = Label(card.rectTransform, "", 15f, DimCol);
            Anchor(_practiceNextHint.rectTransform, 0.04f, 0.14f, 0.96f, 0.23f);

            var contBtn = Btn(card.rectTransform, "CONTINUE TO NEXT STEP", 22f, AdvancePracticeForAudit,
                new Color(Accent.r, Accent.g, Accent.b, 0.94f), new Color(0.05f, 0.05f, 0.05f));
            Anchor((RectTransform)contBtn.transform, 0.30f, 0.035f, 0.70f, 0.125f);
        }

        private void BuildVerdictPanel(RectTransform root)
        {
            var dim = Img(root, "VerdictOverlay", new Color(0.02f, 0.025f, 0.035f, 0.82f));
            Stretch(dim.rectTransform);
            _verdictPanel = dim.gameObject;
            _verdictDim = dim;

            var card = Img(dim.rectTransform, "VerdictCard", PanelBg);
            Anchor(card.rectTransform, 0.19f, 0.10f, 0.81f, 0.90f);
            _verdictCard = card.rectTransform;
            AddAccentStripe(card.rectTransform, Purple);
            var cr = card.rectTransform;

            _verdictHeader = Label(cr, "BLIND VERDICT", 26f, TextCol, true);
            Anchor(_verdictHeader.rectTransform, 0.03f, 0.905f, 0.72f, 0.980f);

            _verdictWatchedText = Label(cr, "WATCHED 0.0s", 16f, Accent, true);
            _verdictWatchedText.alignment = TextAlignmentOptions.MidlineRight;
            Anchor(_verdictWatchedText.rectTransform, 0.73f, 0.905f, 0.97f, 0.980f);

            // 1. Binary choice
            var q1 = Label(cr, "1. WHO CONTROLLED THIS SUBJECT?", 15f, DimCol, true);
            Anchor(q1.rectTransform, 0.03f, 0.835f, 0.97f, 0.890f);

            _humanChoiceBtn = Btn(cr, "REAL HUMAN  (RECORDED PLAYER)", 20f, () => SelectBinaryChoice(true), ChipBg, TextCol);
            Anchor((RectTransform)_humanChoiceBtn.transform, 0.03f, 0.715f, 0.485f, 0.830f);
            _humanChoiceBg = _humanChoiceBtn.GetComponent<Image>();

            _botChoiceBtn = Btn(cr, "AI BOT  (SYNTHETIC AGENT)", 20f, () => SelectBinaryChoice(false), ChipBg, TextCol);
            Anchor((RectTransform)_botChoiceBtn.transform, 0.515f, 0.715f, 0.97f, 0.830f);
            _botChoiceBg = _botChoiceBtn.GetComponent<Image>();

            // 2. Human-Likeness slider
            var q2 = Label(cr, "2. HUMAN-LIKENESS SCORE", 15f, DimCol, true);
            Anchor(q2.rectTransform, 0.03f, 0.640f, 0.56f, 0.695f);

            _likenessValueText = Label(cr, "50% · BORDERLINE", 18f, Accent, true);
            _likenessValueText.alignment = TextAlignmentOptions.MidlineRight;
            Anchor(_likenessValueText.rectTransform, 0.58f, 0.640f, 0.97f, 0.695f);

            var lMin = Label(cr, "0% ROBOT", 14f, Red, true);
            lMin.alignment = TextAlignmentOptions.MidlineRight;
            Anchor(lMin.rectTransform, 0.03f, 0.555f, 0.155f, 0.630f);

            _likenessSlider = CreateSlider(cr, 0.165f, 0.555f, 0.825f, 0.630f, v => RefreshLikenessText(v));

            var lMax = Label(cr, "100% HUMAN", 14f, Cyan, true);
            Anchor(lMax.rectTransform, 0.835f, 0.555f, 0.97f, 0.630f);

            // 3. Confidence (1-5)
            var q3 = Label(cr, "3. CONFIDENCE LEVEL", 15f, DimCol, true);
            Anchor(q3.rectTransform, 0.03f, 0.440f, 0.36f, 0.525f);

            for (int i = 0; i < 5; i++)
            {
                int confVal = i + 1;
                float x0 = 0.37f + i * 0.121f;
                float x1 = x0 + 0.114f;
                var b = Btn(cr, ConfidenceTags[i], 14f, () => { _confidence = confVal; RefreshConfidenceVisuals(); }, ChipBg, TextCol);
                Anchor((RectTransform)b.transform, x0, 0.440f, x1, 0.525f);
                _confBtns[i] = b;
                _confBgs[i] = b.GetComponent<Image>();
            }

            // 4. Behavioral cues
            var q4 = Label(cr, "4. KEY BEHAVIORAL CUES OBSERVED (OPTIONAL MULTI-SELECT)", 15f, DimCol, true);
            Anchor(q4.rectTransform, 0.03f, 0.365f, 0.97f, 0.420f);

            for (int i = 0; i < CueLabels.Length; i++)
            {
                string cue = CueLabels[i];
                int row = i / 3;
                int col = i % 3;
                float x0 = 0.03f + col * 0.318f;
                float x1 = x0 + 0.304f;
                float y1 = 0.358f - row * 0.068f;
                float y0 = y1 - 0.060f;
                var cb = Btn(cr, cue, 14f, () => ToggleCue(cue), ChipBg, TextCol);
                Anchor((RectTransform)cb.transform, x0, y0, x1, y1);
                _cueChips.Add((cb, cb.GetComponent<Image>(), cue));
            }

            // 5. Optional notes
            var q5 = Label(cr, "5. NOTES", 15f, DimCol, true);
            Anchor(q5.rectTransform, 0.03f, 0.130f, 0.18f, 0.205f);
            _notesInput = CreateNotesField(cr, 0.19f, 0.130f, 0.97f, 0.205f);

            // Footer + submit
            _verdictWarningText = Label(cr, "", 15f, Red, true);
            Anchor(_verdictWarningText.rectTransform, 0.03f, 0.025f, 0.57f, 0.105f);

            _submitVerdictBtn = Btn(cr, "SUBMIT VERDICT & CONTINUE", 20f, SubmitVerdict,
                new Color(Accent.r, Accent.g, Accent.b, 0.94f), new Color(0.05f, 0.05f, 0.05f));
            Anchor((RectTransform)_submitVerdictBtn.transform, 0.585f, 0.025f, 0.97f, 0.110f);
        }

        private void BuildScorecardPanel(RectTransform root)
        {
            var dim = Img(root, "ScorecardOverlay", new Color(0.02f, 0.025f, 0.035f, 0.88f));
            Stretch(dim.rectTransform);
            _scorecardPanel = dim.gameObject;

            var card = Img(dim.rectTransform, "ScorecardCard", PanelBg);
            Anchor(card.rectTransform, 0.10f, 0.06f, 0.90f, 0.94f);
            AddAccentStripe(card.rectTransform, Green);
            var cr = card.rectTransform;

            var title = Label(cr, "TURING TEST COMPLETE  ·  GROUND TRUTH REVEAL & SCORECARD", 26f, TextCol, true);
            Anchor(title.rectTransform, 0.025f, 0.915f, 0.975f, 0.980f);

            // 4 KPI cards
            _scoreKpiAcc = MakeKpiCard(cr, "OVERALL ACCURACY", Accent, 0.025f, 0.255f);
            _scoreKpiHuman = MakeKpiCard(cr, "HUMAN RECALL", Cyan, 0.265f, 0.495f);
            _scoreKpiBot = MakeKpiCard(cr, "BOT DETECTION", Purple, 0.505f, 0.735f);
            _scoreKpiFool = MakeKpiCard(cr, "HUMAN-BOT FOOL RATE", Green, 0.745f, 0.975f);

            var meansBg = Img(cr, "MeansStrip", SubCardBg);
            Anchor(meansBg.rectTransform, 0.025f, 0.700f, 0.975f, 0.762f);
            _scoreMeansText = Label(meansBg.rectTransform, "", 16f, TextCol, true);
            _scoreMeansText.alignment = TextAlignmentOptions.Center;
            Stretch(_scoreMeansText.rectTransform);

            // Header row
            var tblBg = Img(cr, "RevealTable", SubCardBg);
            Anchor(tblBg.rectTransform, 0.025f, 0.145f, 0.975f, 0.688f);
            var tr = tblBg.rectTransform;

            MakeColHeader(tr, "SUBJECT", 0.02f, 0.23f);
            MakeColHeader(tr, "TRUE AGENT", 0.23f, 0.50f);
            MakeColHeader(tr, "VERDICT", 0.50f, 0.64f);
            MakeColHeader(tr, "LIKENESS", 0.64f, 0.76f);
            MakeColHeader(tr, "CONF", 0.76f, 0.84f);
            MakeColHeader(tr, "OUTCOME", 0.84f, 0.98f);

            var vp = Rect(tr, "RowsViewport");
            var vpRt = vp.rectTransform();
            Anchor(vpRt, 0.01f, 0.02f, 0.99f, 0.90f);
            vp.AddComponent<RectMask2D>();
            var content = Rect(vpRt, "Content");
            _scoreRowsContent = content.rectTransform();
            _scoreRowsContent.anchorMin = new Vector2(0f, 1f);
            _scoreRowsContent.anchorMax = new Vector2(1f, 1f);
            _scoreRowsContent.pivot = new Vector2(0.5f, 1f);
            _scoreRowsContent.offsetMin = _scoreRowsContent.offsetMax = Vector2.zero;
            var vl = content.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 4f;
            vl.childControlHeight = true;
            vl.childControlWidth = true;
            vl.childForceExpandHeight = false;
            vl.padding = new RectOffset(4, 8, 4, 4);
            content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var sr = tblBg.gameObject.AddComponent<ScrollRect>();
            sr.viewport = vpRt;
            sr.content = _scoreRowsContent;
            sr.horizontal = false;
            sr.movementType = ScrollRect.MovementType.Clamped;

            _scorePathsText = Label(cr, "", 13f, DimCol);
            _scorePathsText.textWrappingMode = TextWrappingModes.Normal;
            Anchor(_scorePathsText.rectTransform, 0.025f, 0.025f, 0.60f, 0.130f);

            var againBtn = Btn(cr, "RUN AGAIN", 19f, () => TuringTestRunner.RestartSession(), ChipBg, TextCol);
            Anchor((RectTransform)againBtn.transform, 0.62f, 0.030f, 0.785f, 0.125f);

            var lobbyBtn = Btn(cr, "RETURN TO LOBBY", 19f, () => TuringTestRunner.ReturnToMenu(),
                new Color(Accent.r, Accent.g, Accent.b, 0.94f), new Color(0.05f, 0.05f, 0.05f));
            Anchor((RectTransform)lobbyBtn.transform, 0.80f, 0.030f, 0.975f, 0.125f);
        }

        private TMP_Text MakeKpiCard(RectTransform parent, string caption, Color accentCol, float x0, float x1)
        {
            var box = Img(parent, "Kpi_" + caption, SubCardBg);
            Anchor(box.rectTransform, x0, 0.778f, x1, 0.902f);
            AddAccentStripe(box.rectTransform, accentCol);

            var cap = Label(box.rectTransform, caption, 13f, DimCol, true);
            cap.alignment = TextAlignmentOptions.Center;
            Anchor(cap.rectTransform, 0.04f, 0.62f, 0.96f, 0.92f);

            var val = Label(box.rectTransform, "--", 26f, accentCol, true);
            val.alignment = TextAlignmentOptions.Center;
            Anchor(val.rectTransform, 0.04f, 0.08f, 0.96f, 0.64f);
            return val;
        }

        private void MakeColHeader(RectTransform parent, string title, float x0, float x1)
        {
            var l = Label(parent, title, 13f, DimCol, true);
            Anchor(l.rectTransform, x0, 0.905f, x1, 0.99f);
        }

        // ------------------------------------------------------------------ Populators & Logic
        private void UpdateTopBar(TuringTrialSpec spec, MatchManager mm)
        {
            if (spec == null) return;
            _topBarStripe.color = spec.isPractice ? Cyan : (TuringTestRunner.IsBlindActive ? Purple : Accent);
            if (_lastTopTitle != spec.blindLabel)
            {
                _lastTopTitle = spec.blindLabel;
                _topTitleText.text = spec.blindLabel;
            }

            var cfg = TuringTestRunner.ActiveConfig;
            string camStr = cfg == null ? "1P EYE" : cfg.cameraLock switch
            {
                TuringCameraLockMode.FirstPersonEye => "LOCKED: 1P EYE",
                TuringCameraLockMode.ChaseThirdPerson => "LOCKED: CHASE CAM",
                _ => "CAMERA: FREE [V]"
            };

            string subjStr;
            if (spec.isPractice || !TuringTestRunner.IsBlindActive)
                subjStr = TuringTestRunner.FocalSubject != null ? $"SUBJECT: {TuringTestRunner.FocalSubject.DisplayName}" : TuringTestRunner.DescribeSource(spec);
            else
                subjStr = "IDENTITY HIDDEN · OBSERVE AIM, FLICK & MOVEMENT";

            string metaText = $"{camStr}  ·  {subjStr}";
            if (cfg != null && cfg.showMoment && TuringTestRunner.SessionAllReplay && TuringTestRunner.IsReplayTrial(spec)
                && spec.clipStartMode == TuringClipStartMode.AutoAction)
            {
                // only what was asked for: whether such a moment was found depends on the soldier (that is in the results file)
                metaText = $"{metaText}  ·  {TuringMoments.Label(spec.moment)}";
            }
            if (_lastTopMeta != metaText)
            {
                _lastTopMeta = metaText;
                _topMetaText.text = metaText;
            }

            // replayed trials count down their clip (a looping trial's match clock never runs out)
            var rp = TelemetryMatchReplayer.IsPlaying ? TelemetryMatchReplayer.Instance : null;
            float rem = rp != null ? Mathf.Max(0f, rp.ClipDuration - rp.ClipElapsed)
                      : mm != null ? Mathf.Max(0f, mm.TimeRemaining) : Mathf.Max(0f, spec.durationSeconds - _watchedSeconds);
            int mins = Mathf.FloorToInt(rem / 60f);
            int secs = Mathf.FloorToInt(rem % 60f);
            bool looping = TuringTestRunner.LoopActive && rp != null;
            bool showEnds = looping && rem <= 3.05f;
            int endsSec = showEnds ? Mathf.CeilToInt(Mathf.Max(0.01f, rem)) : -1;
            int timerKey = showEnds ? (100000 + endsSec) : (mins * 60 + secs);
            if (timerKey != _lastTopTimerKey)
            {
                _lastTopTimerKey = timerKey;
                _topTimerText.text = showEnds ? $"ENDS {endsSec}" : $"{mins:00}:{secs:00}";
            }
            _topTimerText.color = looping ? (rem <= 3.05f ? Accent : TextCol) : rem <= 10f ? Red : Accent;
            if (_progressFill != null)
            {
                float frac = rp != null && rp.ClipDuration > 0.01f ? Mathf.Clamp01(rp.ClipElapsed / rp.ClipDuration)
                           : mm != null && spec.durationSeconds > 0.01f ? Mathf.Clamp01(1f - mm.TimeRemaining / Mathf.Max(spec.durationSeconds, 0.01f)) : 0f;
                _progressFill.rectTransform.anchorMax = new Vector2(frac, 1f);
                _progressFill.color = rem <= 3.05f ? Accent : new Color(1f, 1f, 1f, 0.85f);
            }
        }

        private void PopulatePracticeCard(TuringTrialSpec spec)
        {
            _practicePopulated = true;
            bool isHumanSample = spec.source == TuringTrialSource.HumanLogPlayback;
            bool standIn = spec.source == TuringTrialSource.HumanBot;   // no log of a person was found
            if (_practiceStripe != null) _practiceStripe.color = isHumanSample ? Cyan : standIn ? Accent : Red;
            string done = $"PRACTICE {spec.trialIndex + 1} COMPLETE  ·  ";

            if (isHumanSample)
            {
                _practiceTitle.text = done + "REAL HUMAN PLAYBACK";
                _practiceBody.text =
                    "You just watched a recorded REAL HUMAN player from match telemetry logs.\n\n" +
                    "Key human signatures to calibrate your eye on:\n" +
                    "  • Smooth minimum-jerk flick curves with slight overshoot & corrective micro-adjustments.\n" +
                    "  • Organic reaction delays (~160–240 ms) and peripheral FOV awareness gaps.\n" +
                    "  • Imperfect recoil recovery, counter-strafe hesitation, and contextual ADS/sprint shifts.\n\n" +
                    "Use this baseline when judging upcoming Blind Trials.";
            }
            else if (standIn)
            {
                _practiceTitle.text = done + "HUMAN-FITTED BOT, NO HUMAN LOG FOUND";
                _practiceBody.text =
                    "You just watched a HUMAN-FITTED BOT, not a person. There is no recorded match of a real player, " +
                    "so no trial of this session shows one.\n\n" +
                    "What this bot takes over from real players:\n" +
                    "  • Flicks that overshoot a little and are corrected.\n" +
                    "  • Reaction delays and a limited field of view.\n" +
                    "  • Imperfect recoil control.\n\n" +
                    "For a real test play one match first: it is recorded, and this page then uses it.";
            }
            else
            {
                _practiceTitle.text = done + "DUMB ROBOTIC BOT BASELINE";
                _practiceBody.text =
                    "You just watched a simulated DUMB BOT baseline.\n\n" +
                    "Key synthetic bot giveaways to spot quickly:\n" +
                    "  • Instantaneous linear angular snapping with near-zero natural overshoot or micro-tremor.\n" +
                    "  • Mechanical burst cadences and rigid pitch/yaw locking onto targets.\n" +
                    "  • Predictable patrol waypoints and uniform reaction timing.\n\n" +
                    "Next up: Main Blind Trials begin. Identities and HUD giveaways will be hidden.";
            }

            int nextIdx = TuringTestRunner.CurrentTrialIndex + 1;
            var next = (TuringTestRunner.Queue != null && nextIdx < TuringTestRunner.Queue.Length)
                ? TuringTestRunner.Queue[nextIdx] : null;
            _practiceNextHint.text = next != null
                ? $"NEXT STEP: {next.blindLabel}  ({next.durationSeconds:0}s)"
                : "NEXT STEP: FINAL SCORECARD";
        }

        private void PopulateVerdictCard(TuringTrialSpec spec)
        {
            _verdictPopulated = true;
            if (spec == null) return;
            _verdictHeader.text = $"VERDICT  ·  {spec.blindLabel}";
            _verdictWatchedText.text = $"WATCHED {_watchedSeconds:0.0}s";
            _verdictWarningText.text = "";
        }

        private void SelectBinaryChoice(bool isHuman)
        {
            _chosenHuman = isHuman;
            if (_verdictWarningText != null) _verdictWarningText.text = "";
            RefreshVerdictChoiceVisuals();
        }

        private void RefreshVerdictChoiceVisuals()
        {
            if (_humanChoiceBg != null)
            {
                bool on = _chosenHuman.HasValue && _chosenHuman.Value;
                _humanChoiceBg.color = on ? new Color(Cyan.r, Cyan.g, Cyan.b, 0.30f) : ChipBg;
                var txt = _humanChoiceBtn != null ? _humanChoiceBtn.GetComponentInChildren<TMP_Text>() : null;
                if (txt != null) txt.color = on ? Cyan : TextCol;
            }
            if (_botChoiceBg != null)
            {
                bool on = _chosenHuman.HasValue && !_chosenHuman.Value;
                _botChoiceBg.color = on ? new Color(Red.r, Red.g, Red.b, 0.30f) : ChipBg;
                var txt = _botChoiceBtn != null ? _botChoiceBtn.GetComponentInChildren<TMP_Text>() : null;
                if (txt != null) txt.color = on ? Red : TextCol;
            }
        }

        private void RefreshConfidenceVisuals()
        {
            for (int i = 0; i < 5; i++)
            {
                bool on = _confidence == (i + 1);
                if (_confBgs[i] != null) _confBgs[i].color = on ? ChipActiveBg : ChipBg;
                var t = _confBtns[i] != null ? _confBtns[i].GetComponentInChildren<TMP_Text>() : null;
                if (t != null) t.color = on ? Accent : TextCol;
            }
        }

        private void ToggleCue(string cue)
        {
            if (_selectedCues.Contains(cue)) _selectedCues.Remove(cue);
            else _selectedCues.Add(cue);
            RefreshCueVisuals();
        }

        private void RefreshCueVisuals()
        {
            foreach (var (btn, bg, cue) in _cueChips)
            {
                bool on = _selectedCues.Contains(cue);
                if (bg != null) bg.color = on ? new Color(Accent.r, Accent.g, Accent.b, 0.25f) : ChipBg;
                var t = btn != null ? btn.GetComponentInChildren<TMP_Text>() : null;
                if (t != null) t.color = on ? Accent : DimCol;
            }
        }

        private void RefreshLikenessText(float val)
        {
            if (_likenessValueText == null) return;
            int pct = Mathf.RoundToInt(val);
            string tag = pct < 25 ? "OBVIOUS BOT"
                : pct < 45 ? "LIKELY BOT"
                : pct <= 55 ? "BORDERLINE"
                : pct < 75 ? "HUMAN-LIKE"
                : "REAL HUMAN";
            _likenessValueText.text = $"{pct}% · {tag}";
            _likenessValueText.color = pct >= 56 ? Cyan : (pct <= 44 ? Red : Accent);
        }

        private void SubmitVerdict()
        {
            if (_advancing) return;
            if (!_chosenHuman.HasValue)
            {
                if (_verdictWarningText != null)
                    _verdictWarningText.text = "SELECT 'REAL HUMAN' OR 'AI BOT' ABOVE BEFORE SUBMITTING.";
                return;
            }

            _advancing = true;
            var rating = new TuringTrialRating
            {
                guessedHuman = _chosenHuman.Value,
                humanLikeness0to100 = _likenessSlider != null ? _likenessSlider.value : 50f,
                confidence1to5 = _confidence,
                cueTags = _selectedCues.Count > 0 ? string.Join(";", _selectedCues) : "",
                notes = _notesInput != null ? _notesInput.text.Trim() : "",
                watchedSeconds = _watchedSeconds,
                loopPasses = _loopPasses
            };
            SetDocked(false);

            Time.timeScale = 1f;
            AudioListener.pause = false;
            bool finishedAll = TuringTestRunner.RecordRatingAndAdvance(rating);
            if (finishedAll)
            {
                _advancing = false;
                ShowOnly(_scorecardPanel);
                PopulateScorecard();
            }
        }

        private void PopulateScorecard()
        {
            _scorecardPopulated = true;
            var sc = TuringTestRunner.ComputeScorecard();

            _scoreKpiAcc.text = $"{sc.overallAccuracyPct:0}% ({sc.correctCount}/{sc.mainTrialCount})";
            _scoreKpiHuman.text = sc.humanTotal > 0 ? $"{sc.humanRecallPct:0}% ({sc.humanRecalled}/{sc.humanTotal})" : "N/A";
            _scoreKpiBot.text = sc.botTotal > 0 ? $"{sc.botDetectionPct:0}% ({sc.botDetected}/{sc.botTotal})" : "N/A";
            _scoreKpiFool.text = sc.humanBotTotal > 0 ? $"{sc.humanBotFoolRatePct:0}% ({sc.humanBotFooled}/{sc.humanBotTotal})" : "N/A";

            _scoreMeansText.text =
                $"MEAN HUMAN-LIKENESS  ·  REAL HUMAN: {(sc.humanTotal > 0 ? $"{sc.meanLikenessHuman:0.0}%" : "--")}   |   " +
                $"HUMAN BOT: {(sc.humanBotTotal > 0 ? $"{sc.meanLikenessHumanBot:0.0}%" : "--")}   |   " +
                $"LLM BOT: {(sc.llmBotTotal > 0 ? $"{sc.meanLikenessLlmBot:0.0}%" : "--")}   |   " +
                $"DUMB BOT: {(sc.dumbBotTotal > 0 ? $"{sc.meanLikenessDumbBot:0.0}%" : "--")}";

            for (int i = _scoreRowsContent.childCount - 1; i >= 0; i--)
                Destroy(_scoreRowsContent.GetChild(i).gameObject);

            foreach (var r in TuringTestRunner.Ratings)
            {
                if (r.isPractice) continue;
                var row = Img(_scoreRowsContent, "RevealRow", new Color(0.10f, 0.12f, 0.16f, 0.85f));
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = 40f;
                var rr = row.rectTransform;

                string truthStr = r.trueSource switch
                {
                    TuringTrialSource.HumanLogPlayback => "REAL HUMAN LOG",
                    TuringTrialSource.HumanBot => $"HUMAN BOT ({r.trueSubtype}, D{r.trueDifficulty})",
                    TuringTrialSource.LlmBot => $"LLM BOT ({r.trueLlmMode}, D{r.trueDifficulty})",
                    _ => $"DUMB BOT (D{r.trueDifficulty})"
                };

                string guessStr = r.guessedHuman ? "HUMAN" : "BOT";
                string outcomeStr;
                Color outcomeCol;
                if (r.correct)
                {
                    outcomeStr = r.trueSource == TuringTrialSource.HumanLogPlayback ? "CORRECT HUMAN" : "DETECTED BOT";
                    outcomeCol = Green;
                }
                else
                {
                    outcomeStr = r.trueSource != TuringTrialSource.HumanLogPlayback ? "BOT FOOLED YOU!" : "MISSED HUMAN";
                    outcomeCol = r.trueSource == TuringTrialSource.HumanBot ? Accent : Red;
                }

                AddCellText(rr, r.blindLabel, 0.02f, 0.23f, TextCol);
                AddCellText(rr, truthStr, 0.23f, 0.50f, r.trueSource == TuringTrialSource.HumanLogPlayback ? Cyan : TextCol);
                AddCellText(rr, guessStr, 0.50f, 0.64f, r.guessedHuman ? Cyan : Purple);
                AddCellText(rr, $"{r.humanLikeness0to100:0}%", 0.64f, 0.76f, TextCol);
                AddCellText(rr, $"{r.confidence1to5}/5", 0.76f, 0.84f, DimCol);
                AddCellText(rr, outcomeStr, 0.84f, 0.98f, outcomeCol, true);
            }

            _scorePathsText.text =
                $"EXPORTED CSV: {TuringTestRunner.ExportedCsvPath}\n" +
                $"EXPORTED JSON: {TuringTestRunner.ExportedJsonPath}";
        }

        private void AddCellText(RectTransform parent, string text, float x0, float x1, Color col, bool bold = false)
        {
            var l = Label(parent, text, 14f, col, bold);
            l.overflowMode = TextOverflowModes.Ellipsis;
            Anchor(l.rectTransform, x0, 0.05f, x1, 0.95f);
        }

        // ------------------------------------------------------------------ UI Primitives
        private Image AddAccentStripe(RectTransform panel, Color col)
        {
            var bar = Img(panel, "TopAccent", col);
            bar.raycastTarget = false;
            Anchor(bar.rectTransform, 0f, 0.992f, 1f, 1f);
            return bar;
        }

        private Slider CreateSlider(RectTransform parent, float x0, float y0, float x1, float y1, Action<float> onChanged)
        {
            var go = new GameObject("LikenessSlider", typeof(RectTransform), typeof(Slider));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            Anchor(rt, x0, y0, x1, y1);

            var bg = Img(rt, "Background", new Color(1f, 1f, 1f, 0.14f));
            bg.raycastTarget = true;
            Anchor(bg.rectTransform, 0f, 0.30f, 1f, 0.70f);

            var fillArea = Rect(rt, "Fill Area");
            var faRt = (RectTransform)fillArea.transform;
            Anchor(faRt, 0f, 0.30f, 1f, 0.70f);
            faRt.offsetMin = new Vector2(8f, 0f);
            faRt.offsetMax = new Vector2(-8f, 0f);

            var fill = Img(faRt, "Fill", Accent);
            fill.raycastTarget = false;
            Stretch(fill.rectTransform);

            var handleArea = Rect(rt, "Handle Slide Area");
            var haRt = (RectTransform)handleArea.transform;
            Stretch(haRt);
            haRt.offsetMin = new Vector2(12f, 0f);
            haRt.offsetMax = new Vector2(-12f, 0f);

            var handle = Img(haRt, "Handle", new Color(1f, 0.96f, 0.86f, 1f));
            handle.rectTransform.anchorMin = new Vector2(0f, 0.12f);
            handle.rectTransform.anchorMax = new Vector2(0f, 0.88f);
            handle.rectTransform.sizeDelta = new Vector2(22f, 0f);

            var sl = go.GetComponent<Slider>();
            sl.fillRect = fill.rectTransform;
            sl.handleRect = handle.rectTransform;
            sl.targetGraphic = handle;
            sl.direction = Slider.Direction.LeftToRight;
            sl.minValue = 0f;
            sl.maxValue = 100f;
            sl.wholeNumbers = true;
            sl.SetValueWithoutNotify(50f);
            sl.onValueChanged.AddListener(v => onChanged?.Invoke(v));
            return sl;
        }

        private TMP_InputField CreateNotesField(RectTransform parent, float x0, float y0, float x1, float y1)
        {
            var box = Img(parent, "NotesField", ChipBg);
            Anchor(box.rectTransform, x0, y0, x1, y1);

            var vp = Rect(box.rectTransform, "Text Area");
            var vpRt = (RectTransform)vp.transform;
            Anchor(vpRt, 0.02f, 0.08f, 0.98f, 0.92f);
            vp.AddComponent<RectMask2D>();

            var ph = Label(vpRt, "Optional notes (e.g. overshoot arcs, instant snaps, reaction latency)...", 15f, DimCol);
            Stretch(ph.rectTransform);

            var txt = Label(vpRt, "", 15f, TextCol);
            Stretch(txt.rectTransform);

            var field = box.gameObject.AddComponent<TMP_InputField>();
            field.textViewport = vpRt;
            field.textComponent = txt;
            field.placeholder = ph;
            field.characterLimit = 140;
            if (txt.font != null) field.fontAsset = txt.font;
            return field;
        }

        private Button Btn(Transform parent, string text, float size, Action onClick, Color bg, Color textCol)
        {
            var img = Img(parent, "Btn_" + text, bg);
            var b = img.gameObject.AddComponent<Button>();
            var cb = b.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.22f, 1.22f, 1.22f, 1f);
            cb.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            cb.selectedColor = Color.white;
            cb.fadeDuration = 0.08f;
            b.colors = cb;
            b.onClick.AddListener(() => onClick?.Invoke());

            var l = Label(img.rectTransform, text, size, textCol, true);
            l.alignment = TextAlignmentOptions.Center;
            l.enableAutoSizing = true;
            l.fontSizeMin = 10f;
            l.fontSizeMax = size;
            Stretch(l.rectTransform);
            return b;
        }

        private TMP_Text Label(Transform parent, string text, float size, Color color, bool heading = false)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            if (_theme != null && (heading ? _theme.headingFont : _theme.bodyFont) != null)
                t.font = heading ? _theme.headingFont : _theme.bodyFont;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.richText = true;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.alignment = TextAlignmentOptions.MidlineLeft;
            return t;
        }

        private static Image Img(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = color;
            return img;
        }

        private static GameObject Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        private static void Anchor(RectTransform rt, float x0, float y0, float x1, float y1)
        {
            rt.anchorMin = new Vector2(x0, y0);
            rt.anchorMax = new Vector2(x1, y1);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
    }
}
