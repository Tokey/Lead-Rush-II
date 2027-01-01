using System.Collections.Generic;
using System.Text;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LR2.UI
{
    /// <summary>Pause menu (Esc), settings, scoreboard (hold Tab) and end-of-match screen.</summary>
    public class GameMenuController : MonoBehaviour
    {
        [Header("Panels")]
        public CanvasGroup pausePanel;
        public CanvasGroup settingsPanel;
        public CanvasGroup scoreboardPanel;
        public CanvasGroup endPanel;

        [Header("Pause buttons")]
        public Button resumeButton;
        public Button settingsButton;
        public Button restartButton;
        public Button menuButton;
        public Button quitButton;
        public Button settingsBackButton;

        [Header("Scoreboard")]
        public TMP_Text scoreboardTitle;
        public TMP_Text scoreboardBody;

        [Header("End screen")]
        public TMP_Text endTitle;
        public TMP_Text endSubtitle;
        public TMP_Text endScoreboard;
        public Button endRestartButton;
        public Button endMenuButton;

        public bool IsPaused { get; private set; }
        /// <summary>B224: the frame the match went on in. The press that chose RESUME on a gamepad is also jump or crouch.</summary>
        public static int ResumedFrame { get; private set; } = -1;
        private float _endShownAt = -1f;
        private float _aiAutoAdvanceAt = -1f;
        private bool _aiAutoAdvanceCancelled;
        private bool _nextActionTriggered;
        private GameObject _expBarGo;
        private TMP_Text _expStatusText;
        private Button _holdAutoBtn;
        private GameObject _ratePromptGo;
        private GameObject _rateMinLabelGo;
        private GameObject _rateMaxLabelGo;
        private Slider _rateSlider;
        private TMP_Text _rateValueText;
        private bool _ratingTouched;
        private bool _showRateSlider;
        private string _baseRestartLabel;
        private string _baseMenuLabel;
        private float _baseSubtitleFontSize;
        private Color _baseRestartBgColor;
        private bool _hasBaseRestartBgColor;
        private Vector2 _baseScoreboardPos, _baseScoreboardSize;
        private float _baseScoreboardFontSize;
        private Vector2 _baseRestartPos, _baseRestartSize;
        private Vector2 _baseMenuPos, _baseMenuSize;
        private int _baseRestartSiblingIndex = -1;
        private int _baseMenuSiblingIndex = -1;
        private LR2UIFocus _focus;
        /// <summary>Scripted pictures (LR2UiTour): shows the scoreboard as holding Tab does.</summary>
        internal bool PictureScoreboard;
        private Selectable _settingsFirst;
        private const float ConfirmAfterSeconds = 5f; // B224: a match this young is not worth a question

        private void Awake()
        {
            Show(pausePanel, false);
            Show(settingsPanel, false);
            Show(scoreboardPanel, false);
            Show(endPanel, false);
            Polish();
            if (endScoreboard != null)
            {
                _baseScoreboardPos = endScoreboard.rectTransform.anchoredPosition;
                _baseScoreboardSize = endScoreboard.rectTransform.sizeDelta;
                _baseScoreboardFontSize = endScoreboard.fontSize;
            }
            if (endSubtitle != null) _baseSubtitleFontSize = endSubtitle.fontSize;
            if (endRestartButton != null)
            {
                var rt = (RectTransform)endRestartButton.transform;
                _baseRestartPos = rt.anchoredPosition;
                _baseRestartSize = rt.sizeDelta;
                var lbl = endRestartButton.GetComponentInChildren<TMP_Text>(true);
                if (lbl != null) _baseRestartLabel = lbl.text;
                var bg = endRestartButton.GetComponent<Image>();
                if (bg != null) { _baseRestartBgColor = bg.color; _hasBaseRestartBgColor = true; }
                _baseRestartSiblingIndex = endRestartButton.transform.GetSiblingIndex();
            }
            if (endMenuButton != null)
            {
                var rt = (RectTransform)endMenuButton.transform;
                _baseMenuPos = rt.anchoredPosition;
                _baseMenuSize = rt.sizeDelta;
                var lbl = endMenuButton.GetComponentInChildren<TMP_Text>(true);
                if (lbl != null) _baseMenuLabel = lbl.text;
                _baseMenuSiblingIndex = endMenuButton.transform.GetSiblingIndex();
            }
            Bind(resumeButton, Resume);
            Bind(settingsButton, () => { Show(pausePanel, false); Show(settingsPanel, true); _settingsPanel?.OnPanelOpened(); });
            Bind(settingsBackButton, () => { Show(settingsPanel, false); _settingsPanel?.OnPanelClosed(); PlayUiBack(); Show(pausePanel, IsPaused); });
            Bind(restartButton, () => AskToLeave(Leave.Restart, restartButton));
            Bind(menuButton, () => AskToLeave(Leave.Menu, menuButton));
            Bind(quitButton, () => AskToLeave(Leave.Quit, quitButton));
            var sp = settingsPanel != null ? settingsPanel.GetComponentInChildren<SettingsPanel>(true) : null;
            _settingsPanel = sp;
            if (sp != null && sp.tabButtons != null && sp.tabButtons.Length > 0) _settingsFirst = sp.tabButtons[0];
            Bind(endRestartButton, TriggerEndPrimaryAction);
            Bind(endMenuButton, TriggerEndSecondaryAction);
        }

        /// <summary>True while the score list is on the screen (the HUD keeps its medal banner off it).</summary>
        public static bool ScoreboardShown { get; private set; }
        /// <summary>The end screen stands: the last hit marker and the medal of the fight go.</summary>
        public static bool EndShown { get; private set; }

        private LR2ScoreTable _tabTable, _endTable;
        private TMP_Text _pauseHint;
        private SettingsPanel _settingsPanel;

        private static void PlayUiBack()
        {
            if (!SettingsPanel.SettingsFixEnabled) return;
            var cs = LR2.Audio.LR2CommonSounds.Instance;
            if (cs != null && cs.uiBack != null && cs.uiBack.IsValid) LR2.Audio.LR2QolAudio.Play2D(cs.uiBack);
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!SettingsPanel.SettingsFixEnabled) return;
            var mm = MatchManager.Instance;
            bool activeLive = mm != null && mm.State == MatchState.Playing
                && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2TweakProbe")) && !SkirmishSetup.PlayerSpectates
                && !ReplayStudio.IsActive && !TuringTestRunner.IsSessionActive
                && !LR2.Net.NetConsole.Visible;
            if (!hasFocus)
            {
                if (activeLive && !IsPaused && MatchManager.NetRole == MatchManager.NetMatchRole.Off)
                    Pause();
            }
            else if (activeLive && !IsPaused && !TacticalChatSystem.IsTyping && !LR2Confirm.IsOpen && Cursor.lockState != CursorLockMode.Locked)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        /// <summary>The panels as they leave the prefab, in the look of the lobby and the settings: only places, sizes and colours.</summary>
        private void Polish()
        {
            foreach (var b in new[] { resumeButton, settingsButton, restartButton, menuButton, quitButton, endRestartButton, endMenuButton })
            {
                LR2UIPolish.Button(b, b == resumeButton || b == endRestartButton, 26f);
                if (b != null) b.gameObject.AddComponent<LR2FocusMark>();
            }
            if (pausePanel != null && pausePanel.transform.Find("ControlsHint") is Transform hint && hint.TryGetComponent<TMP_Text>(out _pauseHint))
            {
                _pauseHint.fontSize = 20f;
                _pauseHint.color = new Color(1f, 1f, 1f, 0.92f);
            }
            // titles and lines that stand on the shaded picture of the match
            foreach (var g in new[] { pausePanel, scoreboardPanel, endPanel })
                if (g != null) foreach (var t in g.GetComponentsInChildren<TMP_Text>(true)) if (t.GetComponentInParent<Selectable>(true) == null) LR2UIPolish.OnScene(t);
            if (scoreboardTitle != null) scoreboardTitle.rectTransform.anchoredPosition += new Vector2(0f, 24f);
            // the end screen had 400 units for the list: twelve names came out at 15 points. Title and line go up, the list gets 500; the
            // title stays under the black bar of a killcam that still runs.
            if (endTitle != null) { endTitle.rectTransform.anchoredPosition = new Vector2(0f, 354f); endTitle.fontSize = 100f; }
            if (endSubtitle != null) endSubtitle.rectTransform.anchoredPosition = new Vector2(0f, 286f);
            if (endScoreboard != null)
            {
                endScoreboard.rectTransform.anchoredPosition = new Vector2(0f, 5f);
                endScoreboard.rectTransform.sizeDelta = new Vector2(900f, 502f);
            }
        }

        private enum Leave { Restart, Menu, Quit }

        /// <summary>B224: Restart, Main Menu and Quit of the pause menu ask first when something would be lost.</summary>
        private void AskToLeave(Leave what, Button from)
        {
            System.Action act = () =>
            {
                if (what == Leave.Quit) { Quit(); return; }
                Resume();
                if (what == Leave.Restart) MatchManager.Instance?.RestartMatch();
                else MatchManager.Instance?.QuitToMenu();
            };
            var mm = MatchManager.Instance;
            var role = MatchManager.NetRole;
            bool session = TuringTestRunner.IsSessionActive || ExperimentSessionRunner.IsSessionActive;
            bool running = mm != null && mm.State != MatchState.None && mm.State != MatchState.Ended;
            bool played = running && mm.State == MatchState.Playing && mm.ElapsedPlayingSeconds > ConfirmAfterSeconds;
            // a host leaving ends it for the others however young the match is; a client cannot restart at all
            bool ask = role == MatchManager.NetMatchRole.Server ? running
                : role == MatchManager.NetMatchRole.Client ? played && what != Leave.Restart
                : session || (played && !ReplayStudio.IsActive);
            if (!ask) { act(); return; }

            string body = role == MatchManager.NetMatchRole.Server
                    ? (what == Leave.Restart ? "The match restarts for everyone." : "The match ends for everyone.")
                : role == MatchManager.NetMatchRole.Client ? "You leave the match. It goes on for the others."
                : session && what != Leave.Restart ? "The session ends and the match in progress is lost."
                : "The match in progress is lost.";
            string title = what == Leave.Restart ? "RESTART MATCH" : what == Leave.Menu ? "LEAVE MATCH" : "QUIT THE GAME";
            string action = what == Leave.Restart ? "RESTART" : what == Leave.Menu ? "MAIN MENU" : "QUIT";
            LR2Confirm.Ask(title, body, action, from, act);
        }

        private float _endFocusFrom = -1f;
        private void TickFocus(bool ended)
        {
            if (!ended) _endFocusFrom = -1f;
            CanvasGroup screen = null;
            Selectable first = null;
            if (ended)
            {
                // a player still jumping when the match ends must not press PLAY AGAIN with the same button
                if (endPanel != null && endPanel.alpha > 0.9f)
                {
                    if (_endFocusFrom < 0f) _endFocusFrom = Time.unscaledTime;
                    if (Time.unscaledTime - _endFocusFrom > 1f && !TacticalChatSystem.EnterStillComing) { screen = endPanel; first = endRestartButton; }
                }
            }
            else if (settingsPanel != null && settingsPanel.alpha > 0.5f) { screen = settingsPanel; first = _settingsFirst; }
            else if (IsPaused && pausePanel != null && pausePanel.alpha > 0.5f) { screen = pausePanel; first = resumeButton; }
            _focus.Tick(screen, first);
        }

        private void TriggerEndPrimaryAction()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            if (ExperimentSessionRunner.IsSessionActive)
            {
                if (_nextActionTriggered) return;
                _nextActionTriggered = true;
                if (_showRateSlider && !_ratingTouched && _rateSlider != null)
                    ExperimentSessionRunner.RecordBlindRating(_rateSlider.value / 100f, "default_unmoved");
                ExperimentSessionRunner.AdvanceToNextMatch();
            }
            else
            {
                MatchManager.Instance?.RestartMatch();
            }
        }

        private void TriggerEndSecondaryAction()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            if (TuringTestRunner.IsSessionActive)
            {
                if (_nextActionTriggered) return;
                _nextActionTriggered = true;
                TuringTestRunner.AbortSession();
            }
            else if (ExperimentSessionRunner.IsSessionActive)
            {
                if (_nextActionTriggered) return;
                _nextActionTriggered = true;
                ExperimentSessionRunner.AbortSession();
            }
            else
            {
                MatchManager.Instance?.QuitToMenu();
            }
        }

        private static void Bind(Button b, UnityEngine.Events.UnityAction a)
        {
            if (b != null) b.onClick.AddListener(a);
        }

        private static void EnsureEventSystemReady()
        {
            if (UnityEngine.EventSystems.EventSystem.current != null) return;
            var existing = FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>();
            if (existing != null) return;
            var esGo = new GameObject("EventSystem",
                typeof(UnityEngine.EventSystems.EventSystem),
                typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
            DontDestroyOnLoad(esGo);
        }

        private void Update()
        {
            var kb = Keyboard.current;
            var mm = MatchManager.Instance;
            bool ended = mm != null && mm.State == MatchState.Ended;

            if (LR2Confirm.Blocking)
            {
                // the match ended or another PC closed the menu while the question was open: drop it
                if (ended || !IsPaused) LR2Confirm.Cancel();
                if (!ended) return;
            }
            TickFocus(ended);

            // B224: Start opens and closes the pause menu on a gamepad, east goes back inside it
            var pad = LR2UIFocus.Enabled ? Gamepad.current : null;
            bool padBack = pad != null && (pad.startButton.wasPressedThisFrame || (IsPaused && pad.buttonEast.wasPressedThisFrame));

            // Escape that closes an open chat line does only that, whichever of the two components runs first
            bool chatHasEscape = TacticalChatSystem.IsTyping || TacticalChatSystem.ClosedFrame == Time.frameCount;
            bool wheelHasEscape = OrderWheel.InputQoLEnabled && (OrderWheel.IsOpen || OrderWheel.ClosedFrame == Time.frameCount);
            bool rebindHasEscape = SettingsPanel.SettingsFixEnabled && (SettingsPanel.IsRebinding || SettingsPanel.RebindClosedFrame == Time.frameCount);
            if (((kb != null && kb.escapeKey.wasPressedThisFrame && !chatHasEscape && !wheelHasEscape && !rebindHasEscape) || (padBack && !rebindHasEscape)) && !ended)
            {
                if (settingsPanel != null && settingsPanel.alpha > 0.5f)
                {
                    Show(settingsPanel, false);
                    _settingsPanel?.OnPanelClosed();
                    PlayUiBack();
                    Show(pausePanel, true);
                }
                else if (IsPaused) Resume();
                else Pause();
            }
            // B224: a player without a mouse had no way into the pause menu. The first arrow or Tab press gives Resume the
            // focus, as on the main menu. Mouse players see no highlight until they press one of these keys.
            else if (kb != null && !ended && IsPaused && pausePanel != null && pausePanel.alpha > 0.5f
                && (kb.upArrowKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame))
            {
                var es = UnityEngine.EventSystems.EventSystem.current;
                var sel = es != null ? es.currentSelectedGameObject : null;
                // A button of the closed settings panel stays selected and active; only its canvas group is off.
                var held = sel != null ? sel.GetComponent<Selectable>() : null;
                if (es != null && (held == null || !held.IsActive() || !held.IsInteractable()) && resumeButton != null && resumeButton.interactable)
                    es.SetSelectedGameObject(resumeButton.gameObject);
            }

            bool blindTuring = TuringTestRunner.IsBlindActive;
            bool sideBySide = ReplayStudio.Mode == ReplayStudioMode.SideBySide;
            bool tab = (PictureScoreboard || (kb != null && kb.tabKey.isPressed)) && !IsPaused && !ended && !blindTuring && !sideBySide
                && (!HUDController.HudScoreFixEnabled || !TacticalChatSystem.IsTyping);
            bool justOpenedTab = tab && !ScoreboardShown;
            Show(scoreboardPanel, tab);
            ScoreboardShown = tab;
            EndShown = ended && endPanel != null && endPanel.alpha > 0.01f;
            if (tab) FillScoreboard(scoreboardBody, justOpenedTab);

            if (ended)
            {
                if (IsPaused || (pausePanel != null && pausePanel.alpha > 0.01f) || (settingsPanel != null && settingsPanel.alpha > 0.01f))
                {
                    bool settingsWasOpen = settingsPanel != null && settingsPanel.alpha > 0.01f;
                    IsPaused = false;
                    Show(pausePanel, false);
                    Show(settingsPanel, false);
                    if (settingsWasOpen) _settingsPanel?.OnPanelClosed();
                    Show(scoreboardPanel, false);
                }
                if (Time.timeScale != 1f) Time.timeScale = 1f;
                if (AudioListener.pause) AudioListener.pause = false;
                if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
                if (!Cursor.visible) Cursor.visible = true;

                if (TuringTestRunner.IsSessionActive || ReplayStudio.IsActive)
                {
                    if (endPanel != null && endPanel.alpha > 0.01f) Show(endPanel, false);
                    return;
                }

                if (!LR2.World.ExperimentTelemetryRecorder.IsIdleOrSaveComplete) return;
                if (_endShownAt < 0f) _endShownAt = Time.unscaledTime;
                float revealDelay = ExperimentSessionRunner.IsSessionActive ? 0.35f : (mm.IsAimLabMode ? 0.5f : 1.6f);
                if (Time.unscaledTime - _endShownAt > revealDelay && endPanel != null && endPanel.alpha < 1f)
                {
                    EnsureEventSystemReady();
                    Show(endPanel, true);
                    FillEnd(mm);
                }
                if (endPanel != null && endPanel.alpha > 0.9f && ExperimentSessionRunner.IsSessionActive && !_nextActionTriggered)
                {
                    // with a button focused, Enter already presses it through the input module
                    var es = UnityEngine.EventSystems.EventSystem.current;
                    var held = LR2UIFocus.Enabled && es != null ? es.currentSelectedGameObject : null;
                    bool onButton = held != null && held.activeInHierarchy && held.TryGetComponent<Button>(out _);
                    if (!onButton && kb != null && !TacticalChatSystem.EnterStillComing && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
                    {
                        TriggerEndPrimaryAction();
                        return;
                    }
                    if (_aiAutoAdvanceAt > 0f && !_aiAutoAdvanceCancelled)
                    {
                        float left = _aiAutoAdvanceAt - Time.unscaledTime;
                        if (_expStatusText != null)
                            _expStatusText.text = $"AI VS AI  ·  ADVANCING TO NEXT MATCH IN {Mathf.Max(0f, left):0.0}S";
                        if (left <= 0f)
                        {
                            _aiAutoAdvanceAt = -1f;
                            TriggerEndPrimaryAction();
                        }
                    }
                }
            }
        }

        public void Pause()
        {
            IsPaused = true;
            // B320: a network match goes on for everyone else; the menu opens over the running game and this PC's
            // soldier stands still (no input reaches it while the cursor is free)
            if (MatchManager.NetRole == MatchManager.NetMatchRole.Off)
            {
                Time.timeScale = 0f;
                AudioListener.pause = true;
            }
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (_pauseHint != null)
                _pauseHint.text = $"SCORES  <color=#FFB547>TAB</color>      MAP  <color=#FFB547>{KeyName("Map")}</color>      ORDERS  <color=#FFB547>{KeyName("OrderWheel")}</color>      CHAT  <color=#FFB547>T</color>      EVERY KEY IS IN THE SETTINGS";
            PlayUiBack();
            Show(pausePanel, true);
        }

        private static string KeyName(string action)
        {
            string k = LR2Bindings.GetDisplayString(action, 0);
            return string.IsNullOrEmpty(k) ? "-" : k.ToUpperInvariant();
        }

        public void Resume()
        {
            bool settingsWasOpen = settingsPanel != null && settingsPanel.alpha > 0.01f;
            IsPaused = false;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Show(pausePanel, false);
            Show(settingsPanel, false);
            if (settingsWasOpen) _settingsPanel?.OnPanelClosed();
            PlayUiBack();
            ResumedFrame = Time.frameCount;
            _focus.Tick(null, null); // the focus must not stay on a hidden pause button
            var mm = MatchManager.Instance;
            if (mm == null || mm.State != MatchState.Ended)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private static void Show(CanvasGroup g, bool show)
        {
            if (g == null) return;
            g.alpha = show ? 1f : 0f;
            g.interactable = show;
            g.blocksRaycasts = show;
        }

        internal void FillEnd(MatchManager mm)
        {
            if (mm == null) return;
            _nextActionTriggered = false;
            if (endTitle != null)
            {
                if (mm.LocalPlayer != null)
                {
                    endTitle.text = mm.IsDraw ? "DRAW" : mm.LocalPlayerWon ? "VICTORY" : "DEFEAT";
                    endTitle.color = mm.IsDraw ? Color.white : mm.LocalPlayerWon ? new Color(1f, 0.75f, 0.3f) : new Color(1f, 0.32f, 0.28f);
                }
                else
                {
                    if (mm.IsDraw)
                    {
                        endTitle.text = "DRAW";
                        endTitle.color = Color.white;
                    }
                    else if (mm.IsTeamMode)
                    {
                        string winTeam = TeamUtil.DisplayName(mm.WinnerTeam).ToUpperInvariant();
                        endTitle.text = $"{winTeam} VICTORY";
                        endTitle.color = TeamUtil.TeamColor(mm.WinnerTeam);
                    }
                    else if (mm.WinnerCombatant != null)
                    {
                        endTitle.text = $"{mm.WinnerCombatant.DisplayName} WINS";
                        endTitle.color = new Color(1f, 0.75f, 0.3f);
                    }
                    else
                    {
                        endTitle.text = "MATCH COMPLETE";
                        endTitle.color = Color.white;
                    }
                }
            }
            if (endSubtitle != null)
            {
                if (mm.IsAimLabMode)
                {
                    endSubtitle.fontSize = 22f;
                    if (mm.LocalPlayer != null)
                    {
                        var st = mm.LocalPlayer.stats;
                        float accPct = st.Accuracy * 100f;
                        float dpm = mm.GetAimLabDronesPerMinute(mm.LocalPlayer);
                        string pbTag = mm.AimLabNewPersonalBest
                            ? $"NEW BEST ({mm.AimLabPersonalBestDrones} DRONES)"
                            : $"BEST {mm.AimLabPersonalBestDrones} DRONES ({mm.AimLabPersonalBestDpm:0.0}/MIN)";
                        endSubtitle.text = $"{st.kills} DRONES  ·  ACC {accPct:0.0}% ({st.shotsHit}/{st.shotsFired})  ·  STREAK {st.bestStreak}  ·  {dpm:0.0} DRONES/MIN  ·  {pbTag}";
                    }
                    else
                    {
                        Combatant best = null;
                        foreach (var p in mm.Participants)
                            if (p != null && (best == null || p.stats.kills > best.stats.kills || (p.stats.kills == best.stats.kills && p.stats.score > best.stats.score)))
                                best = p;
                        endSubtitle.text = best != null
                            ? $"TOP SCORE  {best.DisplayName}  -  {best.stats.kills} DRONES  ·  ACC {best.stats.Accuracy * 100f:0.0}% ({best.stats.shotsHit}/{best.stats.shotsFired})  ·  STREAK {best.stats.bestStreak}  ·  {mm.GetAimLabDronesPerMinute(best):0.0} DRONES/MIN"
                            : "";
                    }
                }
                else
                {
                    if (_baseSubtitleFontSize > 1f) endSubtitle.fontSize = _baseSubtitleFontSize;
                    string mvp = "";
                    Combatant best = null;
                    foreach (var p in mm.Participants)
                        if (p != null && (best == null || p.stats.score > best.stats.score)) best = p;
                    if (best != null) mvp = $"TOP SCORE  {best.DisplayName}  -  {best.stats.kills} KILLS  /  {best.stats.score} POINTS";
                    endSubtitle.text = mvp;
                }
            }
            if (ExperimentSessionRunner.IsSessionActive) BuildOrUpdateExperimentEndBar();
            else
            {
                RestoreStandardEndLayout();
                if (mm.IsAimLabMode)
                {
                    if (endScoreboard != null) endScoreboard.fontSize = 25f;
                    if (endRestartButton != null)
                    {
                        var lbl = endRestartButton.GetComponentInChildren<TMP_Text>(true);
                        if (lbl != null) lbl.text = "RETRY";
                        endRestartButton.transform.SetAsLastSibling();
                        var es = UnityEngine.EventSystems.EventSystem.current;
                        if (es != null) es.SetSelectedGameObject(endRestartButton.gameObject);
                    }
                }
            }
            FillScoreboard(endScoreboard); // last: the table takes the size the lines above gave its box
            string note = LR2.AI.LLM.LLMCommander.EndLine();
            if (LR2ExecutionGate.Enabled && !mm.IsAimLabMode)
            {
                int totalExec = 0;
                int localExec = mm.LocalPlayer != null ? mm.LocalPlayer.stats.executions : -1;
                foreach (var p in mm.Participants)
                    if (p != null) totalExec += p.stats.executions;
                string execLine = localExec >= 0
                    ? $"EXECUTIONS  {localExec}  ({totalExec} MATCH)"
                    : $"EXECUTIONS  {totalExec}";
                note = string.IsNullOrEmpty(note) ? execLine : execLine + "   ·   " + note;
            }
            _endTable?.Note(note);
        }

        private void RestoreStandardEndLayout()
        {
            if (_expBarGo != null) _expBarGo.SetActive(false);
            if (endSubtitle != null && _baseSubtitleFontSize > 1f) endSubtitle.fontSize = _baseSubtitleFontSize;
            if (endScoreboard != null)
            {
                endScoreboard.rectTransform.anchoredPosition = _baseScoreboardPos;
                endScoreboard.rectTransform.sizeDelta = _baseScoreboardSize;
                if (_baseScoreboardFontSize > 1f) endScoreboard.fontSize = _baseScoreboardFontSize;
            }
            if (endRestartButton != null)
            {
                var rt = (RectTransform)endRestartButton.transform;
                rt.anchoredPosition = _baseRestartPos;
                rt.sizeDelta = _baseRestartSize;
                endRestartButton.interactable = true;
                var lbl = endRestartButton.GetComponentInChildren<TMP_Text>(true);
                if (lbl != null && !string.IsNullOrEmpty(_baseRestartLabel)) lbl.text = _baseRestartLabel;
                var bg = endRestartButton.GetComponent<Image>();
                if (bg != null && _hasBaseRestartBgColor) bg.color = _baseRestartBgColor;
            }
            if (endMenuButton != null)
            {
                var rt = (RectTransform)endMenuButton.transform;
                rt.anchoredPosition = _baseMenuPos;
                rt.sizeDelta = _baseMenuSize;
                endMenuButton.interactable = true;
                var lbl = endMenuButton.GetComponentInChildren<TMP_Text>(true);
                if (lbl != null && !string.IsNullOrEmpty(_baseMenuLabel)) lbl.text = _baseMenuLabel;
            }
            if (endRestartButton != null && endMenuButton != null
                && _baseRestartSiblingIndex >= 0 && _baseMenuSiblingIndex >= 0
                && _baseRestartSiblingIndex > _baseMenuSiblingIndex)
            {
                endMenuButton.transform.SetSiblingIndex(_baseMenuSiblingIndex);
                endRestartButton.transform.SetSiblingIndex(_baseRestartSiblingIndex);
            }
            else
            {
                if (endRestartButton != null && _baseRestartSiblingIndex >= 0)
                    endRestartButton.transform.SetSiblingIndex(_baseRestartSiblingIndex);
                if (endMenuButton != null && _baseMenuSiblingIndex >= 0)
                    endMenuButton.transform.SetSiblingIndex(_baseMenuSiblingIndex);
            }
        }

        private static string DescribeHumanRating(int pct)
        {
            if (pct <= 15) return "ROBOTIC";
            if (pct <= 38) return "STIFF";
            if (pct <= 62) return "UNSURE";
            if (pct <= 84) return "NATURAL";
            return "HUMAN";
        }

        private void BuildOrUpdateExperimentEndBar()
        {
            int cur = ExperimentSessionRunner.CurrentQueueIndex + 1;
            int tot = Mathf.Max(1, ExperimentSessionRunner.TotalMatches);
            var spec = ExperimentSessionRunner.CurrentMatchSpec;
            bool aiBatch = spec != null && spec.aiVsAi;
            bool showRating = (ExperimentSessionRunner.ActiveConfig == null || ExperimentSessionRunner.ActiveConfig.promptHumanRating) && !aiBatch;
            _showRateSlider = showRating;
            _ratingTouched = false;

            if (endScoreboard != null)
            {
                endScoreboard.rectTransform.anchoredPosition = new Vector2(0f, 70f);
                endScoreboard.rectTransform.sizeDelta = new Vector2(960f, 372f);
                endScoreboard.fontSize = 26f;
                endScoreboard.overflowMode = TextOverflowModes.Truncate;
            }

            if (endRestartButton != null)
            {
                var rt = (RectTransform)endRestartButton.transform;
                rt.anchoredPosition = new Vector2(-210f, -425f);
                rt.sizeDelta = new Vector2(380f, 64f);
                endRestartButton.interactable = true;
                var lbl = endRestartButton.GetComponentInChildren<TMP_Text>(true);
                if (lbl != null) lbl.text = cur < tot ? $"NEXT MATCH ({cur + 1}/{tot})" : "FINISH EXPERIMENT";
            }
            if (endMenuButton != null)
            {
                var rt = (RectTransform)endMenuButton.transform;
                rt.anchoredPosition = new Vector2(210f, -425f);
                rt.sizeDelta = new Vector2(380f, 64f);
                endMenuButton.interactable = true;
                var lbl = endMenuButton.GetComponentInChildren<TMP_Text>(true);
                if (lbl != null) lbl.text = "END SESSION";
            }

            var theme = Resources.Load<UITheme>("LR2/UITheme");
            Color accent = theme != null ? theme.accent : new Color(1f, 0.71f, 0.28f);

            if (_expBarGo == null && endPanel != null)
            {
                _expBarGo = new GameObject("ExperimentEndBar", typeof(RectTransform), typeof(Image));
                _expBarGo.transform.SetParent(endPanel.transform, false);
                var bgImg = _expBarGo.GetComponent<Image>();
                bgImg.color = new Color(0.028f, 0.034f, 0.042f, 0.95f);
                bgImg.raycastTarget = false; // never block clicks on action buttons below or sibling controls

                var stGo = new GameObject("Status", typeof(RectTransform));
                stGo.transform.SetParent(_expBarGo.transform, false);
                _expStatusText = stGo.AddComponent<TextMeshProUGUI>();
                if (theme != null && theme.headingFont != null) _expStatusText.font = theme.headingFont;
                _expStatusText.fontSize = 20f;
                _expStatusText.color = accent;
                _expStatusText.alignment = TextAlignmentOptions.MidlineLeft;
                _expStatusText.raycastTarget = false;

                var hGo = new GameObject("HoldBtn", typeof(RectTransform), typeof(Image), typeof(Button));
                hGo.transform.SetParent(_expBarGo.transform, false);
                hGo.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.14f);
                var htGo = new GameObject("Text", typeof(RectTransform)); htGo.transform.SetParent(hGo.transform, false);
                var ht = htGo.AddComponent<TextMeshProUGUI>(); if (theme != null && theme.headingFont != null) ht.font = theme.headingFont;
                ht.text = "PAUSE AUTO"; ht.fontSize = 18f; ht.color = Color.white; ht.alignment = TextAlignmentOptions.Center;
                ht.raycastTarget = false;
                ht.rectTransform.anchorMin = Vector2.zero; ht.rectTransform.anchorMax = Vector2.one; ht.rectTransform.offsetMin = ht.rectTransform.offsetMax = Vector2.zero;
                _holdAutoBtn = hGo.GetComponent<Button>();
                _holdAutoBtn.onClick.AddListener(() =>
                {
                    _aiAutoAdvanceCancelled = true;
                    _aiAutoAdvanceAt = -1f;
                    if (_holdAutoBtn != null) _holdAutoBtn.gameObject.SetActive(false);
                    if (_expStatusText != null) _expStatusText.text = "AUTO-ADVANCE PAUSED  ·  PRESS NEXT MATCH OR [ENTER]";
                });

                // Continuous 0-100% Human-Likeness Turing Rating Slider
                _ratePromptGo = new GameObject("RatePrompt", typeof(RectTransform));
                _ratePromptGo.transform.SetParent(_expBarGo.transform, false);
                var rl = _ratePromptGo.AddComponent<TextMeshProUGUI>();
                if (theme != null && theme.bodyFont != null) rl.font = theme.bodyFont;
                rl.text = "DID BOTS FEEL HUMAN?";
                rl.fontSize = 20f;
                rl.color = new Color(1f, 1f, 1f, 0.95f);
                rl.alignment = TextAlignmentOptions.MidlineLeft;
                rl.raycastTarget = false;
                rl.rectTransform.anchorMin = new Vector2(0.025f, 0.08f);
                rl.rectTransform.anchorMax = new Vector2(0.20f, 0.48f);
                rl.rectTransform.offsetMin = rl.rectTransform.offsetMax = Vector2.zero;

                _rateMinLabelGo = new GameObject("RateMin", typeof(RectTransform));
                _rateMinLabelGo.transform.SetParent(_expBarGo.transform, false);
                var minT = _rateMinLabelGo.AddComponent<TextMeshProUGUI>();
                if (theme != null && theme.bodyFont != null) minT.font = theme.bodyFont;
                minT.text = "0% ROBOT"; minT.fontSize = 19f; minT.color = new Color(0.96f, 0.45f, 0.38f);
                minT.alignment = TextAlignmentOptions.MidlineRight; minT.raycastTarget = false;
                minT.rectTransform.anchorMin = new Vector2(0.205f, 0.08f); minT.rectTransform.anchorMax = new Vector2(0.295f, 0.48f);
                minT.rectTransform.offsetMin = minT.rectTransform.offsetMax = Vector2.zero;

                var sliderGo = new GameObject("RateSlider", typeof(RectTransform), typeof(Slider));
                sliderGo.transform.SetParent(_expBarGo.transform, false);
                var slRt = (RectTransform)sliderGo.transform;
                slRt.anchorMin = new Vector2(0.305f, 0.11f);
                slRt.anchorMax = new Vector2(0.67f, 0.45f);
                slRt.offsetMin = slRt.offsetMax = Vector2.zero;

                var bgGo = new GameObject("Background", typeof(RectTransform), typeof(Image));
                bgGo.transform.SetParent(sliderGo.transform, false);
                var bgImg2 = bgGo.GetComponent<Image>();
                bgImg2.color = new Color(1f, 1f, 1f, 0.16f);
                var bgRt = (RectTransform)bgGo.transform;
                bgRt.anchorMin = new Vector2(0f, 0.28f); bgRt.anchorMax = new Vector2(1f, 0.72f);
                bgRt.offsetMin = bgRt.offsetMax = Vector2.zero;

                var fillArea = new GameObject("Fill Area", typeof(RectTransform));
                fillArea.transform.SetParent(sliderGo.transform, false);
                var faRt = (RectTransform)fillArea.transform;
                faRt.anchorMin = new Vector2(0f, 0.28f); faRt.anchorMax = new Vector2(1f, 0.72f);
                faRt.offsetMin = new Vector2(6f, 0f); faRt.offsetMax = new Vector2(-6f, 0f);

                var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(Image));
                fillGo.transform.SetParent(fillArea.transform, false);
                var fillImg = fillGo.GetComponent<Image>();
                fillImg.color = new Color(accent.r, accent.g, accent.b, 0.88f);
                fillImg.raycastTarget = false;
                var fillRt = (RectTransform)fillGo.transform;
                fillRt.anchorMin = Vector2.zero; fillRt.anchorMax = Vector2.one;
                fillRt.offsetMin = fillRt.offsetMax = Vector2.zero;

                var handleArea = new GameObject("Handle Slide Area", typeof(RectTransform));
                handleArea.transform.SetParent(sliderGo.transform, false);
                var haRt = (RectTransform)handleArea.transform;
                haRt.anchorMin = Vector2.zero; haRt.anchorMax = Vector2.one;
                haRt.offsetMin = new Vector2(10f, 0f); haRt.offsetMax = new Vector2(-10f, 0f);

                var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
                handleGo.transform.SetParent(handleArea.transform, false);
                var handleImg = handleGo.GetComponent<Image>();
                handleImg.color = new Color(1f, 0.94f, 0.80f, 1f);
                var handleRt = (RectTransform)handleGo.transform;
                handleRt.anchorMin = new Vector2(0f, 0.08f); handleRt.anchorMax = new Vector2(0f, 0.92f);
                handleRt.sizeDelta = new Vector2(22f, 0f);

                _rateSlider = sliderGo.GetComponent<Slider>();
                _rateSlider.fillRect = fillRt;
                _rateSlider.handleRect = handleRt;
                _rateSlider.targetGraphic = handleImg;
                _rateSlider.direction = Slider.Direction.LeftToRight;
                _rateSlider.minValue = 0f;
                _rateSlider.maxValue = 100f;
                _rateSlider.wholeNumbers = true;
                _rateSlider.SetValueWithoutNotify(50f);

                _rateMaxLabelGo = new GameObject("RateMax", typeof(RectTransform));
                _rateMaxLabelGo.transform.SetParent(_expBarGo.transform, false);
                var maxT = _rateMaxLabelGo.AddComponent<TextMeshProUGUI>();
                if (theme != null && theme.bodyFont != null) maxT.font = theme.bodyFont;
                maxT.text = "100% HUMAN"; maxT.fontSize = 19f; maxT.color = new Color(0.42f, 0.82f, 1f);
                maxT.alignment = TextAlignmentOptions.MidlineLeft; maxT.raycastTarget = false;
                maxT.rectTransform.anchorMin = new Vector2(0.68f, 0.08f); maxT.rectTransform.anchorMax = new Vector2(0.785f, 0.48f);
                maxT.rectTransform.offsetMin = maxT.rectTransform.offsetMax = Vector2.zero;

                var valGo = new GameObject("RateValue", typeof(RectTransform));
                valGo.transform.SetParent(_expBarGo.transform, false);
                _rateValueText = valGo.AddComponent<TextMeshProUGUI>();
                if (theme != null && theme.headingFont != null) _rateValueText.font = theme.headingFont;
                _rateValueText.text = "50% · DRAG";
                _rateValueText.fontSize = 19f;
                _rateValueText.color = accent;
                _rateValueText.alignment = TextAlignmentOptions.MidlineRight;
                _rateValueText.raycastTarget = false;
                _rateValueText.rectTransform.anchorMin = new Vector2(0.785f, 0.08f);
                _rateValueText.rectTransform.anchorMax = new Vector2(0.98f, 0.48f);
                _rateValueText.rectTransform.offsetMin = _rateValueText.rectTransform.offsetMax = Vector2.zero;

                _rateSlider.onValueChanged.AddListener(v =>
                {
                    _ratingTouched = true;
                    int pct = Mathf.RoundToInt(v);
                    string desc = DescribeHumanRating(pct);
                    ExperimentSessionRunner.RecordBlindRating(pct / 100f);
                    if (_rateValueText != null) _rateValueText.text = $"{pct}% · {desc}";
                    if (_expStatusText != null) _expStatusText.text = $"RATED {pct}% ({desc})  ·  READY FOR NEXT MATCH [ENTER]";
                });
            }

            if (_expBarGo != null)
            {
                _expBarGo.SetActive(true);
                var rt = (RectTransform)_expBarGo.transform;
                if (showRating)
                {
                    rt.anchorMin = new Vector2(0.14f, 0.175f);
                    rt.anchorMax = new Vector2(0.86f, 0.320f);
                }
                else
                {
                    rt.anchorMin = new Vector2(0.14f, 0.195f);
                    rt.anchorMax = new Vector2(0.86f, 0.285f);
                }
                rt.offsetMin = rt.offsetMax = Vector2.zero;

                if (_expStatusText != null)
                {
                    var srt = _expStatusText.rectTransform;
                    srt.anchorMin = showRating ? new Vector2(0.025f, 0.54f) : new Vector2(0.025f, 0.12f);
                    srt.anchorMax = showRating ? new Vector2(0.76f, 0.95f) : new Vector2(0.76f, 0.88f);
                    srt.offsetMin = srt.offsetMax = Vector2.zero;
                }
                if (_holdAutoBtn != null)
                {
                    var hrt = (RectTransform)_holdAutoBtn.transform;
                    hrt.anchorMin = showRating ? new Vector2(0.78f, 0.56f) : new Vector2(0.78f, 0.16f);
                    hrt.anchorMax = showRating ? new Vector2(0.98f, 0.93f) : new Vector2(0.98f, 0.84f);
                    hrt.offsetMin = hrt.offsetMax = Vector2.zero;
                    _holdAutoBtn.gameObject.SetActive(aiBatch);
                }
                if (_ratePromptGo != null) _ratePromptGo.SetActive(showRating);
                if (_rateMinLabelGo != null) _rateMinLabelGo.SetActive(showRating);
                if (_rateMaxLabelGo != null) _rateMaxLabelGo.SetActive(showRating);
                if (_rateSlider != null)
                {
                    _rateSlider.gameObject.SetActive(showRating);
                    _rateSlider.SetValueWithoutNotify(50f);
                }
                if (_rateValueText != null)
                {
                    _rateValueText.gameObject.SetActive(showRating);
                    _rateValueText.text = "50% · DRAG";
                }
            }

            if (endRestartButton != null) endRestartButton.transform.SetAsLastSibling();
            if (endMenuButton != null) endMenuButton.transform.SetAsLastSibling();

            _aiAutoAdvanceCancelled = false;
            _aiAutoAdvanceAt = aiBatch ? Time.unscaledTime + 3.0f : -1f;
            // blind hides the name of a match, which may tell its condition; that of a warm-up tells nothing and says it is not counted
            bool hideName = ExperimentSessionRunner.ActiveConfig != null && ExperimentSessionRunner.ActiveConfig.blindCondition
                && !(spec?.label != null && spec.label.StartsWith("WARM-UP", System.StringComparison.Ordinal));
            if (_expStatusText != null)
                _expStatusText.text = $"EXPERIMENT MATCH {cur} / {tot}  ·  {(hideName ? "BLIND CONDITION" : spec?.label)}  ·  CSV SAVED  ·  [ENTER] NEXT";
        }

        private string _titleOf;

        private void FillScoreboard(TMP_Text target, bool forceNow = false)
        {
            if (target == null) return;
            var mm = MatchManager.Instance;
            bool end = target == endScoreboard;
            var table = end ? _endTable : _tabTable;
            if (table == null)
            {
                table = LR2ScoreTable.In(target);
                if (end) _endTable = table; else _tabTable = table;
            }
            table.Refresh(mm, end || forceNow);
            if (end) return;
            if (scoreboardTitle != null && mm != null && mm.Settings != null)
            {
                if (!ReferenceEquals(_titleOf, mm.Settings.displayName))
                {
                    _titleOf = mm.Settings.displayName;
                    scoreboardTitle.text = _titleOf.ToUpperInvariant();
                    if (LR2.Core.LR2Tweaks.On("ScoreHeader"))
                    {
                        // 30: the mode alone said neither where nor to how many
                        int map = System.Array.IndexOf(LR2.Game.LR2Session.MapScenes, UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
                        if (map >= 0)
                        {
                            string name = LR2.Game.LR2Session.MapDisplayNames[map];
                            int cut = name.IndexOf("  -  ", System.StringComparison.Ordinal);
                            scoreboardTitle.text += "   \u00b7   " + (cut > 0 ? name.Substring(0, cut) : name);
                        }
                        if (mm.ScoreLimit > 0 && mm.ScoreLimit < 500) scoreboardTitle.text += "   \u00b7   FIRST TO " + mm.ScoreLimit;
                        LR2.Core.LR2Tweaks.Log("ScoreHeader", scoreboardTitle.text);
                    }
                }
            }
        }
    }
}
