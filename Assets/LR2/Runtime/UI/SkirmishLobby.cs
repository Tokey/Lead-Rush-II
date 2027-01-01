using System;
using System.Collections;
using System.Collections.Generic;
using LR2.AI;
using LR2.AI.LLM;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LR2.UI
{
    /// <summary>
    /// Command &amp; Conquer style skirmish lobby behind the main menu's PLAY (user 11-19: "just have play, then in that have all
    /// the settings ... 3 way, 4 way, so i can select how many bots and which team they can be in ... a AI vs AI mode ...
    /// make it scrllable ... maybe max 20"; later: "should be larger with more icon"). Left: the roster (you or a spectator
    /// seat, then up to 20 bots, each with its own difficulty and team). Right: mode, map, limits, weapon, OPTIONS and ALL
    /// RULES (the full per-mode rules sub-menu). Built in code with procedural icons (<see cref="LR2Icons"/>).
    /// </summary>
    public class SkirmishLobby : MonoBehaviour
    {
        public CanvasGroup Group { get; private set; }
        /// <summary>B224: what the menu focuses, and a number that changes when the tabs swap the view.</summary>
        internal Selectable FocusDefault => _startButton;
        internal int FocusPart => _activeSection * 2 + (_spectateTuringMode ? 1 : 0);
        public bool IsSpectating => _activeSection == 1;
        public Action OnBack, OnOptions, OnRules;
        public Action<GameModeType> OnStart;
        public Action<ExperimentSessionConfig> OnStartExperiment;
        /// <summary>Mode changed: the menu background cuts to a matching shot.</summary>
        public Action<GameModeType> OnModeChanged;

        public Action<TuringTestConfig> OnStartTuringTest;
        public Action<TuringLogMatchInfo> OnStartReplayViewer;
        public Action<SideBySideConfig> OnStartSideBySide;
        public bool IsTuringMode => _activeSection == 1 && _spectateTuringMode;
        public TuringTestTabView TuringView => _turingView;

        private UITheme _theme;
        private GameObject _skirmishRoot;
        private ExperimentsTabView _experimentsView;
        private TuringTestTabView _turingView;
        private GameObject _spectateSubBar;
        private Button _skirmishTabBtn, _spectateTabBtn, _experimentsTabBtn;
        private Button _liveSpectateSubBtn, _turingSubBtn;
        private Button _spectatorPresetButton;
        private TMP_Text _lobbyTitle, _lobbySubtitle, _matchHeader, _startLabel;
        private int _activeSection;
        private bool _spectateTuringMode;
        private RectTransform _content;
        private ScrollRect _scroll;
        private TMP_Text _countLabel, _summary;
        private Image _preview, _modeIcon;
        private Button _startButton;
        private readonly List<Action> _refresh = new List<Action>();
        private ModeRuleConfig _rules;
        private Func<GameModeType, MatchSettings> _templateFor;
        private Coroutine _intro;
        private bool _buildingRows; // row widgets are rebuilt, so they register no refresher
        private int _textCanvasWidth, _textCanvasHeight;
        private Vector2 _textCanvasRectSize;
        private float _textCanvasScale = -1f;

        private Color Accent => _theme != null ? _theme.accent : new Color(1f, 0.71f, 0.28f);
        private Color Text => _theme != null ? _theme.text : new Color(1f, 1f, 1f, 0.92f);
        private Color Dim => _theme != null ? _theme.textDim : new Color(1f, 1f, 1f, 0.55f);
        // user 11-19: "make the buttons lil seethrough but still perfectly visible, and let the slomo stuff play on bg"
        private static readonly Color Panel = new Color(0.028f, 0.034f, 0.042f, 0.94f);
        private static readonly Color ButtonBg = LR2UIPolish.ButtonFace;
        private static readonly Color RowColor = new Color(0.062f, 0.070f, 0.082f, 0.72f);
        private static readonly Color Chip = new Color(0.008f, 0.01f, 0.013f, 0.72f);
        private static readonly Color[] DiffColors =
        {
            new Color(0.56f, 0.86f, 0.52f), new Color(0.76f, 0.84f, 0.92f), new Color(1f, 0.68f, 0.30f),
            new Color(0.98f, 0.36f, 0.30f), new Color(1f, 0.84f, 0.22f), new Color(0.68f, 0.56f, 1f)
        };
        private static readonly Color[] ArchColors =
        {
            new Color(0.45f, 0.76f, 1.0f), new Color(0.96f, 0.42f, 0.36f),
            new Color(0.75f, 0.56f, 1.0f)
        };
        private static readonly Color[] SubtypeColors =
        {
            new Color(0.55f, 0.78f, 0.98f), // Research
            new Color(0.28f, 0.92f, 0.68f), // Tokey Fit
            new Color(1.00f, 0.76f, 0.28f)  // Pro Style
        };
        private static readonly string[] DiffIcons = { "rank1", "rank2", "rank3", "rank4", "rank5", "adaptive" };
        private static readonly string[] ArchIcons = { "player", "robot", "brain" };
        // public build (LR2Edition): no research text, tabs or LLM rows
        private const string LobbySubtitle = LR2Edition.Research
            ? "SKIRMISH CUSTOM MATCHES  ·  CONTROLLED EXPERIMENTS, AI VS AI BENCH & TURING TELEMETRY"
            : "SKIRMISH CUSTOM MATCHES  ·  BOTS, TEAMS, MAPS & AI VS AI SPECTATING";
        private static readonly string[] LlmShortNames = { "OFF", "COMMANDER", "MICRO", "PILOT", "PERSON" };
        private static readonly string[] ModeIcons = { "tdm", "ffa", "ctf", "duel", "drone" };
        private static readonly string[] PresetIcons = { "duel", "teams2", "teams3", "teams4", "ffa", "drone" };

        public static SkirmishLobby Create(Transform parent, Func<GameModeType, MatchSettings> templateFor)
        {
            var go = new GameObject("SkirmishLobby", typeof(RectTransform), typeof(CanvasGroup));
            go.transform.SetParent(parent, false);
            var lobby = go.AddComponent<SkirmishLobby>();
            lobby._templateFor = templateFor;
            lobby.Build();
            return lobby;
        }

        // ------------------------------------------------------------------ build
        private void Build()
        {
            _theme = Resources.Load<UITheme>("LR2/UITheme");
            SkirmishSetup.Load();
            SkirmishSetup.PlayerSpectates = false;
            LoadRules();
            var root = (RectTransform)transform;
            Stretch(root);
            Group = GetComponent<CanvasGroup>();

            // centred (user 11-19 "why is the skirmish menu on the side?"); a lighter full-screen shade keeps the
            // slow-motion background readable around the panels
            var shade = Img(root, "Shade", new Color(0.015f, 0.02f, 0.025f, 0.62f));
            Anchor(shade.rectTransform, 0f, 0f, 1f, 1f);
            var band = Img(root, "ShadeBand", new Color(0.015f, 0.02f, 0.025f, 0.16f));
            Anchor(band.rectTransform, 0.12f, 0f, 0.88f, 1f);

            _lobbyTitle = Label(root, "COMBAT LOBBY", 48, Text, true);
            _lobbyTitle.overflowMode = TextOverflowModes.Overflow;
            Anchor(_lobbyTitle.rectTransform, 0.135f, 0.89f, 0.38f, 0.965f);
            LR2UIPolish.OnScene(_lobbyTitle);
            _lobbySubtitle = Label(root, LobbySubtitle, 18, new Color(1f, 1f, 1f, 0.9f));
            LR2UIPolish.OnScene(_lobbySubtitle);
            Anchor(_lobbySubtitle.rectTransform, 0.136f, 0.854f, 0.865f, 0.888f);

            _skirmishTabBtn = IconBtn(root, "tdm", "SKIRMISH", 18, () => SwitchSection(0), ButtonBg, Accent);
            Anchor((RectTransform)_skirmishTabBtn.transform, 0.39f, 0.892f, LR2Edition.Research ? 0.545f : 0.625f, 0.962f);
            _spectateTabBtn = IconBtn(root, "spectate", "SPECTATE", 18, () => SwitchSection(1), ButtonBg, Accent);
            Anchor((RectTransform)_spectateTabBtn.transform, LR2Edition.Research ? 0.55f : 0.63f, 0.892f, LR2Edition.Research ? 0.705f : 0.865f, 0.962f); // public: two tabs fill the bar
            _experimentsTabBtn = IconBtn(root, "flask", "EXPERIMENTS", 18, () => SwitchSection(2), ButtonBg, Accent);
            Anchor((RectTransform)_experimentsTabBtn.transform, 0.71f, 0.892f, 0.865f, 0.962f);
            _experimentsTabBtn.gameObject.SetActive(LR2Edition.Research);

            _skirmishRoot = Rect(root, "SkirmishTab");
            var sr = _skirmishRoot.rectTransform();
            Stretch(sr);

            // presets: icon tiles
            var presets = Rect(sr, "Presets");
            Anchor(presets.rectTransform(), 0.135f, 0.762f, 0.865f, 0.850f);
            var ph = presets.AddComponent<HorizontalLayoutGroup>();
            ph.spacing = 10f; ph.childForceExpandWidth = true; ph.childControlWidth = true; ph.childControlHeight = true;
            for (int i = 0; i < SkirmishSetup.Presets.Length; i++)
            {
                string preset = SkirmishSetup.Presets[i];
                IconBtn(presets.transform, PresetIcons[i], preset, 22, () =>
                {
                    SkirmishSetup.ApplyPreset(preset);
                    SkirmishSetup.PlayerSpectates = _activeSection == 1;
                    if (SkirmishSetup.PlayerSpectates) SkirmishSetup.PlayerTeam = TeamId.None;
                    SyncMapForMode(SkirmishSetup.Mode);
                    LoadRules();
                    Rebuild();
                    OnModeChanged?.Invoke(SkirmishSetup.Mode);
                },
                        ButtonBg, Accent);
            }
            _spectatorPresetButton = IconBtn(presets.transform, "spectate", "AI VS AI", 22, () =>
            {
                SkirmishSetup.ApplyPreset("AI VS AI");
                SkirmishSetup.PlayerSpectates = true;
                SkirmishSetup.PlayerTeam = TeamId.None;
                LoadRules();
                Rebuild();
                OnModeChanged?.Invoke(SkirmishSetup.Mode);
            }, ButtonBg, Accent);
            _spectatorPresetButton.gameObject.SetActive(false);

            BuildRoster(sr);
            BuildMatchColumn(sr);

            var back = IconBtn(sr, "back", "BACK", 26, () => OnBack?.Invoke(), ButtonBg, Text);
            Anchor((RectTransform)back.transform, 0.135f, 0.035f, 0.245f, 0.1f);
            _startButton = IconBtn(sr, "play", "START", 36, Start_, new Color(Accent.r, Accent.g, Accent.b, 0.9f), new Color(0.05f, 0.05f, 0.05f));
            Anchor((RectTransform)_startButton.transform, 0.665f, 0.03f, 0.865f, 0.11f);
            _startLabel = _startButton.GetComponentInChildren<TMP_Text>();
            _startLabel.color = new Color(0.05f, 0.05f, 0.05f);
            _summary = Label(sr, "", 19, new Color(1f, 1f, 1f, 0.9f));
            LR2UIPolish.OnScene(_summary);
            _summary.alignment = TextAlignmentOptions.MidlineRight;
            Anchor(_summary.rectTransform, 0.255f, 0.035f, 0.655f, 0.1f);

            if (LR2Edition.Research)
            {
                _experimentsView = ExperimentsTabView.Create(root);
                _experimentsView.OnBack = () => OnBack?.Invoke();
                _experimentsView.OnStartExperiment = cfg => OnStartExperiment?.Invoke(cfg);
                _experimentsView.OnModeChanged = m => OnModeChanged?.Invoke(m);
            }

            _spectateSubBar = Rect(root, "SpectateSubBar");
            Anchor(_spectateSubBar.rectTransform(), LR2Edition.Research ? 0.555f : 0.63f, 0.857f, 0.865f, 0.888f);
            _liveSpectateSubBtn = IconBtn(_spectateSubBar.transform, "spectate", "LIVE SPECTATE", 18, () => SwitchSpectateSubMode(false), ButtonBg, Accent);
            Anchor((RectTransform)_liveSpectateSubBtn.transform, 0f, 0f, 0.488f, 1f);
            _turingSubBtn = IconBtn(_spectateSubBar.transform, "brain", "TURING TEST", 18, () => SwitchSpectateSubMode(true), ButtonBg, Accent);
            Anchor((RectTransform)_turingSubBtn.transform, 0.512f, 0f, 1f, 1f);

            if (LR2Edition.Research)
            {
                _turingView = TuringTestTabView.Create(root);
                _turingView.OnBack = () => OnBack?.Invoke();
                _turingView.OnStartTuringTest = cfg => OnStartTuringTest?.Invoke(cfg);
                _turingView.OnStartReplayViewer = info => OnStartReplayViewer?.Invoke(info);
                _turingView.OnStartSideBySide = cfg => OnStartSideBySide?.Invoke(cfg);
                _turingView.gameObject.SetActive(false);
            }
            else
            {
                _turingSubBtn.gameObject.SetActive(false);
                Anchor((RectTransform)_liveSpectateSubBtn.transform, 0f, 0f, 1f, 1f);
            }
            _spectateSubBar.SetActive(false);

            SwitchSection(0);

            Rebuild();
            RefreshCanvasText();
            StartCoroutine(RefreshTextAfterInitialCanvasPass());
        }

        public void SwitchTab(bool experiments)
        {
            SwitchSection(experiments ? 2 : 0);
        }

        public void SwitchSpectateSubMode(bool turingTest)
        {
            _spectateTuringMode = turingTest && LR2Edition.Research;
            SwitchSection(1);
        }

        internal void SwitchSection(int section)
        {
            bool wasSpectating = _activeSection == 1 && !_spectateTuringMode;
            _activeSection = Mathf.Clamp(section, 0, LR2Edition.Research ? 2 : 1);
            bool spectatingSection = _activeSection == 1;
            bool liveSpectating = spectatingSection && !_spectateTuringMode;
            bool turingMode = spectatingSection && _spectateTuringMode;

            if (_skirmishRoot != null) _skirmishRoot.SetActive(_activeSection == 0 || liveSpectating);
            if (_experimentsView != null) _experimentsView.gameObject.SetActive(_activeSection == 2);
            if (_turingView != null) _turingView.gameObject.SetActive(turingMode);
            if (_spectateSubBar != null) _spectateSubBar.SetActive(spectatingSection);
            if (_spectatorPresetButton != null) _spectatorPresetButton.gameObject.SetActive(liveSpectating);

            SkirmishSetup.PlayerSpectates = liveSpectating;
            if (liveSpectating) SkirmishSetup.PlayerTeam = TeamId.None;
            else if (_activeSection == 0 && TeamsMatter) SkirmishSetup.PlayerTeam = TeamId.Alpha;

            if (_lobbySubtitle != null)
                Anchor(_lobbySubtitle.rectTransform, 0.136f, 0.854f, spectatingSection ? 0.545f : 0.865f, 0.888f);

            if (turingMode)
            {
                _lobbyTitle.text = "TURING TEST";
                _lobbySubtitle.text = "BLIND PLAYBACK VS AI EVALUATION  ·  PRACTICE + SCORECARD";
                _turingView?.RefreshView();
            }
            else if (liveSpectating)
            {
                _lobbyTitle.text = "SPECTATE MATCH";
                _lobbySubtitle.text = "LIVE AI VS AI SPECTATOR  ·  ROSTER, MAP & RULES";
                _matchHeader.text = "SPECTATE MATCH";
                _startLabel.text = "WATCH MATCH";
            }
            else
            {
                _lobbyTitle.text = "COMBAT LOBBY";
                _lobbySubtitle.text = LobbySubtitle;
                _matchHeader.text = "MATCH";
                _startLabel.text = "START";
            }
            if (wasSpectating != liveSpectating && _content != null) Rebuild();
            StyleTabBtn(_skirmishTabBtn, _activeSection == 0);
            StyleTabBtn(_spectateTabBtn, _activeSection == 1);
            StyleTabBtn(_experimentsTabBtn, _activeSection == 2);
            StyleTabBtn(_liveSpectateSubBtn, liveSpectating);
            StyleTabBtn(_turingSubBtn, turingMode);
            RefreshCanvasText();
        }

        private void StyleTabBtn(Button b, bool active)
        {
            if (b == null) return;
            var img = b.GetComponent<Image>();
            if (img != null) img.color = active ? new Color(Accent.r, Accent.g, Accent.b, 0.90f) : ButtonBg;
            var txt = b.GetComponentInChildren<TMP_Text>(true);
            if (txt != null) txt.color = active ? LR2UIPolish.OnAmber : Text;
            var icon = b.transform.childCount > 1 ? b.transform.GetChild(1).GetComponent<Image>() : null; // the amber icon was invisible on the amber tab
            if (icon != null) icon.color = active ? LR2UIPolish.OnAmber : Accent;
            LR2UIPolish.States(b, active);
        }

        private void LateUpdate()
        {
            var rectSize = ((RectTransform)transform).rect.size;
            var canvas = GetComponentInParent<Canvas>();
            float scale = canvas != null ? canvas.scaleFactor : 1f;
            if (Screen.width != _textCanvasWidth || Screen.height != _textCanvasHeight ||
                (rectSize - _textCanvasRectSize).sqrMagnitude > 1f || Mathf.Abs(scale - _textCanvasScale) > 0.001f)
                RefreshCanvasText();
        }

        private IEnumerator RefreshTextAfterInitialCanvasPass()
        {
            Vector2 lastSize = Vector2.zero;
            int stableFrames = 0;
            for (int i = 0; i < 8 && stableFrames < 2; i++)
            {
                yield return null;
                Canvas.ForceUpdateCanvases();
                Vector2 size = ((RectTransform)transform).rect.size;
                stableFrames = size.x > 0f && size.y > 0f && (size - lastSize).sqrMagnitude < 0.5f ? stableFrames + 1 : 0;
                lastSize = size;
                RefreshCanvasText();
            }
        }

        private void RefreshCanvasText()
        {
            Canvas.ForceUpdateCanvases();
            _textCanvasWidth = Screen.width;
            _textCanvasHeight = Screen.height;
            _textCanvasRectSize = ((RectTransform)transform).rect.size;
            var canvas = GetComponentInParent<Canvas>();
            _textCanvasScale = canvas != null ? canvas.scaleFactor : 1f;
            for (int i = 0; i < _refresh.Count; i++) _refresh[i]?.Invoke();
            Canvas.ForceUpdateCanvases();
            var labels = GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < labels.Length; i++)
            {
                if (labels[i] == null) continue;
                labels[i].SetAllDirty();
                labels[i].ForceMeshUpdate(true);
            }
        }

        private void BuildRoster(RectTransform root)
        {
            var panel = Img(root, "Roster", Panel);
            Anchor(panel.rectTransform, 0.135f, 0.125f, 0.567f, 0.76f);
            var pr = panel.rectTransform;
            AddAccentTopBar(pr, Accent);

            Icon(pr, "tdm", Accent, 0.025f, 0.915f, 0.07f, 0.985f);
            _countLabel = Label(pr, "", 26, Text, true);
            Anchor(_countLabel.rectTransform, 0.08f, 0.912f, 0.37f, 0.988f);
            Stepper(pr, 0.38f, 0.918f, 0.65f, 0.982f, () => AllArchetypeLabel(), d =>
            {
                int cur = SkirmishSetup.Bots.Count > 0 ? SkirmishSetup.Bots[0].TopTypeIndex : 0;
                int next = (cur + d + SkirmishSetup.ArchetypeNames.Length) % SkirmishSetup.ArchetypeNames.Length;
                foreach (var b in SkirmishSetup.Bots) b.SetTopType(next);
                if (next == 2 && LR2Settings.LlmMode == 0) LR2Settings.LlmMode = (int)LlmIntegrationMode.Person;
                Rebuild();
            }, null, () => SkirmishSetup.Bots.Count > 0 ? ArchIcons[SkirmishSetup.Bots[0].TopTypeIndex] : null);
            Stepper(pr, 0.66f, 0.918f, 0.975f, 0.982f, () => AllDifficultyLabel(), d =>
            {
                int cur = SkirmishSetup.Bots.Count > 0 ? SkirmishSetup.Bots[0].difficulty : 1;
                int next = (cur + d + SkirmishSetup.DifficultyNames.Length) % SkirmishSetup.DifficultyNames.Length;
                foreach (var b in SkirmishSetup.Bots) b.difficulty = next;
                LR2Settings.BotDifficulty = next; // B136: the lobby owns bot difficulty (the Settings panel no longer has its own copy)
                Rebuild();
            }, null, () => SkirmishSetup.Bots.Count > 0 ? DiffIcons[Mathf.Clamp(SkirmishSetup.Bots[0].difficulty, 0, DiffIcons.Length - 1)] : null);

            foreach (var (text, x) in new[] { ("SLOT", 0.04f), ("TYPE", 0.25f), ("DIFFICULTY", 0.48f), ("TEAM", 0.72f) })
            {
                var head = Label(pr, text, 18, Dim);
                Anchor(head.rectTransform, x, 0.868f, x + 0.25f, 0.908f);
            }

            var view = Rect(pr, "Viewport");
            var vr = view.rectTransform();
            Anchor(vr, 0.015f, 0.115f, 0.975f, 0.868f);
            view.AddComponent<RectMask2D>();
            var content = Rect(vr, "Content");
            _content = content.rectTransform();
            _content.anchorMin = new Vector2(0f, 1f); _content.anchorMax = new Vector2(1f, 1f); _content.pivot = new Vector2(0.5f, 1f);
            _content.offsetMin = _content.offsetMax = Vector2.zero;
            var vl = content.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 5f; vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false;
            vl.padding = new RectOffset(4, 12, 4, 4);
            content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _scroll = panel.gameObject.AddComponent<ScrollRect>();
            _scroll.viewport = vr; _scroll.content = _content; _scroll.horizontal = false;
            _scroll.movementType = ScrollRect.MovementType.Clamped; _scroll.scrollSensitivity = 40f;

            var sbGo = new GameObject("Scrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            sbGo.transform.SetParent(pr, false);
            sbGo.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.05f);
            Anchor((RectTransform)sbGo.transform, 0.981f, 0.115f, 0.993f, 0.868f);
            var area = Rect(sbGo.transform, "Sliding Area");
            Stretch(area.rectTransform());
            var handle = Img(area.rectTransform(), "Handle", new Color(Accent.r, Accent.g, Accent.b, 0.75f));
            Stretch(handle.rectTransform);
            var sb = sbGo.GetComponent<Scrollbar>();
            sb.handleRect = handle.rectTransform; sb.targetGraphic = handle; sb.direction = Scrollbar.Direction.BottomToTop;
            _scroll.verticalScrollbar = sb;
            _scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

            var add = IconBtn(pr, "plus", "ADD BOT", 24, AddBot, ButtonBg, Accent);
            Anchor((RectTransform)add.transform, 0.025f, 0.02f, 0.37f, 0.098f);
            var balance = IconBtn(pr, "balance", "BALANCE TEAMS", 21, BalanceTeams, ButtonBg, Text);
            Anchor((RectTransform)balance.transform, 0.385f, 0.02f, 0.72f, 0.098f);
            var clear = IconBtn(pr, "trash", "CLEAR", 21, () => { SkirmishSetup.Bots.Clear(); Rebuild(); }, ButtonBg, new Color(1f, 0.45f, 0.4f));
            Anchor((RectTransform)clear.transform, 0.735f, 0.02f, 0.975f, 0.098f);
        }

        private void BuildMatchColumn(RectTransform root)
        {
            var panel = Img(root, "Match", Panel);
            Anchor(panel.rectTransform, 0.577f, 0.125f, 0.865f, 0.76f);
            var pr = panel.rectTransform;
            AddAccentTopBar(pr, Accent);
            Icon(pr, "mode", Accent, 0.04f, 0.915f, 0.12f, 0.985f);
            _matchHeader = Label(pr, "MATCH", 25, Text, true);
            Anchor(_matchHeader.rectTransform, 0.14f, 0.912f, 0.9f, 0.988f);

            float y = 0.905f;
            void Row(Func<string> icon, Func<string> label, Func<string> value, Action<int> step, Func<string> valueIcon = null)
            {
                // One line for each row: its name on the left, its value on the right. The names used to sit above the values in boxes
                // lower than the text, where the ellipsis hides the whole text, so no row had a name.
                y -= 0.0475f;   // up to 13 rows
                var rowIcon = Icon(pr, icon(), Dim, 0.045f, y + 0.009f, 0.085f, y + 0.035f);
                var l = Label(pr, label(), 17, Text);
                Anchor(l.rectTransform, 0.105f, y, 0.425f, y + 0.0435f);
                _refresh.Add(() =>
                {
                    if (l != null) l.text = label();
                    if (rowIcon != null)
                    {
                        rowIcon.sprite = LR2Icons.Get(icon());
                        rowIcon.enabled = rowIcon.sprite != null;
                    }
                });
                Stepper(pr, 0.43f, y, 0.955f, y + 0.0435f, value, step, null, valueIcon);
            }
            Row(() => "mode", () => "MODE", () => SkirmishSetup.ModeNames[ModeIndex()], d =>
            {
                int i = (ModeIndex() + d + SkirmishSetup.Modes.Length) % SkirmishSetup.Modes.Length;
                SkirmishSetup.Mode = SkirmishSetup.Modes[i];
                SyncMapForMode(SkirmishSetup.Mode);
                if (SkirmishSetup.Mode == GameModeType.AimLab && SkirmishSetup.Bots.Count == 0)
                    SkirmishSetup.Bots.Add(new SkirmishBot { archetype = BotArchetype.HumanFitted, humanSubtype = HumanBotSubtype.TokeyFit, difficulty = 1, team = TeamId.Alpha });
                LoadRules(); Rebuild(); OnModeChanged?.Invoke(SkirmishSetup.Mode);
            }, () => ModeIcons[ModeIndex()]);
            Row(() => "map", () => "MAP", () => LR2Session.MapDisplayNames[LR2Session.SelectedMapIndex].Split('-')[0].Trim().ToUpperInvariant(), d =>
            {
                // B223 D1: Aim Lab plays only on its range, and the range only hosts Aim Lab.
                if (SkirmishSetup.Mode == GameModeType.AimLab) return;
                LR2Session.SelectedMapIndex = LR2Session.StepMap(LR2Session.SelectedMapIndex, d, true);
                Rebuild();
            });
            y -= 0.192f;   // 13 rows with the special weapons and the language model: a lower picture keeps the last row off the buttons
            _preview = Img(pr, "MapPreview", Color.white);
            _preview.preserveAspect = false;
            Anchor(_preview.rectTransform, 0.045f, y + 0.008f, 0.955f, y + 0.185f);
            Row(() => "score", () => "SCORE LIMIT", () => $"{_rules.scoreLimit}", d => { _rules.scoreLimit += d * (_rules.scoreLimit < 10 ? 1 : 5); SaveRules(); });
            Row(() => "clock", () => "TIME LIMIT", () => _rules.timeLimitSeconds <= 0f ? "NONE" : $"{Mathf.RoundToInt(_rules.timeLimitSeconds / 60f)} MIN",
                d => { _rules.timeLimitSeconds = Mathf.Max(60f, _rules.timeLimitSeconds + d * 60f); SaveRules(); });
            Row(() => "respawn", () => "RESPAWN", () => $"{_rules.respawnDelay:0.0} S", d => { _rules.respawnDelay = Mathf.Max(0.5f, _rules.respawnDelay + d * 0.5f); SaveRules(); });
            Row(
                () => _activeSection == 1 ? "rules" : "drone",
                () => _activeSection == 1 ? "RECORD TELEMETRY" : SkirmishSetup.Mode == GameModeType.AimLab ? "DRONES AT ONCE" : "SEEKER DRONES",
                () => _activeSection == 1 ? (LR2Settings.RecordTelemetry ? "ON" : "OFF")
                    : SkirmishSetup.Mode == GameModeType.AimLab ? $"{Mathf.Clamp(_rules.maxOrbs, 1, 10)}"
                    : (_rules.spawnOrbs ? "ON" : "OFF"),
                d =>
                {
                    if (_activeSection == 1) LR2Settings.RecordTelemetry = !LR2Settings.RecordTelemetry;
                    // B223 D3a: the range always has drones (ON/OFF was ignored there), so in Aim Lab the row sets how many fly at once.
                    else if (SkirmishSetup.Mode == GameModeType.AimLab) { _rules.maxOrbs = Mathf.Clamp(_rules.maxOrbs + d, 1, 10); SaveRules(); }
                    else { _rules.spawnOrbs = !_rules.spawnOrbs; SaveRules(); }
                });
            Row(
                () => _activeSection == 1 ? "brain" : "gun",
                () => _activeSection == 1 ? "BOT DEBUG HUD" : "YOUR WEAPON",
                () => _activeSection == 1
                    ? HudModeName(LR2Settings.BotDebugHudMode)
                    : LR2Session.AllPrimaryWeaponNames[LR2Session.SelectedPrimaryWeapon],
                d =>
            {
                if (_activeSection == 1) LR2Settings.BotDebugHudMode = (LR2Settings.BotDebugHudMode + d + 3) % 3;
                else
                {
                    int n = LR2Session.SelectablePrimaryCount;
                    LR2Session.SelectedPrimaryWeapon = (LR2Session.SelectedPrimaryWeapon + d + n) % n;
                    Rebuild();
                }
            });
            Row(
                () => _activeSection == 1 ? "spectate" : "mode",
                () => _activeSection == 1 ? "SPECTATOR CAMERA" : "YOUR SCOPE",
                () => _activeSection == 1
                    ? CameraModeName(LR2Settings.SpectatorViewMode)
                    : LR2Session.ScopeNames[LR2Session.SelectedPrimaryScope],
                d =>
            {
                if (_activeSection == 1) LR2Settings.SpectatorViewMode = (LR2Settings.SpectatorViewMode + d + 3) % 3;
                else
                {
                    int n = LR2Session.ScopeNames.Length;
                    LR2Session.SelectedPrimaryScope = (LR2Session.SelectedPrimaryScope + d + n) % n;
                    Rebuild();
                }
            });
            // B440: toggle extra explosive barrels and the great tank / tanker ship event per match
            Row(() => "rules", () => "GREAT BLASTS", () => _rules.greatExplosions ? "ON" : "OFF",
                d => { _rules.greatExplosions = !_rules.greatExplosions; SaveRules(); });
            // B442: toggle knife executions per match
            if (!LR2ExecutionGate.FlagOff)
                Row(() => "rules", () => "EXECUTIONS", () => _rules.executions ? "ON" : "OFF",
                    d => { _rules.executions = !_rules.executions; SaveRules(); });
            // B298 (user 12-18: "let the supressor be an add on too"): the muzzle of the player's guns, the sidearm included
            Row(() => "gun", () => "YOUR MUZZLE", () => LR2Session.MuzzleNames[LR2Session.SelectedMuzzle],
                d => { LR2Session.SelectedMuzzle = (LR2Session.SelectedMuzzle + d + LR2Session.MuzzleNames.Length) % LR2Session.MuzzleNames.Length; Rebuild(); });
            Row(() => "star", () => "SPECIAL WEAPONS", () => LR2Session.SpecialWeaponModeLabels[(int)LR2Session.SpecialWeapons],
                d => { LR2Session.SpecialWeapons = (SpecialWeaponMode)(((int)LR2Session.SpecialWeapons + d + 4) % 4); Rebuild(); });
            if (LR2Edition.Research)
                Row(() => "brain", () => "LLM BOT MODE", () => LlmShortNames[Mathf.Clamp(LR2Settings.LlmMode, 0, LlmShortNames.Length - 1)],
                    d => { LR2Settings.LlmMode = (LR2Settings.LlmMode + d + LlmShortNames.Length) % LlmShortNames.Length; Rebuild(); });

            var opt = IconBtn(pr, "gear", "OPTIONS", 21, () => OnOptions?.Invoke(), ButtonBg, Text);
            Anchor((RectTransform)opt.transform, 0.045f, 0.012f, 0.49f, 0.088f);
            var rules = IconBtn(pr, "rules", "ALL RULES", 21, () => OnRules?.Invoke(), ButtonBg, Text);
            Anchor((RectTransform)rules.transform, 0.51f, 0.012f, 0.955f, 0.088f);
        }

        /// <summary>Redraws the roster, e.g. after the player's callsign changed on the title screen (B131).</summary>
        public void RefreshRoster()
        {
            if (_content != null) Rebuild();
        }

        // ------------------------------------------------------------------ roster
        private void Rebuild()
        {
            for (int i = _content.childCount - 1; i >= 0; i--)
            {
                var old = _content.GetChild(i).gameObject;
                old.SetActive(false); // out of the layout this frame; destroyed at the end of it
                Destroy(old);
            }
            _buildingRows = true;
            bool spectating = _activeSection == 1;
            SkirmishSetup.PlayerSpectates = spectating;
            SkirmishSetup.BlindMode = false;
            if (!spectating) PlayerRow();
            // B223 D4: Aim Lab uses one rival (two bots when watching); the rest of the saved roster stays for the other
            // modes but is not shown, so the lobby does not promise rivals the range never spawns.
            int n = Mathf.Min(SkirmishSetup.Bots.Count, AimLabBotLimit(spectating));
            for (int i = 0; i < n; i++) BotRow(i);
            _buildingRows = false;
            foreach (var r in _refresh) r();
            int maxCap = SkirmishSetup.Mode == GameModeType.AimLab ? AimLabBotLimit(spectating) : SkirmishSetup.MaxBots;
            _countLabel.text = spectating
                ? $"BOTS  <color=#{Hex(Accent)}>{n}</color><size=70%> / {maxCap}</size>"
                : $"PLAYERS  <color=#{Hex(Accent)}>{n + 1}</color><size=70%> / {maxCap + 1}</size>";
            var sprite = Resources.Load<Sprite>(LR2Session.PreviewResourcePath(LR2Session.SelectedMapIndex));
            _preview.sprite = sprite;
            _preview.color = sprite != null ? Color.white : new Color(1f, 1f, 1f, 0.05f);
            bool ok = n >= (spectating ? 2 : 1);
            _startButton.interactable = ok;
            if (_startLabel != null) _startLabel.text = spectating ? "WATCH MATCH" : "START";
            _summary.text = ok ? Summary() : spectating ? "ADD AT LEAST TWO BOTS" : "ADD AT LEAST ONE BOT";
        }

        private string Summary()
        {
            int bots = SkirmishSetup.Bots.Count;
            if (SkirmishSetup.Mode == GameModeType.AimLab)
                return _activeSection == 1
                    ? "SPECTATING  ·  AIM LAB DRONE SHOOTOUT  ·  BOT VS BOT"
                    : "YOU VS RIVAL BOT  ·  AIM LAB DRONE SHOOTOUT  ·  NO MOVEMENT";
            if (_activeSection == 1) return $"SPECTATING  ·  {SkirmishSetup.ModeNames[ModeIndex()]}  ·  {bots} BOTS";
            string adaptive = "";
            foreach (var b in SkirmishSetup.Bots)
                if (b.difficulty == 5) { adaptive = "\n<size=85%>ADAPTIVE: BOTS EASE OFF WHEN YOU ARE BEHIND AND PUSH WHEN YOU LEAD</size>"; break; }
            if (!SkirmishSetup.IsTeamGame) return $"YOU  ·  FREE FOR ALL  ·  {bots} BOTS" + adaptive;
            int teams = SkirmishSetup.TeamCount;
            string kind = teams >= 4 ? "4-WAY" : teams == 3 ? "3-WAY" : teams == 2 ? "2 TEAMS" : "1 TEAM";
            return $"YOU  ·  {kind} {SkirmishSetup.ModeNames[ModeIndex()]}  ·  {bots} BOTS" + adaptive;
        }

        private static void SyncMapForMode(GameModeType mode)
        {
            int aimIdx = Array.IndexOf(LR2Session.MapScenes, "LR2_AimLab");
            if (aimIdx < 0) return;
            if (mode == GameModeType.AimLab) LR2Session.SelectedMapIndex = aimIdx;
            else if (LR2Session.SelectedMapIndex == aimIdx) LR2Session.SelectedMapIndex = 0;
        }

        private RectTransform Row(Color strip)
        {
            var row = Img(_content, "Row", RowColor);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 72f;
            row.gameObject.AddComponent<CanvasGroup>();
            var s = Img(row.rectTransform, "Strip", strip);
            Anchor(s.rectTransform, 0f, 0f, 0f, 1f);
            s.rectTransform.sizeDelta = new Vector2(7f, 0f);
            s.rectTransform.anchoredPosition = new Vector2(3.5f, 0f);
            return row.rectTransform;
        }

        private void PlayerRow()
        {
            // Skirmish includes the player; the Spectate section uses the same roster without a player slot.
            var r = Row(TeamUtil.FriendlyColor);
            Icon(r, "player", TeamUtil.FriendlyColor, 0.025f, 0.2f, 0.068f, 0.8f);
            var name = Label(r, $"YOU  <color=#{Hex(Dim)}><size=72%>{LR2Settings.PlayerName}</size></color>", 26, Text, true);
            Anchor(name.rectTransform, 0.075f, 0f, 0.56f, 1f);
            bool aimLab = SkirmishSetup.Mode == GameModeType.AimLab;
            bool teamMode = TeamsMatter;
            if (teamMode || aimLab) SkirmishSetup.PlayerTeam = TeamId.Alpha;
            Color c = (teamMode || aimLab) ? TeamUtil.FriendlyColor : Dim;
            Icon(r, aimLab ? "drone" : (teamMode ? "shield" : "ffa"), c, 0.672f, 0.22f, 0.71f, 0.78f);
            var t = Label(r, aimLab ? "LANE 1 · YOU" : (teamMode ? "ALPHA · YOU" : "FREE FOR ALL"), 17, c, true);
            Anchor(t.rectTransform, 0.72f, 0f, 0.97f, 1f);
        }

        private void BotRow(int index)
        {
            var bot = SkirmishSetup.Bots[index];
            bool teams = TeamsMatter;
            Color rowCol = teams && bot.team != TeamId.None ? TeamUtil.TeamColor(bot.team) : TeamUtil.EnemyColor; // FFA bots are red in the match too
            var r = Row(rowCol);
            var le = r.GetComponent<LayoutElement>();
            if (le != null) le.preferredHeight = 76f;
            Icon(r, "bot", rowCol, 0.025f, 0.22f, 0.068f, 0.78f);
            var name = Label(r, $"<color=#{Hex(Dim)}>{index + 1:00}</color>  BOT", 22, Text);
            Anchor(name.rectTransform, 0.075f, 0f, 0.215f, 1f);
            int a0 = bot.TopTypeIndex;
            if (a0 == 0)
            {
                // Top-level HUMAN with selectable Subtype pill directly underneath (RESEARCH / TOKEY FIT / PRO STYLE)
                Stepper(r, 0.22f, 0.52f, 0.435f, 0.92f, () => SkirmishSetup.ArchetypeNames[a0], d =>
                {
                    int next = (a0 + d + SkirmishSetup.ArchetypeNames.Length) % SkirmishSetup.ArchetypeNames.Length;
                    bot.SetTopType(next);
                    if (next == 2 && LR2Settings.LlmMode == 0) LR2Settings.LlmMode = (int)LlmIntegrationMode.Person;
                    Rebuild();
                }, ArchColors[a0], () => ArchIcons[a0]);
                int st = Mathf.Clamp((int)bot.humanSubtype, 0, SkirmishSetup.HumanSubtypeNames.Length - 1);
                Stepper(r, 0.22f, 0.07f, 0.435f, 0.47f, () => SkirmishSetup.HumanSubtypeNames[st], d =>
                {
                    int next = (st + d + SkirmishSetup.HumanSubtypeNames.Length) % SkirmishSetup.HumanSubtypeNames.Length;
                    bot.humanSubtype = (HumanBotSubtype)next;
                    bot.archetype = bot.ResolvedArchetype;
                    Rebuild();
                }, SubtypeColors[st], () => st == 0 ? "book" : "star");
            }
            else if (a0 == 2)
            {
                // Top-level LLM with quick LLM Mode selector right below
                Stepper(r, 0.22f, 0.52f, 0.435f, 0.92f, () => SkirmishSetup.ArchetypeNames[a0], d =>
                {
                    int next = (a0 + d + SkirmishSetup.ArchetypeNames.Length) % SkirmishSetup.ArchetypeNames.Length;
                    bot.SetTopType(next);
                    Rebuild();
                }, ArchColors[a0], () => ArchIcons[a0]);
                int lm = Mathf.Clamp(LR2Settings.LlmMode <= 0 ? (int)LlmIntegrationMode.Person : LR2Settings.LlmMode, 1, LlmShortNames.Length - 1);
                Stepper(r, 0.22f, 0.07f, 0.435f, 0.47f, () => LlmShortNames[lm], d =>
                {
                    int next = 1 + ((lm - 1 + d + LlmShortNames.Length - 1) % (LlmShortNames.Length - 1));
                    LR2Settings.LlmMode = next;
                    Rebuild();
                }, ArchColors[2]);
            }
            else
            {
                Stepper(r, 0.22f, 0.14f, 0.435f, 0.86f, () => SkirmishSetup.ArchetypeNames[a0], d =>
                {
                    int next = (a0 + d + SkirmishSetup.ArchetypeNames.Length) % SkirmishSetup.ArchetypeNames.Length;
                    bot.SetTopType(next);
                    if (next == 2 && LR2Settings.LlmMode == 0) LR2Settings.LlmMode = (int)LlmIntegrationMode.Person;
                    Rebuild();
                }, ArchColors[a0], () => ArchIcons[a0]);
            }
            int d0 = Mathf.Clamp(bot.difficulty, 0, DiffColors.Length - 1);
            Stepper(r, 0.442f, 0.14f, 0.658f, 0.86f, () => SkirmishSetup.DifficultyNames[d0], d =>
            {
                bot.difficulty = (bot.difficulty + d + SkirmishSetup.DifficultyNames.Length) % SkirmishSetup.DifficultyNames.Length;
                Rebuild();
            }, DiffColors[d0], () => DiffIcons[d0]);
            TeamStepper(r, () => bot.team, t => bot.team = t);
            var x = IconBtn(r, "trash", "", 16, () => { SkirmishSetup.Bots.Remove(bot); Rebuild(); }, LR2UIPolish.DangerFace, new Color(1f, 0.5f, 0.45f));
            Anchor((RectTransform)x.transform, 0.935f, 0.16f, 0.995f, 0.84f);
        }

        private bool TeamsMatter => SkirmishSetup.Mode != GameModeType.FreeForAll && SkirmishSetup.Mode != GameModeType.Duel && SkirmishSetup.Mode != GameModeType.AimLab;

        private void TeamStepper(RectTransform r, Func<TeamId> get, Action<TeamId> set)
        {
            if (!TeamsMatter)
            {
                bool aimLab = SkirmishSetup.Mode == GameModeType.AimLab;
                Icon(r, aimLab ? "drone" : "ffa", aimLab ? Accent : TeamUtil.EnemyColor, 0.672f, 0.24f, 0.71f, 0.76f);
                var ffa = Label(r, aimLab ? "RIVAL · DRONES" : "FREE FOR ALL", 18, aimLab ? Accent : Dim);
                Anchor(ffa.rectTransform, 0.72f, 0f, 0.93f, 1f);
                return;
            }
            var tc = get() == TeamId.None ? TeamUtil.EnemyColor : TeamUtil.TeamColor(get());
            Stepper(r, 0.665f, 0.14f, 0.93f, 0.86f, () => TeamUtil.ShortName(get()), d => { set(SkirmishSetup.NextTeam(get(), d)); Rebuild(); }, tc,
                    () => get() == TeamId.None ? "ffa" : "shield");
        }

        private static int AimLabBotLimit(bool spectating) =>
            SkirmishSetup.Mode == GameModeType.AimLab ? (spectating ? 2 : 1) : int.MaxValue;

        private void AddBot()
        {
            if (SkirmishSetup.Bots.Count >= SkirmishSetup.MaxBots) return;
            if (SkirmishSetup.Bots.Count >= AimLabBotLimit(_activeSection == 1)) return;
            var b = new SkirmishBot { difficulty = SkirmishSetup.Bots.Count > 0 ? SkirmishSetup.Bots[SkirmishSetup.Bots.Count - 1].difficulty : 1 };
            b.team = TeamsMatter ? SmallestTeam() : TeamId.None;
            SkirmishSetup.Bots.Add(b);
            Rebuild();
            StartCoroutine(ScrollToBottom());
        }

        private IEnumerator ScrollToBottom()
        {
            yield return null;
            if (_scroll != null) _scroll.verticalNormalizedPosition = 0f;
        }

        /// <summary>The used team with the fewest soldiers (the player counts), or Bravo when only one team is used.</summary>
        private TeamId SmallestTeam()
        {
            var counts = new Dictionary<TeamId, int>();
            if (!SkirmishSetup.PlayerSpectates && SkirmishSetup.PlayerTeam != TeamId.None) counts[SkirmishSetup.PlayerTeam] = 1;
            foreach (var b in SkirmishSetup.Bots)
                if (b.team != TeamId.None) { counts.TryGetValue(b.team, out int n); counts[b.team] = n + 1; }
            if (counts.Count < 2) return counts.ContainsKey(TeamId.Alpha) ? TeamId.Bravo : TeamId.Alpha;
            TeamId best = TeamId.Alpha; int min = int.MaxValue;
            foreach (var kv in counts) if (kv.Value < min) { min = kv.Value; best = kv.Key; }
            return best;
        }

        /// <summary>Deal the bots round-robin over the teams already in use (player counted), so sizes differ by at most one.</summary>
        private void BalanceTeams()
        {
            if (!TeamsMatter) return;
            var used = new List<TeamId>();
            if (!SkirmishSetup.PlayerSpectates && SkirmishSetup.PlayerTeam != TeamId.None) used.Add(SkirmishSetup.PlayerTeam);
            foreach (var b in SkirmishSetup.Bots) if (b.team != TeamId.None && !used.Contains(b.team)) used.Add(b.team);
            if (used.Count < 2) { used.Clear(); used.Add(TeamId.Alpha); used.Add(TeamId.Bravo); }
            var size = new Dictionary<TeamId, int>();
            foreach (var t in used) size[t] = 0;
            if (!SkirmishSetup.PlayerSpectates && size.ContainsKey(SkirmishSetup.PlayerTeam)) size[SkirmishSetup.PlayerTeam] = 1;
            foreach (var b in SkirmishSetup.Bots)
            {
                TeamId pick = used[0];
                foreach (var t in used) if (size[t] < size[pick]) pick = t;
                b.team = pick; size[pick]++;
            }
            Rebuild();
        }

        private string AllArchetypeLabel()
        {
            if (SkirmishSetup.Bots.Count == 0) return "-";
            int a = SkirmishSetup.Bots[0].TopTypeIndex;
            foreach (var b in SkirmishSetup.Bots) if (b.TopTypeIndex != a) return "MIXED";
            return SkirmishSetup.ArchetypeNames[a];
        }

        private string AllDifficultyLabel()
        {
            if (SkirmishSetup.Bots.Count == 0) return "-";
            int d = SkirmishSetup.Bots[0].difficulty;
            foreach (var b in SkirmishSetup.Bots) if (b.difficulty != d) return "MIXED";
            return SkirmishSetup.DifficultyNames[Mathf.Clamp(d, 0, SkirmishSetup.DifficultyNames.Length - 1)];
        }

        private int ModeIndex() => Mathf.Max(0, Array.IndexOf(SkirmishSetup.Modes, SkirmishSetup.Mode));

        private static string HudModeName(int mode) => mode switch
        {
            0 => "OFF",
            2 => "ALL BOTS",
            _ => "FOLLOWED"
        };

        private static string CameraModeName(int mode) => mode switch
        {
            1 => "EYE VIEW",
            2 => "FREE",
            _ => "CHASE"
        };

        // ------------------------------------------------------------------ rules
        private void LoadRules()
        {
            var template = _templateFor != null ? _templateFor(SkirmishSetup.Mode) : null;
            _rules = template != null ? LR2Session.LoadModeRules(template) : default;
        }

        /// <summary>Saved per mode, so LR2Session.PrepareConfiguredMatch (which re-applies the saved rules) keeps them.</summary>
        private void SaveRules()
        {
            _rules.ClampFor(SkirmishSetup.Mode);
            LR2Session.SaveModeRules(SkirmishSetup.Mode, _rules);
            foreach (var r in _refresh) r();
        }

        /// <summary>The rules sub-menu may have changed them.</summary>
        public void Reload()
        {
            LoadRules();
            Rebuild();
        }

        private void Start_()
        {
            if (!_startButton.interactable) return;
            ExperimentSessionRunner.ClearSessionState();
            SkirmishSetup.PlayerSpectates = _activeSection == 1;
            SkirmishSetup.BlindMode = false;
            SkirmishSetup.PlayerTeam = SkirmishSetup.PlayerSpectates || !TeamsMatter ? TeamId.None : TeamId.Alpha;
            SyncMapForMode(SkirmishSetup.Mode); // B223 D1 safety net: a map saved from another mode never carries over
            SaveRules();
            LR2Settings.Save();
            SkirmishSetup.Save();
            SkirmishSetup.Active = true;
            OnStart?.Invoke(SkirmishSetup.Mode);
        }

        // ------------------------------------------------------------------ intro animation
        /// <summary>Rows slide in one after another (unscaled time: the menu background runs in slow motion).</summary>
        public void PlayIntro()
        {
            if (_intro != null) StopCoroutine(_intro);
            _intro = StartCoroutine(Intro());
        }

        private IEnumerator Intro()
        {
            var rows = new List<(RectTransform rt, CanvasGroup cg)>();
            for (int i = 0; i < _content.childCount; i++)
            {
                var rt = (RectTransform)_content.GetChild(i);
                var cg = rt.GetComponent<CanvasGroup>();
                if (cg != null && rt.gameObject.activeSelf) { cg.alpha = 0f; rows.Add((rt, cg)); }
            }
            float t0 = Time.unscaledTime;
            while (true)
            {
                bool done = true;
                for (int i = 0; i < rows.Count; i++)
                {
                    if (rows[i].cg == null) continue;
                    float k = Mathf.Clamp01((Time.unscaledTime - t0 - i * 0.03f) / 0.28f);
                    float e = 1f - (1f - k) * (1f - k) * (1f - k);
                    rows[i].cg.alpha = e;
                    if (k < 1f) done = false;
                }
                if (done) break;
                yield return null;
            }
            _intro = null;
        }

        // ------------------------------------------------------------------ widgets
        /// <summary>A "&lt; value &gt;" chip; optional icon in front of the value (re-evaluated on refresh).</summary>
        private void Stepper(RectTransform parent, float x0, float y0, float x1, float y1, Func<string> value, Action<int> step,
                             Color? valueColor = null, Func<string> icon = null)
        {
            var box = Img(parent, "Stepper", Chip);
            Anchor(box.rectTransform, x0, y0, x1, y1);
            // chevron icons, not "<" / ">" text: the heading font has no glyphs for them (user 11-20: "some icons missing
            // from left right buttons")
            var prev = IconBtn(box.rectTransform, "chev-left", "", 22, () => step(-1), LR2UIPolish.ArrowFace, Text);
            Anchor((RectTransform)prev.transform, 0f, 0f, 0.15f, 1f);
            var next = IconBtn(box.rectTransform, "chev-right", "", 22, () => step(1), LR2UIPolish.ArrowFace, Text);
            Anchor((RectTransform)next.transform, 0.85f, 0f, 1f, 1f);
            Color vc = valueColor ?? Text;
            Image ic = null;
            if (icon != null)
            {
                ic = Icon(box.rectTransform, icon(), vc, 0.17f, 0.22f, 0.25f, 0.78f);
                ic.preserveAspect = true;
            }
            var v = Label(box.rectTransform, value(), 24, vc, true);
            v.enableAutoSizing = true;
            v.fontSizeMin = 16f;
            v.fontSizeMax = 20f;
            v.alignment = TextAlignmentOptions.Center;
            Anchor(v.rectTransform, icon != null ? 0.28f : 0.17f, 0f, icon != null ? 0.84f : 0.83f, 1f);
            if (!_buildingRows)
                _refresh.Add(() =>
                {
                    if (v != null) v.text = value();
                    if (ic != null) { ic.sprite = LR2Icons.Get(icon()); ic.enabled = ic.sprite != null; }
                });
        }

        /// <summary>A button with an icon on the left of its label (icon only when the label is empty).</summary>
        private Button IconBtn(Transform parent, string icon, string text, float size, Action onClick, Color bg, Color iconColor)
        {
            var b = Btn(parent, text, size, onClick, bg);
            if (string.IsNullOrEmpty(icon)) return b;
            var label = b.GetComponentInChildren<TMP_Text>();
            bool iconOnly = string.IsNullOrEmpty(text);
            var ic = Icon((RectTransform)b.transform, icon, iconColor, iconOnly ? 0.2f : 0.06f, 0.2f, iconOnly ? 0.8f : 0.06f, 0.8f);
            ic.preserveAspect = true;
            if (!iconOnly)
            {
                LR2IconLabel.On(b, ic, label, size * 1.2f);
            }
            return b;
        }

        private Image Icon(RectTransform parent, string name, Color color, float x0, float y0, float x1, float y1)
        {
            var img = Img(parent, "Icon_" + name, color);
            img.sprite = LR2Icons.Get(name);
            img.preserveAspect = true;
            img.raycastTarget = false;
            img.enabled = img.sprite != null;
            Anchor(img.rectTransform, x0, y0, x1, y1);
            return img;
        }

        private Button Btn(Transform parent, string text, float size, Action onClick, Color bg)
        {
            var img = Img(parent, "Btn_" + text, bg);
            var b = img.gameObject.AddComponent<Button>();
            LR2UIPolish.States(b, bg.r > 0.8f && bg.a > 0.6f);
            b.gameObject.AddComponent<LR2FocusMark>();
            b.onClick.AddListener(() => onClick());
            var l = Label(img.rectTransform, text, size, Text, true);
            l.alignment = TextAlignmentOptions.Center;
            Stretch(l.rectTransform);
            return b;
        }

        private TMP_Text Label(Transform parent, string text, float size, Color color, bool heading = false)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            if (_theme != null && (heading ? _theme.headingFont : _theme.bodyFont) != null) t.font = heading ? _theme.headingFont : _theme.bodyFont;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.richText = true;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.alignment = TextAlignmentOptions.MidlineLeft;
            t.characterSpacing = heading ? 2f : 1f;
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

        private static void AddAccentTopBar(RectTransform panel, Color color)
        {
            var bar = Img(panel, "TopAccent", new Color(color.r, color.g, color.b, 0.85f));
            bar.raycastTarget = false;
            Anchor(bar.rectTransform, 0f, 0.993f, 1f, 1f);
        }

        private static GameObject Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        private static void Anchor(RectTransform rt, float x0, float y0, float x1, float y1)
        {
            rt.anchorMin = new Vector2(x0, y0); rt.anchorMax = new Vector2(x1, y1); rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        private static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);
    }

    internal static class LobbyRectExt
    {
        public static RectTransform rectTransform(this GameObject go) => (RectTransform)go.transform;
    }
}
