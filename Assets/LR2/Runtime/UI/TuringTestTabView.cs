using System;
using System.Collections.Generic;
using LR2.AI;
using LR2.AI.LLM;
using LR2.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LR2.UI
{
    /// <summary>
    /// Super-configurable setup screen for the Spectate -> Turing Test blind evaluation mode.
    /// Scans real player telemetry logs, configures optional Practice calibration (1 min human + 1 min dumb bot),
    /// configures Blind Trial mix across Human Playback / Human Bot / LLM Bot / Dumb Bot, and persists presets.
    /// </summary>
    public class TuringTestTabView : MonoBehaviour
    {
        private static readonly Color Panel = new Color(0.028f, 0.034f, 0.042f, 0.95f);
        private static readonly Color SubCard = new Color(0.055f, 0.06f, 0.07f, 0.88f);
        private static Color ButtonBg => LR2UIKit.Raised;
        private static readonly Color Chip = new Color(0.075f, 0.082f, 0.092f, 0.94f);
        private static Color Accent => LR2UIKit.Accent;
        private static Color Green => LR2UIKit.Good;
        private static Color Red => LR2UIKit.Bad;
        private static Color Text => LR2UIKit.Text;
        private static Color Dim => LR2UIKit.Dim;

        private static readonly string[] ClipStartNames = { "AUTO ACTION", "BEGINNING", "RANDOM CLIP" };
        private static readonly string[] CameraLockNames = { "LOCKED: 1P EYE", "LOCKED: CHASE", "ALLOW SWITCH [V]" };
        private static readonly GameModeType[] FallbackModes = { GameModeType.FreeForAll, GameModeType.TeamDeathmatch, GameModeType.Duel };
        private static readonly string[] FallbackModeNames = { "FREE FOR ALL", "TEAM DEATHMATCH", "1V1 DUEL" };

        private UITheme _theme;
        private TuringTestConfig _cfg;
        private readonly List<TuringLogMatchInfo> _logs = new List<TuringLogMatchInfo>();
        private int _selectedLogIdx;
        private readonly List<Action> _refresh = new List<Action>();

        private TMP_Text _logDetailsText;
        private TMP_Text _noteText;       // how it works, or what this session has to fall back to
        private TMP_Text _footerSummary;
        private List<TuringTestRunner.BotRecording> _recs;   // recorded bots, read when the page is open and needs them
        private bool _opened;
        private Button _startBtn;
        private string _toastText = "";

        public Action OnBack;
        public Action<TuringTestConfig> OnStartTuringTest;
        /// <summary>12-11 Replay Studio: watch the selected log match start to end with free spectating.</summary>
        public Action<TuringLogMatchInfo> OnStartReplayViewer;
        /// <summary>12-11 Replay Studio: side-by-side human-vs-bot showcases from the recorded matches.</summary>
        public Action<SideBySideConfig> OnStartSideBySide;
        private SideBySideConfig _sbs;
        private GameObject _sbsModal;
        public IReadOnlyList<TuringLogMatchInfo> AvailableLogs => _logs;
        public int ScannedLogCount => _logs.Count;
        public TuringTestConfig Config => _cfg;

        public void RefreshView()
        {
            _opened = true;
            RescanLogs(preserveSelection: true);
            RefreshAll();
        }

        public static TuringTestTabView Create(Transform parent)
        {
            var go = new GameObject("TuringTestTab", typeof(RectTransform), typeof(TuringTestTabView));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            Stretch(rt);
            var view = go.GetComponent<TuringTestTabView>();
            view.Build(rt);
            return view;
        }

        private void Build(RectTransform root)
        {
            _theme = Resources.Load<UITheme>("LR2/UITheme");
            _cfg = TuringTestRunner.LoadDraft();
            RescanLogs(preserveSelection: true);

            BuildTopToolbar(root);
            BuildLeftColumn(root);
            BuildRightColumn(root);

            var back = IconBtn(root, "back", "BACK", 26f, () => OnBack?.Invoke(), ButtonBg, Text);
            Anchor((RectTransform)back.transform, 0.135f, 0.035f, 0.240f, 0.100f);

            _footerSummary = Label(root, "", 18f, Text);
            _footerSummary.textWrappingMode = TextWrappingModes.Normal; // with a message in front it takes a second line
            LR2UIPolish.OnScene(_footerSummary);
            _footerSummary.alignment = TextAlignmentOptions.MidlineRight;
            Anchor(_footerSummary.rectTransform, 0.250f, 0.035f, 0.655f, 0.100f);

            _startBtn = IconBtn(root, "play", "START TURING TEST", 25f, () =>
            {
                if (TotalTrials() <= 0) return;
                TuringTestRunner.SaveDraft(_cfg);
                OnStartTuringTest?.Invoke(_cfg);
            }, new Color(Accent.r, Accent.g, Accent.b, 0.94f), new Color(0.05f, 0.05f, 0.05f));
            Anchor((RectTransform)_startBtn.transform, 0.665f, 0.030f, 0.865f, 0.110f);
            var startLbl = _startBtn.GetComponentInChildren<TMP_Text>();
            if (startLbl != null) startLbl.color = new Color(0.05f, 0.05f, 0.05f);

            BuildSideBySideModal(root);
            RefreshAll();
        }

        private static readonly string[] SbsBotSets = { "ALL BOT TYPES", "HUMAN-LIKE ONLY", "HUMAN-LIKE + LLM", "LLM ONLY", "DUMB ONLY" };

        private int SbsBotSet()
        {
            bool h = _sbs.includeHumanLike, l = _sbs.includeLlm, d = _sbs.includeDumb;
            if (h && l && d) return 0;
            if (h && !l && !d) return 1;
            if (h && l && !d) return 2;
            if (!h && l && !d) return 3;
            if (!h && !l && d) return 4;
            return 0;
        }

        private void SetSbsBotSet(int i)
        {
            _sbs.includeHumanLike = i == 0 || i == 1 || i == 2;
            _sbs.includeLlm = i == 0 || i == 2 || i == 3;
            _sbs.includeDumb = i == 0 || i == 4;
        }

        private static float StepSeconds(float s, int d)
        {
            float step = s < 120f || (s == 120f && d < 0) ? 15f : s < 600f || (s == 600f && d < 0) ? 60f : 300f;
            return Mathf.Clamp(s + d * step, 15f, 1800f);
        }

        private static readonly float[] SbsSpeeds = { 0.5f, 0.75f, 1f, 1.25f, 1.5f, 2f };
        private static readonly float[] ViewerSpeeds = { 0.25f, 0.5f, 1f, 2f, 4f };
        private static readonly float[] DecisionSteps = { 0f, 10f, 15f, 20f, 30f, 45f, 60f, 90f, 120f };

        private static int Wrap(int i, int n) => ((i % n) + n) % n;

        private static int Nearest(float[] steps, float v)
        {
            int best = 0;
            for (int i = 1; i < steps.Length; i++) if (Mathf.Abs(steps[i] - v) < Mathf.Abs(steps[best] - v)) best = i;
            return best;
        }

        private static float StepIn(float[] steps, float v, int d) => steps[Mathf.Clamp(Nearest(steps, v) + d, 0, steps.Length - 1)];

        private const float SbsRowTop = 0.835f, SbsRowPitch = 0.045f, SbsRowH = 0.038f;

        private void SbsHeader(RectTransform p, int col, int row, string text)
        {
            float y0 = SbsRowTop - row * SbsRowPitch;
            var l = Label(p, text, 18f, Accent, true);
            Anchor(l.rectTransform, col == 0 ? 0.025f : 0.515f, y0, col == 0 ? 0.485f : 0.975f, y0 + SbsRowH);
        }

        private void SbsRow(RectTransform p, int col, int row, string label, Func<string> val, Action<int> step)
        {
            float y0 = SbsRowTop - row * SbsRowPitch;
            float x = col == 0 ? 0.025f : 0.515f;
            var l = Label(p, label, 18f, Text);
            Anchor(l.rectTransform, x, y0, x + 0.185f, y0 + SbsRowH);
            Stepper(p, x + 0.19f, y0, x + 0.46f, y0 + SbsRowH, val, d => { step(d); ReplayStudio.SaveConfig(_sbs); RefreshAll(); }, Accent);
        }

        private static string OnOff(bool b) => b ? "ON" : "OFF";

        /// <summary>12-11 (user: "make everything configurable"): every Replay Studio setting, saved as it changes. The
        /// side-by-side study starts from here; WATCH MATCH uses the viewer rows.</summary>
        private void BuildSideBySideModal(RectTransform root)
        {
            _sbs = ReplayStudio.LoadConfig();
            var dim = Img(root, "SideBySideModal", new Color(0f, 0f, 0f, 0.78f));
            Stretch(dim.rectTransform);
            _sbsModal = dim.gameObject;
            var panel = Img(dim.rectTransform, "Panel", Panel);
            Anchor(panel.rectTransform, 0.14f, 0.05f, 0.86f, 0.95f);
            AddAccentTopBar(panel.rectTransform, Accent);
            var pr = panel.rectTransform;
            var head = Label(pr, "REPLAY STUDIO SETTINGS", 24f, Text, true);
            Anchor(head.rectTransform, 0.025f, 0.935f, 0.975f, 0.985f);
            var info = Label(pr, "Side by side: the recorded human and one bot of the same match, each in half the screen; pick the human. "
                               + "Settings save as you change them.", 18f, Dim);
            info.textWrappingMode = TextWrappingModes.Normal;
            Anchor(info.rectTransform, 0.025f, 0.885f, 0.975f, 0.935f);

            // ---- left: what is shown + the full-match viewer
            SbsHeader(pr, 0, 0, "WHAT IS SHOWN");
            SbsRow(pr, 0, 1, "SHOWCASES", () => $"{_sbs.pairCount}", d => _sbs.pairCount = Mathf.Clamp(_sbs.pairCount + d, 1, 30));
            SbsRow(pr, 0, 2, "LENGTH OF EACH", () => _sbs.pairSeconds >= 60f ? $"{_sbs.pairSeconds / 60f:0.##} MIN" : $"{_sbs.pairSeconds:0} SEC",
                d => _sbs.pairSeconds = StepSeconds(_sbs.pairSeconds, d));
            SbsRow(pr, 0, 3, "LONGER THAN A MATCH", () => _sbs.longClips == SbsLongClips.CutAtMatchEnd ? "STOP AT MATCH END" : "GO ON IN NEXT MATCH",
                d => _sbs.longClips = (SbsLongClips)Wrap((int)_sbs.longClips + d, 2));
            SbsRow(pr, 0, 4, "BOTS SHOWN", () => SbsBotSets[SbsBotSet()], d => SetSbsBotSet(Wrap(SbsBotSet() + d, SbsBotSets.Length)));
            SbsRow(pr, 0, 5, "SESSIONS", () => string.IsNullOrEmpty(_sbs.sessionFilter) ? "ALL SESSIONS" : _sbs.sessionFilter.ToUpperInvariant(), d =>
            {
                var labels = ReplayStudio.SessionLabels(_logs);
                labels.Insert(0, "");
                int i = Mathf.Max(0, labels.FindIndex(x => string.Equals(x, _sbs.sessionFilter, StringComparison.OrdinalIgnoreCase)));
                _sbs.sessionFilter = labels[Wrap(i + d, labels.Count)];
            });
            SbsRow(pr, 0, 6, "MOMENTS", () => TuringMoments.Label(_sbs.moments), d => _sbs.moments = (TuringMomentMode)Wrap((int)_sbs.moments + d, 7));
            SbsRow(pr, 0, 7, "MOMENT MUST FIT", () => _sbs.bothSameMoment ? "BOTH SIDES AT ONCE" : "EITHER SIDE", d => _sbs.bothSameMoment = !_sbs.bothSameMoment);
            SbsRow(pr, 0, 8, "MAX PER MATCH", () => _sbs.maxPairsPerMatch <= 0 ? "NO LIMIT" : $"{_sbs.maxPairsPerMatch}",
                d => _sbs.maxPairsPerMatch = Wrap(_sbs.maxPairsPerMatch + d, 7));
            SbsRow(pr, 0, 9, "HUMAN'S SIDE", () => _sbs.sides == SbsSides.Random ? "RANDOM" : _sbs.sides == SbsSides.HumanLeft ? "ALWAYS LEFT (A)" : "ALWAYS RIGHT (B)",
                d => _sbs.sides = (SbsSides)Wrap((int)_sbs.sides + d, 3));
            SbsHeader(pr, 0, 10, "WATCH MATCH (FULL REPLAY)");
            SbsRow(pr, 0, 11, "START VIEW", () => _sbs.viewerStartView == 0 ? "CHASE" : _sbs.viewerStartView == 1 ? "EYE" : "FREE CAM",
                d => _sbs.viewerStartView = Wrap(_sbs.viewerStartView + d, 3));
            SbsRow(pr, 0, 12, "CAMERA", () => _sbs.viewerFollowHuman ? "STAY ON THE HUMAN" : "AUTO DIRECTOR", d => _sbs.viewerFollowHuman = !_sbs.viewerFollowHuman);
            SbsRow(pr, 0, 13, "START SPEED", () => $"{_sbs.viewerSpeed:0.##}x", d => _sbs.viewerSpeed = StepIn(ViewerSpeeds, _sbs.viewerSpeed, d));
            SbsRow(pr, 0, 14, "HIT MARKERS", () => OnOff(_sbs.viewerHitMarkers), d => _sbs.viewerHitMarkers = !_sbs.viewerHitMarkers);

            // ---- right: how it looks + judging
            SbsHeader(pr, 1, 0, "HOW IT LOOKS");
            SbsRow(pr, 1, 1, "VIEW", () => _sbs.view == SbsView.Eye ? "THROUGH THEIR EYES" : "CHASE CAMERA", d => _sbs.view = (SbsView)Wrap((int)_sbs.view + d, 2));
            SbsRow(pr, 1, 2, "CROSSHAIR DOT", () => OnOff(_sbs.crosshair), d => _sbs.crosshair = !_sbs.crosshair);
            SbsRow(pr, 1, 3, "HIT MARKERS", () => OnOff(_sbs.hitMarkers), d => _sbs.hitMarkers = !_sbs.hitMarkers);
            SbsRow(pr, 1, 4, "NAME TAGS", () => _sbs.namesHidden ? "HIDDEN (SUBJECT_N)" : "REAL NAMES", d => _sbs.namesHidden = !_sbs.namesHidden);
            SbsRow(pr, 1, 5, "AUDIO STARTS ON", () => _sbs.audioPane == 0 ? "LEFT (A)" : "RIGHT (B)", d => _sbs.audioPane = 1 - _sbs.audioPane);
            SbsRow(pr, 1, 6, "PLAYBACK SPEED", () => $"{_sbs.playbackSpeed:0.##}x", d => _sbs.playbackSpeed = StepIn(SbsSpeeds, _sbs.playbackSpeed, d));
            SbsRow(pr, 1, 7, "MOMENT NAME", () => _sbs.showMoment ? "SHOWN" : "HIDDEN", d => _sbs.showMoment = !_sbs.showMoment);
            SbsHeader(pr, 1, 8, "JUDGING");
            SbsRow(pr, 1, 9, "ANSWERS SHOWN", () => _sbs.reveal == SbsReveal.AtEnd ? "AT THE END" : "AFTER EACH", d => _sbs.reveal = (SbsReveal)Wrap((int)_sbs.reveal + d, 2));
            SbsRow(pr, 1, 10, "CONFIDENCE", () => _sbs.askConfidence ? "ASK (1-5)" : "DO NOT ASK", d => _sbs.askConfidence = !_sbs.askConfidence);
            SbsRow(pr, 1, 11, "DECISION TIMER", () => _sbs.decisionSeconds <= 0f ? "NONE" : $"{_sbs.decisionSeconds:0} SEC",
                d => _sbs.decisionSeconds = StepIn(DecisionSteps, _sbs.decisionSeconds, d));
            SbsRow(pr, 1, 12, "WHEN THE CLIP ENDS", () => _sbs.loopUntilPicked ? "REPLAY UNTIL YOU PICK" : "FREEZE, THEN PICK", d => _sbs.loopUntilPicked = !_sbs.loopUntilPicked);
            SbsRow(pr, 1, 13, "F8 (DECIDE EARLY)", () => _sbs.freezeOnDecision ? "FREEZES THE CLIP" : "CLIP KEEPS PLAYING", d => _sbs.freezeOnDecision = !_sbs.freezeOnDecision);
            var reset = IconBtn(pr, "back", "RESET TO DEFAULTS", 18f, () =>
            {
                string dir = _sbs != null ? _sbs.customLogsDir : "";
                _sbs = new SideBySideConfig { customLogsDir = dir };
                ReplayStudio.SaveConfig(_sbs);
                RefreshAll();
            }, ButtonBg, Dim);
            float ry = SbsRowTop - 14 * SbsRowPitch;
            Anchor((RectTransform)reset.transform, 0.705f, ry, 0.975f, ry + SbsRowH);

            var total = Label(pr, "", 18f, Dim);
            total.textWrappingMode = TextWrappingModes.Normal;
            Anchor(total.rectTransform, 0.025f, 0.124f, 0.975f, 0.200f);
            _refresh.Add(() =>
            {
                if (total == null || _sbs == null) return;
                string longNote = _sbs.longClips == SbsLongClips.CutAtMatchEnd
                    ? "a showcase stops at its match's end (matches are ~3 min)"
                    : "a long showcase goes on in other matches, with the same kind of bot";
                total.text = $"~{_sbs.pairCount * _sbs.pairSeconds / 60f:0} MIN OF FOOTAGE (+ YOUR PICKS) · {longNote} · after a death both sides go on 8 s later";
                if (_sbsModal == null || !_sbsModal.activeSelf) return;
                string note = ReplayStudio.SetupNote(_sbs, _logs);
                if (note.Length > 0) total.text += $"\n<color=#{ColorUtility.ToHtmlStringRGB(Accent)}>{note}</color>";
            });
            var cancel = IconBtn(pr, "back", "CLOSE", 24f, () => _sbsModal.SetActive(false), ButtonBg, Text);
            Anchor((RectTransform)cancel.transform, 0.025f, 0.030f, 0.33f, 0.120f);
            var go = IconBtn(pr, "play", "START SIDE BY SIDE", 26f, () =>
            {
                _sbs.customLogsDir = _cfg != null ? _cfg.customLogsDir ?? "" : "";
                ReplayStudio.SaveConfig(_sbs);
                OnStartSideBySide?.Invoke(_sbs);
                if (!ReplayStudio.IsActive && !string.IsNullOrEmpty(ReplayStudio.LastError)) { _toastText = ReplayStudio.LastError; RefreshAll(); }
                else _sbsModal.SetActive(false);
            }, new Color(Accent.r, Accent.g, Accent.b, 0.94f), new Color(0.05f, 0.05f, 0.05f));
            Anchor((RectTransform)go.transform, 0.36f, 0.030f, 0.975f, 0.120f);
            var goLbl = go.GetComponentInChildren<TMP_Text>();
            if (goLbl != null) goLbl.color = new Color(0.05f, 0.05f, 0.05f);
            _sbsModal.SetActive(false);
        }

        /// <summary>A match counts as picked when it was chosen with the stepper or named in a preset. Otherwise the newest one is used, also when more are recorded later.</summary>
        public void RescanLogs(bool preserveSelection = true)
        {
            string prevDir = preserveSelection && _cfg != null && _cfg.sourcePicked ? _cfg.sourceMatchDir : "";
            _recs = null;
            _logs.Clear();
            _logs.AddRange(TuringTestRunner.ScanAvailableLogs(_cfg != null ? _cfg.customLogsDir : null));
            _selectedLogIdx = 0;
            if (_logs.Count > 0)
            {
                int found = string.IsNullOrEmpty(prevDir) ? -1 : _logs.FindIndex(l => string.Equals(l.matchDir, prevDir, StringComparison.OrdinalIgnoreCase));
                _selectedLogIdx = Mathf.Max(0, found);
                _cfg.sourcePicked = found >= 0;
                _cfg.sourceMatchDir = found >= 0 ? prevDir : "";
            }
            else if (_cfg != null)
            {
                _cfg.sourceMatchDir = "";
            }
        }

        private void BuildTopToolbar(RectTransform root)
        {
            var bar = Img(root, "TuringToolbar", Panel);
            Anchor(bar.rectTransform, 0.135f, 0.772f, 0.865f, 0.844f);
            AddAccentTopBar(bar.rectTransform, Accent);
            var br = bar.rectTransform;

            var badge = Icon(br, "spectate", Accent, 0.012f, 0.20f, 0.042f, 0.80f);
            var title = Label(br, "BLIND TURING STUDY", 20f, Text, true);
            Anchor(title.rectTransform, 0.048f, 0.10f, 0.246f, 0.90f);

            // 12-11 Replay Studio: watch a recorded match freely, or judge human vs bot side by side
            var watchBtn = IconBtn(br, "spectate", "WATCH MATCH", 18f, () =>
            {
                if (_logs.Count == 0) { _toastText = "NO LOG MATCH TO WATCH"; RefreshAll(); return; }
                OnStartReplayViewer?.Invoke(_logs[Mathf.Clamp(_selectedLogIdx, 0, _logs.Count - 1)]);
                if (!ReplayStudio.IsActive && !string.IsNullOrEmpty(ReplayStudio.LastError)) { _toastText = ReplayStudio.LastError; RefreshAll(); }
            }, ButtonBg, Accent);
            Anchor((RectTransform)watchBtn.transform, 0.250f, 0.13f, 0.389f, 0.84f);

            var sbsBtn = IconBtn(br, "play", "SIDE BY SIDE", 18f, () => { if (_sbsModal != null) { _sbsModal.SetActive(true); RefreshAll(); } }, ButtonBg, Accent);
            Anchor((RectTransform)sbsBtn.transform, 0.394f, 0.13f, 0.533f, 0.84f);

            var saveBtn = IconBtn(br, "copy", "SAVE JSON", 18f, () =>
            {
                var preset = _cfg.Clone();     // a preset names its match, also when it is simply the newest one now
                if (_logs.Count > 0) preset.sourceMatchDir = _logs[Mathf.Clamp(_selectedLogIdx, 0, _logs.Count - 1)].matchDir;
                string path = TuringTestRunner.SavePresetFile(preset);
                _toastText = string.IsNullOrEmpty(path) ? "SAVE FAILED" : "SAVED PRESET JSON";
                RefreshAll();
            }, ButtonBg, Text);
            Anchor((RectTransform)saveBtn.transform, 0.538f, 0.13f, 0.655f, 0.84f);

            var loadBtn = IconBtn(br, "rules", "LOAD JSON", 18f, () =>
            {
                var loaded = TuringTestRunner.LoadLatestPresetFile(out _);
                if (loaded != null)
                {
                    _cfg = loaded;
                    _cfg.sourcePicked = !string.IsNullOrEmpty(_cfg.sourceMatchDir);
                    RescanLogs(preserveSelection: true);
                    TuringTestRunner.SaveDraft(_cfg);
                    _toastText = "LOADED PRESET JSON";
                }
                else
                {
                    _toastText = "NO PRESET JSON FOUND";
                }
                RefreshAll();
            }, ButtonBg, Accent);
            Anchor((RectTransform)loadBtn.transform, 0.660f, 0.13f, 0.777f, 0.84f);

            var resetBtn = IconBtn(br, "respawn", "RESET", 18f, () =>
            {
                _cfg = new TuringTestConfig();
                RescanLogs(preserveSelection: false);
                SaveAndRefresh("RESET TO DEFAULTS");
            }, ButtonBg, Dim);
            Anchor((RectTransform)resetBtn.transform, 0.782f, 0.13f, 0.869f, 0.84f);

            var logsBtn = IconBtn(br, "mode", "OPEN LOGS", 18f, OpenTuringLogsFolder, ButtonBg, Accent);
            Anchor((RectTransform)logsBtn.transform, 0.874f, 0.13f, 0.992f, 0.84f);
        }

        private void BuildLeftColumn(RectTransform root)
        {
            var panel = Img(root, "TuringSourcePracticePanel", Panel);
            Anchor(panel.rectTransform, 0.135f, 0.122f, 0.495f, 0.760f);
            AddAccentTopBar(panel.rectTransform, Accent);
            var pr = panel.rectTransform;

            Icon(pr, "player", Accent, 0.025f, 0.922f, 0.072f, 0.978f);
            var head = Label(pr, "PLAYER TELEMETRY LOG & PRACTICE SETUP", 20f, Text, true);
            Anchor(head.rectTransform, 0.082f, 0.916f, 0.975f, 0.984f);

            // Row 1: Log picker + rescan button
            var logLbl = Label(pr, "SOURCE MATCH LOG", 18f, Dim, true);
            Anchor(logLbl.rectTransform, 0.030f, 0.865f, 0.74f, 0.905f);

            Stepper(pr, 0.030f, 0.800f, 0.765f, 0.862f, () =>
            {
                if (_logs.Count == 0) return "NO PLAYER LOGS FOUND";
                var info = _logs[Mathf.Clamp(_selectedLogIdx, 0, _logs.Count - 1)];
                string mapShort = info.sceneName.Replace("LR2_", "");
                return $"{info.sessionLabel} / {info.matchLabel} · {mapShort}";
            }, d =>
            {
                if (_logs.Count == 0) return;
                _selectedLogIdx = (_selectedLogIdx + d + _logs.Count) % _logs.Count;
                _cfg.sourcePicked = true;
                _cfg.sourceMatchDir = _logs[_selectedLogIdx].matchDir;
                SaveAndRefresh("");
            }, Accent, () => "player");

            var rescan = IconBtn(pr, "respawn", "RESCAN", 18f, () =>
            {
                RescanLogs(preserveSelection: true);
                SaveAndRefresh($"FOUND {_logs.Count} LOG MATCH(ES)");
            }, ButtonBg, Accent);
            Anchor((RectTransform)rescan.transform, 0.775f, 0.800f, 0.970f, 0.862f);

            var detailBox = Img(pr, "LogDetailBox", SubCard);
            Anchor(detailBox.rectTransform, 0.030f, 0.720f, 0.970f, 0.790f);
            _logDetailsText = Label(detailBox.rectTransform, "", 18f, Text);
            _logDetailsText.textWrappingMode = TextWrappingModes.Normal;
            Anchor(_logDetailsText.rectTransform, 0.020f, 0.06f, 0.980f, 0.94f);

            // 12-11: moments, bot source and looping (user: loop until rated; meaningful, comparable moments; all configurable)
            RowStepper(pr, 0.642f, 0.706f, "MOMENTS",
                () => TuringMoments.Label(_cfg.moments),
                d =>
                {
                    _cfg.moments = (TuringMomentMode)(((int)_cfg.moments + d + 7) % 7);
                    _cfg.clipStartMode = TuringMoments.StartMode(_cfg.moments);   // live-bot sessions use the old window rule
                    SaveAndRefresh("");
                }, Accent);

            Stepper(pr, 0.030f, 0.568f, 0.495f, 0.632f,
                () => _cfg.syncSettingsFromLog ? "MAP: SYNC FROM LOG" : "MAP: MANUAL BELOW",
                _ => { _cfg.syncSettingsFromLog = !_cfg.syncSettingsFromLog; SaveAndRefresh(""); }, Green);
            Stepper(pr, 0.505f, 0.568f, 0.970f, 0.632f,
                () => _cfg.showMoment ? "MOMENT NAME: SHOWN" : "MOMENT NAME: HIDDEN",
                _ => { _cfg.showMoment = !_cfg.showMoment; SaveAndRefresh(""); }, Text);

            var pracHead = Label(pr, "PRACTICE, SOURCE OF THE BOTS, LOOPING", 18f, Accent, true);
            Anchor(pracHead.rectTransform, 0.030f, 0.514f, 0.970f, 0.556f);

            Stepper(pr, 0.030f, 0.442f, 0.495f, 0.506f,
                () => _cfg.practiceEnabled ? "PRACTICE: ON" : "PRACTICE: OFF",
                _ => { _cfg.practiceEnabled = !_cfg.practiceEnabled; SaveAndRefresh(""); }, Accent);
            Stepper(pr, 0.505f, 0.442f, 0.970f, 0.506f,
                () => _cfg.botTrials == TuringBotTrialSource.Recorded ? "BOTS: RECORDED" : "BOTS: LIVE",
                _ => { _cfg.botTrials = _cfg.botTrials == TuringBotTrialSource.Recorded ? TuringBotTrialSource.Live : TuringBotTrialSource.Recorded; SaveAndRefresh(""); }, Accent);

            Stepper(pr, 0.030f, 0.368f, 0.495f, 0.432f,
                () => $"PRACTICE HUMAN: {_cfg.practiceHumanSeconds:0} SEC",
                d => { _cfg.practiceHumanSeconds = Mathf.Clamp(_cfg.practiceHumanSeconds + d * 15f, 15f, 300f); SaveAndRefresh(""); }, Accent);
            Stepper(pr, 0.505f, 0.368f, 0.970f, 0.432f,
                () => $"PRACTICE DUMB: {_cfg.practiceDumbSeconds:0} SEC",
                d => { _cfg.practiceDumbSeconds = Mathf.Clamp(_cfg.practiceDumbSeconds + d * 15f, 15f, 300f); SaveAndRefresh(""); }, Red);

            RowStepper(pr, 0.294f, 0.358f, "WHEN A CLIP ENDS",
                () => _cfg.botTrials != TuringBotTrialSource.Recorded ? "ENDS (LOOP NEEDS RECORDED BOTS)"
                    : _cfg.loopUntilRated ? "REPLAYS UNTIL RATED" : "ENDS, THEN RATE",
                _ => { _cfg.loopUntilRated = !_cfg.loopUntilRated; SaveAndRefresh(""); }, Green);

            // Manual / Fallback section cleanly framed below
            var fbBox = Img(pr, "FallbackBox", SubCard);
            Anchor(fbBox.rectTransform, 0.030f, 0.146f, 0.970f, 0.280f);
            var fbr = fbBox.rectTransform;

            var fbHead = Label(fbr, "MANUAL SETUP (NO LOG OR SYNC OFF)", 18f, Text);
            Anchor(fbHead.rectTransform, 0.025f, 0.52f, 0.49f, 0.94f);

            Stepper(fbr, 0.025f, 0.06f, 0.49f, 0.48f,
                () => "MAP: " + LR2Session.MapDisplayNames[Mathf.Clamp(_cfg.fallbackMapIndex, 0, LR2Session.MapDisplayNames.Length - 1)].Split('-')[0].Trim(),
                d =>
                {
                    int n = Mathf.Max(1, LR2Session.MapScenes.Length - 1);
                    _cfg.fallbackMapIndex = (_cfg.fallbackMapIndex + d + n) % n;
                    SaveAndRefresh("");
                }, Text);

            Stepper(fbr, 0.51f, 0.06f, 0.975f, 0.48f,
                () => "MODE: " + FallbackModeNames[FallbackModeSlot()],
                d =>
                {
                    int nxt = (FallbackModeSlot() + d + FallbackModes.Length) % FallbackModes.Length;
                    _cfg.fallbackModeIndex = (int)FallbackModes[nxt];
                    SaveAndRefresh("");
                }, Text);

            Stepper(fbr, 0.51f, 0.52f, 0.975f, 0.94f,
                () => $"{_cfg.fallbackBotCount} PARTICIPANTS",
                d =>
                {
                    _cfg.fallbackBotCount = Mathf.Clamp(_cfg.fallbackBotCount + d, TuringTestRunner.MinParticipants, TuringTestRunner.MaxFallbackParticipants);
                    SaveAndRefresh("");
                }, Text);

            _noteText = Label(pr, HowItWorks, 18f, Dim);
            _noteText.textWrappingMode = TextWrappingModes.Normal;
            _noteText.enableAutoSizing = true;
            _noteText.fontSizeMin = 16f;
            _noteText.fontSizeMax = 18f;
            Anchor(_noteText.rectTransform, 0.030f, 0.010f, 0.970f, 0.138f);
        }

        private void BuildRightColumn(RectTransform root)
        {
            var panel = Img(root, "TuringTrialsBotsPanel", Panel);
            Anchor(panel.rectTransform, 0.505f, 0.122f, 0.865f, 0.760f);
            AddAccentTopBar(panel.rectTransform, Accent);
            var pr = panel.rectTransform;

            Icon(pr, "flask", Accent, 0.025f, 0.922f, 0.072f, 0.978f);
            var head = Label(pr, "BLIND TRIAL QUEUE & BOT SIMULATOR SETTINGS", 20f, Text, true);
            Anchor(head.rectTransform, 0.082f, 0.916f, 0.975f, 0.984f);

            var sec1 = Label(pr, "NUMBER OF TRIALS (0 TO 6 OF EACH)", 18f, Accent, true);
            Anchor(sec1.rectTransform, 0.030f, 0.866f, 0.970f, 0.908f);

            RowStepper(pr, 0.794f, 0.858f, "REAL HUMAN PLAYBACKS",
                () => $"{_cfg.humanPlaybackTrials} TRIAL(S)",
                d => { _cfg.humanPlaybackTrials = Mathf.Clamp(_cfg.humanPlaybackTrials + d, 0, 6); SaveAndRefresh(""); },
                Accent);

            RowStepper(pr, 0.720f, 0.784f, "HUMAN-LIKE BOTS",
                () => $"{_cfg.humanBotTrials} TRIAL(S)",
                d => { _cfg.humanBotTrials = Mathf.Clamp(_cfg.humanBotTrials + d, 0, 6); SaveAndRefresh(""); },
                Accent);

            RowStepper(pr, 0.646f, 0.710f, "LLM BOTS",
                () => $"{_cfg.llmBotTrials} TRIAL(S)",
                d => { _cfg.llmBotTrials = Mathf.Clamp(_cfg.llmBotTrials + d, 0, 6); SaveAndRefresh(""); },
                Accent);

            RowStepper(pr, 0.572f, 0.636f, "DUMB BOTS",
                () => $"{_cfg.dumbBotTrials} TRIAL(S)",
                d => { _cfg.dumbBotTrials = Mathf.Clamp(_cfg.dumbBotTrials + d, 0, 6); SaveAndRefresh(""); },
                Red);

            var sec2 = Label(pr, "BOTS AND WHAT IS HIDDEN", 18f, Accent, true);
            Anchor(sec2.rectTransform, 0.030f, 0.514f, 0.970f, 0.556f);

            RowStepper(pr, 0.442f, 0.506f, "HUMAN BOT SUBTYPE",
                () => SkirmishSetup.HumanSubtypeNames[Mathf.Clamp((int)_cfg.humanBotSubtype, 0, 2)],
                d =>
                {
                    _cfg.humanBotSubtype = (HumanBotSubtype)(((int)_cfg.humanBotSubtype + d + 3) % 3);
                    SaveAndRefresh("");
                }, Accent);

            RowStepper(pr, 0.368f, 0.432f, "HUMAN BOT DIFFICULTY",
                () => SkirmishSetup.DifficultyNames[Mathf.Clamp(_cfg.humanBotDifficulty, 0, SkirmishSetup.DifficultyNames.Length - 1)],
                d =>
                {
                    int n = SkirmishSetup.DifficultyNames.Length;
                    _cfg.humanBotDifficulty = (_cfg.humanBotDifficulty + d + n) % n;
                    SaveAndRefresh("");
                }, Text);

            // LLM mode + difficulty split cleanly without overlap
            var llmLbl = Label(pr, "LLM MODE AND SKILL", 18f, Text);
            Anchor(llmLbl.rectTransform, 0.030f, 0.294f, 0.365f, 0.358f);
            Stepper(pr, 0.375f, 0.294f, 0.690f, 0.358f,
                () => _cfg.llmMode.ToString().ToUpperInvariant(),
                d =>
                {
                    int cur = Mathf.Clamp((int)_cfg.llmMode, 1, 4) - 1;
                    int nxt = (cur + d + 4) % 4;
                    _cfg.llmMode = (LlmIntegrationMode)(nxt + 1);
                    SaveAndRefresh("");
                }, Accent);
            Stepper(pr, 0.700f, 0.294f, 0.970f, 0.358f,
                () => SkirmishSetup.DifficultyNames[Mathf.Clamp(_cfg.llmDifficulty, 0, SkirmishSetup.DifficultyNames.Length - 1)],
                d =>
                {
                    int n = SkirmishSetup.DifficultyNames.Length;
                    _cfg.llmDifficulty = (_cfg.llmDifficulty + d + n) % n;
                    SaveAndRefresh("");
                }, Text);

            RowStepper(pr, 0.220f, 0.284f, "DUMB BOT DIFFICULTY",
                () => SkirmishSetup.DifficultyNames[Mathf.Clamp(_cfg.dumbBotDifficulty, 0, SkirmishSetup.DifficultyNames.Length - 1)],
                d =>
                {
                    int n = Mathf.Min(5, SkirmishSetup.DifficultyNames.Length);
                    _cfg.dumbBotDifficulty = (_cfg.dumbBotDifficulty + d + n) % n;
                    SaveAndRefresh("");
                }, Red);

            RowStepper(pr, 0.146f, 0.210f, "MAIN TRIAL DURATION",
                () => $"{_cfg.mainTrialSeconds:0} SEC / TRIAL",
                d =>
                {
                    _cfg.mainTrialSeconds = Mathf.Clamp(_cfg.mainTrialSeconds + d * 15f, 15f, 300f);
                    SaveAndRefresh("");
                }, Text);

            RowStepper(pr, 0.074f, 0.138f, "SPECTATOR CAMERA",
                () => CameraLockNames[Mathf.Clamp((int)_cfg.cameraLock, 0, CameraLockNames.Length - 1)],
                d =>
                {
                    _cfg.cameraLock = (TuringCameraLockMode)(((int)_cfg.cameraLock + d + 3) % 3);
                    SaveAndRefresh("");
                }, Text);

            var randBtn = IconBtn(pr, "adaptive", "ORDER: RANDOMIZED", 18f, () => { _cfg.randomizeMainOrder = !_cfg.randomizeMainOrder; SaveAndRefresh(""); }, ButtonBg, Accent);
            Anchor((RectTransform)randBtn.transform, 0.030f, 0.015f, 0.490f, 0.064f);
            var randLbl = randBtn.GetComponentInChildren<TMP_Text>();
            _refresh.Add(() =>
            {
                if (randLbl != null)
                {
                    randLbl.text = _cfg.randomizeMainOrder ? "ORDER: RANDOMIZED" : "ORDER: FIXED";
                    randLbl.color = _cfg.randomizeMainOrder ? Green : Dim;
                }
            });

            var blindBtn = IconBtn(pr, "spectate", "BLIND MODE: ON", 18f, () => { _cfg.blindHideIdentity = !_cfg.blindHideIdentity; SaveAndRefresh(""); }, ButtonBg, Accent);
            Anchor((RectTransform)blindBtn.transform, 0.505f, 0.015f, 0.970f, 0.064f);
            var blindLbl = blindBtn.GetComponentInChildren<TMP_Text>();
            _refresh.Add(() =>
            {
                if (blindLbl != null)
                {
                    blindLbl.text = _cfg.blindHideIdentity ? "BLIND MODE: ON" : "BLIND MODE: OFF";
                    blindLbl.color = _cfg.blindHideIdentity ? Accent : Dim;
                }
            });
        }

        private const string HowItWorks = "Clips of a person replay the recorded mouse. The bots play the same map with the same weapons.";

        /// <summary>Under the settings: where this session has to fall back to live bots, older recordings or shorter clips.</summary>
        private void RefreshNote()
        {
            if (_noteText == null || !_opened) return;
            string note = "";
            if (_logs.Count > 0)
            {
                if (_cfg.botTrials == TuringBotTrialSource.Recorded) _recs ??= TuringTestRunner.ScanBotRecordings(_cfg);
                note = TuringTestRunner.SetupNote(_cfg, _logs[Mathf.Clamp(_selectedLogIdx, 0, _logs.Count - 1)], _recs);
            }
            _noteText.text = note.Length > 0 ? note : HowItWorks;
            _noteText.color = note.Length > 0 ? Accent : Dim;
        }

        private int FallbackModeSlot()
        {
            for (int i = 0; i < FallbackModes.Length; i++)
                if ((int)FallbackModes[i] == _cfg.fallbackModeIndex) return i;
            return 0;
        }

        private int TotalMainTrials() =>
            _cfg.humanPlaybackTrials + _cfg.humanBotTrials + _cfg.llmBotTrials + _cfg.dumbBotTrials;

        private int TotalTrials() =>
            (_cfg.practiceEnabled ? 2 : 0) + Mathf.Max(0, TotalMainTrials());

        private void SaveAndRefresh(string toast)
        {
            _toastText = toast;
            TuringTestRunner.SaveDraft(_cfg);
            RefreshAll();
        }

        public void RefreshAll()
        {
            TuringTestRunner.SanitizeConfig(_cfg);
            for (int i = 0; i < _refresh.Count; i++) _refresh[i]?.Invoke();

            if (_logDetailsText != null)
            {
                if (_logs.Count == 0)
                {
                    _logDetailsText.text = "<color=#F56B5C>NO RECORDED MATCH OF A PERSON YET. PLAY ONE FIRST, OR A BOT TAKES THAT PLACE.</color>";
                }
                else
                {
                    var cur = _logs[Mathf.Clamp(_selectedLogIdx, 0, _logs.Count - 1)];
                    _logDetailsText.text =
                        $"<color=#5CCCF5>{cur.humanDisplayName}</color> · {cur.primaryWeaponName} / {cur.opticName} · " +
                        $"{cur.participantCount} actors · {cur.durationSeconds:0}s  <color=#8FA0B4>({_logs.Count} found)</color>";
                }
            }

            RefreshNote();

            int main = TotalMainTrials();
            int prac = _cfg.practiceEnabled ? 2 : 0;
            float totalSec = (_cfg.practiceEnabled ? _cfg.practiceHumanSeconds + _cfg.practiceDumbSeconds : 0f) + main * _cfg.mainTrialSeconds;
            string toast = string.IsNullOrEmpty(_toastText) ? "" : $"{_toastText}  ·  ";
            if (_footerSummary != null)
                _footerSummary.text = $"{toast}{prac} PRACTICE + {main} BLIND TRIALS  ·  ABOUT {totalSec / 60f:0.0} MIN  ·  [F8] ENDS A CLIP EARLY";

            if (_startBtn != null) _startBtn.interactable = TotalTrials() > 0;
        }

        private void OpenTuringLogsFolder()
        {
            try
            {
                string dir = TuringTestRunner.TuringLogsRoot.Replace('/', '\\');
                System.IO.Directory.CreateDirectory(dir);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
                _toastText = "OPENED LOGS FOLDER";
            }
            catch (Exception ex)
            {
                _toastText = "OPEN FAILED: " + ex.Message;
            }
            RefreshAll();
        }

        // ------------------------------------------------------------------ UI Helpers
        private void RowStepper(RectTransform parent, float y0, float y1, string label, Func<string> val, Action<int> step, Color valColor)
        {
            var l = Label(parent, label, 18f, Text);
            Anchor(l.rectTransform, 0.030f, y0, 0.440f, y1);
            Stepper(parent, 0.450f, y0, 0.970f, y1, val, step, valColor);
        }

        private void Stepper(RectTransform parent, float x0, float y0, float x1, float y1, Func<string> value, Action<int> step,
                             Color? valueColor = null, Func<string> icon = null)
        {
            var box = Img(parent, "Stepper", Chip);
            Anchor(box.rectTransform, x0, y0, x1, y1);
            var prev = IconBtn(box.rectTransform, "chev-left", "", 20f, () => step(-1), LR2UIPolish.ArrowFace, Text);
            Side((RectTransform)prev.transform, 0f);
            var next = IconBtn(box.rectTransform, "chev-right", "", 20f, () => step(1), LR2UIPolish.ArrowFace, Text);
            Side((RectTransform)next.transform, 1f);
            Color vc = valueColor ?? Text;
            Image ic = icon != null ? Icon(box.rectTransform, icon(), vc, 0f, 0.5f, 0f, 0.5f) : null;
            if (ic != null)
            {
                ic.rectTransform.anchoredPosition = new Vector2(ArrowWidth + 18f, 0f);
                ic.rectTransform.sizeDelta = new Vector2(22f, 22f);
            }
            var v = Label(box.rectTransform, value(), 18f, vc, true);
            v.enableAutoSizing = true;
            v.fontSizeMin = 16f;
            v.fontSizeMax = 18f;
            v.alignment = TextAlignmentOptions.Center;
            Stretch(v.rectTransform);
            v.rectTransform.offsetMin = new Vector2(ArrowWidth + (icon != null ? 34f : 4f), 0f);
            v.rectTransform.offsetMax = new Vector2(-ArrowWidth - 4f, 0f);
            _refresh.Add(() =>
            {
                if (v != null) Value(v, value());
                if (ic != null) { ic.sprite = LR2Icons.Get(icon()); ic.enabled = ic.sprite != null; }
            });
        }

        private const float ArrowWidth = 40f;

        /// <summary>An arrow of a stepper: the same width everywhere, so the word between has the room.</summary>
        private static void Side(RectTransform rt, float x)
        {
            rt.anchorMin = new Vector2(x, 0f);
            rt.anchorMax = new Vector2(x, 1f);
            rt.pivot = new Vector2(x, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(ArrowWidth, 0f);
        }

        /// <summary>Short values stand in the stencil font as on the other pages; a sentence does not fit in it and takes the narrow one.</summary>
        private void Value(TMP_Text v, string text)
        {
            v.text = text;
            if (_theme == null || _theme.headingFont == null || _theme.bodyFont == null) return;
            // about 0.75 of the letter size for each stencil letter
            bool narrow = text.Length * 13f > ((RectTransform)v.transform.parent).rect.width - 2f * ArrowWidth - 8f;
            var font = narrow ? _theme.bodyFont : _theme.headingFont;
            if (v.font == font) return;
            v.font = font;
            v.fontSizeMax = narrow ? 20f : 18f;
        }

        private Button IconBtn(Transform parent, string icon, string text, float size, Action onClick, Color bg, Color iconColor)
        {
            var img = Img(parent, "Btn_" + text, bg);
            var b = img.gameObject.AddComponent<Button>();
            LR2UIPolish.States(b, bg.r > 0.8f);
            LR2UIKit.Dress(img);
            b.gameObject.AddComponent<LR2FocusMark>();
            b.onClick.AddListener(() => onClick?.Invoke());

            var l = Label(img.rectTransform, text, size, Text, true);
            l.alignment = TextAlignmentOptions.Center;
            l.enableAutoSizing = true;
            l.fontSizeMin = 16f;
            l.fontSizeMax = size;
            Stretch(l.rectTransform);

            if (!string.IsNullOrEmpty(icon))
            {
                bool iconOnly = string.IsNullOrEmpty(text);
                var ic = Icon((RectTransform)b.transform, icon, iconColor, iconOnly ? 0.2f : 0.06f, 0.2f, iconOnly ? 0.8f : 0.06f, 0.8f);
                if (!iconOnly) LR2IconLabel.On(b, ic, l, size);
            }
            return b;
        }

        private Image Icon(RectTransform parent, string name, Color col, float x0, float y0, float x1, float y1)
        {
            var img = Img(parent, "Icon_" + name, col);
            img.sprite = LR2Icons.Get(name);
            img.preserveAspect = true;
            img.raycastTarget = false;
            img.enabled = img.sprite != null;
            Anchor(img.rectTransform, x0, y0, x1, y1);
            return img;
        }

        private void AddAccentTopBar(RectTransform panel, Color col)
        {
            var top = Img(panel, "TopAccent", col);
            top.raycastTarget = false;
            Anchor(top.rectTransform, 0f, 0.994f, 1f, 1f);
            var bot = Img(panel, "BottomLine", new Color(1f, 1f, 1f, 0.08f));
            bot.raycastTarget = false;
            Anchor(bot.rectTransform, 0f, 0f, 1f, 0.002f);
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
            t.overflowMode = heading ? TextOverflowModes.Overflow : TextOverflowModes.Ellipsis; // the stencil font's lines are taller than its letters: cut, nothing is left
            t.alignment = TextAlignmentOptions.MidlineLeft;
            return t;
        }

        private static Image Img(Transform parent, string name, Color col)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var i = go.GetComponent<Image>();
            i.color = col;
            return i;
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
