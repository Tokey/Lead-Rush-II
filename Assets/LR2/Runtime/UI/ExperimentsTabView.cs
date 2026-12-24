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
    /// B153: Super-customizable N-match Experimental Session Designer tab inside the lobby
    /// (hosts AI vs AI spectator tests, mixed Player vs Dumb/Human/LLM/Fitted blocks, blind Turing mode,
    /// randomized order, JSON preset save/load, and post-match believability rating).
    /// </summary>
    public class ExperimentsTabView : MonoBehaviour
    {
        public Action OnBack;
        public Action<ExperimentSessionConfig> OnStartExperiment;
        public Action<GameModeType> OnModeChanged;

        private UITheme _theme;
        private ExperimentSessionConfig _cfg;
        private int _selectedMatch;
        private int _templateIdx;
        private string _toastText = "";

        private RectTransform _queueContent;
        private ScrollRect _queueScroll;
        private RectTransform _rosterContent;
        private ScrollRect _rosterScroll;
        private TMP_Text _queueTitle, _rosterTitle, _footerSummary;
        private readonly List<Action> _refresh = new List<Action>();
        private bool _rebuilding;

        private Color Accent => _theme != null ? _theme.accent : new Color(1f, 0.71f, 0.28f);
        private Color Text => _theme != null ? _theme.text : new Color(1f, 1f, 1f, 0.92f);
        private Color Dim => _theme != null ? _theme.textDim : new Color(1f, 1f, 1f, 0.55f);
        private static readonly Color Panel = new Color(0.028f, 0.034f, 0.042f, 0.94f);
        private static readonly Color ButtonBg = LR2UIPolish.ButtonFace;
        private static readonly Color RowColor = new Color(0.062f, 0.070f, 0.082f, 0.72f);
        private static readonly Color SelColor = new Color(0.30f, 0.20f, 0.07f, 0.92f);
        private static readonly Color Chip = new Color(0.008f, 0.01f, 0.013f, 0.72f);
        private static readonly string[] ArchShort = { "HUMAN", "DUMB", "LLM" };
        private static readonly Color[] ArchColors =
        {
            new Color(0.45f, 0.76f, 1.0f),
            new Color(0.96f, 0.42f, 0.36f),
            new Color(0.75f, 0.56f, 1.0f)
        };
        private static readonly Color[] SubtypeColors =
        {
            new Color(0.55f, 0.78f, 0.98f),
            new Color(0.28f, 0.92f, 0.68f),
            new Color(1.00f, 0.76f, 0.28f)
        };
        private static readonly string[] LlmDepthNames = { "OFF", "COMMANDER", "MICRO", "PILOT", "PERSON" };
        private static readonly int[] HzChoices = { 0, 60, 30, 20 };

        public static ExperimentsTabView Create(Transform parent)
        {
            var go = new GameObject("ExperimentsTabView", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<ExperimentsTabView>();
            view.Build();
            return view;
        }

        private void Build()
        {
            _theme = Resources.Load<UITheme>("LR2/UITheme");
            _cfg = ExperimentSessionRunner.LoadDraft();
            if (_cfg.matches.Count == 0) _cfg = ExperimentSessionRunner.BuildTemplate(0);
            _selectedMatch = Mathf.Clamp(_selectedMatch, 0, _cfg.matches.Count - 1);

            var root = (RectTransform)transform;
            Anchor(root, 0f, 0f, 1f, 1f);

            BuildTopToolbar(root);
            BuildQueueColumn(root);
            BuildMatchConfigColumn(root);

            var back = IconBtn(root, "back", "BACK", 24, () => OnBack?.Invoke(), ButtonBg, Text);
            Anchor((RectTransform)back.transform, 0.135f, 0.035f, 0.220f, 0.1f);
            var openLogs = IconBtn(root, "rules", "OPEN LOGS", 18, OpenLogsFolder, ButtonBg, Accent);
            Anchor((RectTransform)openLogs.transform, 0.228f, 0.035f, 0.345f, 0.1f);
            var start = IconBtn(root, "flask", "START EXPERIMENT", 28, () =>
            {
                if (_cfg.matches.Count == 0) return;
                ExperimentSessionRunner.SaveDraft(_cfg);
                OnStartExperiment?.Invoke(_cfg);
            }, new Color(Accent.r, Accent.g, Accent.b, 0.92f), new Color(0.05f, 0.05f, 0.05f));
            Anchor((RectTransform)start.transform, 0.65f, 0.03f, 0.865f, 0.105f);
            start.GetComponentInChildren<TMP_Text>().color = new Color(0.05f, 0.05f, 0.05f);

            _footerSummary = Label(root, "", 18, new Color(1f, 1f, 1f, 0.9f));
            LR2UIPolish.OnScene(_footerSummary);
            _footerSummary.alignment = TextAlignmentOptions.MidlineRight;
            _footerSummary.enableAutoSizing = true; _footerSummary.fontSizeMin = 12f; _footerSummary.fontSizeMax = 18f;
            Anchor(_footerSummary.rectTransform, 0.352f, 0.032f, 0.64f, 0.102f);

            RebuildAll();
        }

        private void OpenLogsFolder()
        {
            try
            {
                string dir = ExperimentPaths.CategoryLogsRoot(ExperimentLogCategory.Experiments).Replace('/', '\\');
                System.IO.Directory.CreateDirectory(dir);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
                _toastText = $"LOGS: {dir}";
            }
            catch (Exception ex)
            {
                _toastText = "OPEN FAILED: " + ex.Message;
            }
            RefreshStatic();
            RebuildAll();
        }

        private void BuildTopToolbar(RectTransform root)
        {
            var bar = Img(root, "ExpToolbar", Panel);
            Anchor(bar.rectTransform, 0.135f, 0.772f, 0.865f, 0.848f);
            AddAccentTopBar(bar.rectTransform, Accent);
            var br = bar.rectTransform;

            Stepper(br, 0.01f, 0.16f, 0.34f, 0.84f, () => ExperimentSessionRunner.TemplateNames[_templateIdx], d =>
            {
                _templateIdx = (_templateIdx + d + ExperimentSessionRunner.TemplateNames.Length) % ExperimentSessionRunner.TemplateNames.Length;
                RefreshStatic();
            }, Accent, () => "flask");

            var apply = IconBtn(br, "play", "LOAD", 18, () =>
            {
                _cfg = ExperimentSessionRunner.BuildTemplate(_templateIdx);
                _selectedMatch = 0;
                _toastText = "LOADED TEMPLATE";
                SaveAndRebuild();
            }, ButtonBg, Accent);
            Anchor((RectTransform)apply.transform, 0.348f, 0.16f, 0.455f, 0.84f);

            var saveBtn = IconBtn(br, "copy", "SAVE JSON", 17, () =>
            {
                string p = ExperimentSessionRunner.SavePresetFile(_cfg);
                _toastText = string.IsNullOrEmpty(p) ? "SAVE FAILED" : "SAVED PRESET JSON";
                RefreshStatic();
            }, ButtonBg, Text);
            Anchor((RectTransform)saveBtn.transform, 0.463f, 0.16f, 0.568f, 0.84f);

            var loadBtn = IconBtn(br, "rules", "LOAD JSON", 17, () =>
            {
                var loaded = ExperimentSessionRunner.LoadLatestPresetFile(out _);
                if (loaded != null && loaded.matches != null && loaded.matches.Count > 0)
                {
                    _cfg = loaded;
                    _selectedMatch = 0;
                    _toastText = "LOADED SAVED JSON";
                    SaveAndRebuild();
                }
                else
                {
                    _toastText = "NO SAVED JSON FOUND";
                    RefreshStatic();
                }
            }, ButtonBg, Text);
            Anchor((RectTransform)loadBtn.transform, 0.574f, 0.16f, 0.678f, 0.84f);

            Stepper(br, 0.686f, 0.16f, 0.788f, 0.84f, () => _cfg.blindCondition ? "BLIND ON" : "BLIND OFF", d =>
            {
                _cfg.blindCondition = !_cfg.blindCondition; SaveAndRebuild();
            }, _cfg.blindCondition ? new Color(0.75f, 0.56f, 1f) : Dim);

            Stepper(br, 0.794f, 0.16f, 0.896f, 0.84f, () => _cfg.randomizeOrder ? "SHUFFLE" : "IN ORDER", d =>
            {
                _cfg.randomizeOrder = !_cfg.randomizeOrder; SaveAndRebuild();
            }, Text);

            Stepper(br, 0.902f, 0.16f, 0.992f, 0.84f, () => _cfg.telemetryHz <= 0 ? "1:1 FPS" : $"{_cfg.telemetryHz} HZ", d =>
            {
                int i = Mathf.Max(0, Array.IndexOf(HzChoices, _cfg.telemetryHz));
                _cfg.telemetryHz = HzChoices[(i + d + HzChoices.Length) % HzChoices.Length];
                SaveAndRebuild();
            }, new Color(0.36f, 0.88f, 0.56f));
        }

        private void BuildQueueColumn(RectTransform root)
        {
            var panel = Img(root, "QueuePanel", Panel);
            Anchor(panel.rectTransform, 0.135f, 0.122f, 0.455f, 0.762f);
            AddAccentTopBar(panel.rectTransform, Accent);
            var pr = panel.rectTransform;

            Icon(pr, "rules", Accent, 0.03f, 0.918f, 0.085f, 0.982f);
            _queueTitle = Label(pr, "MATCH QUEUE", 23, Text, true);
            Anchor(_queueTitle.rectTransform, 0.1f, 0.915f, 0.43f, 0.985f);
            _queueTitle.enableAutoSizing = true; _queueTitle.fontSizeMin = 16f; _queueTitle.fontSizeMax = 23f;      // room for two digits

            // the world of the bot benches: no big event, no dust that hides soldiers, no ray tracing
            var worldTog = Btn(pr, "", 14, () => { _cfg.plainWorld = !_cfg.plainWorld; SaveAndRebuild(); }, Chip);
            Anchor((RectTransform)worldTog.transform, 0.435f, 0.92f, 0.68f, 0.98f);
            var wtLbl = worldTog.GetComponentInChildren<TMP_Text>();
            _refresh.Add(() => { if (wtLbl != null) { wtLbl.text = _cfg.plainWorld ? "PLAIN WORLD" : "FULL WORLD"; wtLbl.color = _cfg.plainWorld ? Accent : Dim; } });

            var rateTog = Btn(pr, "", 14, () => { _cfg.promptHumanRating = !_cfg.promptHumanRating; SaveAndRebuild(); }, Chip);
            Anchor((RectTransform)rateTog.transform, 0.69f, 0.92f, 0.975f, 0.98f);
            var rtLbl = rateTog.GetComponentInChildren<TMP_Text>();
            _refresh.Add(() => { if (rtLbl != null) { rtLbl.text = _cfg.promptHumanRating ? "RATE: ASK" : "RATE: OFF"; rtLbl.color = _cfg.promptHumanRating ? Accent : Dim; } });

            var view = Rect(pr, "QueueViewport");
            var vr = view.rectTransform();
            Anchor(vr, 0.02f, 0.115f, 0.975f, 0.905f);
            view.AddComponent<RectMask2D>();
            var content = Rect(vr, "Content");
            _queueContent = content.rectTransform();
            _queueContent.anchorMin = new Vector2(0f, 1f); _queueContent.anchorMax = new Vector2(1f, 1f); _queueContent.pivot = new Vector2(0.5f, 1f);
            _queueContent.offsetMin = _queueContent.offsetMax = Vector2.zero;
            var vl = content.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 6f; vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false;
            vl.padding = new RectOffset(4, 8, 4, 4);
            content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _queueScroll = panel.gameObject.AddComponent<ScrollRect>();
            _queueScroll.viewport = vr; _queueScroll.content = _queueContent; _queueScroll.horizontal = false;
            _queueScroll.movementType = ScrollRect.MovementType.Clamped; _queueScroll.scrollSensitivity = 36f;

            var add1 = IconBtn(pr, "plus", "ADD MATCH", 16, () =>
            {
                var baseSpec = CurrentMatch() != null ? CurrentMatch().Clone() : ExperimentSessionRunner.BuildTemplate(3).matches[0];
                baseSpec.label = $"MATCH {_cfg.matches.Count + 1:00}";
                _cfg.matches.Add(baseSpec);
                _selectedMatch = _cfg.matches.Count - 1;
                SaveAndRebuild();
            }, ButtonBg, Accent);
            Anchor((RectTransform)add1.transform, 0.02f, 0.02f, 0.30f, 0.098f);

            var add4H = IconBtn(pr, "player", "4 HUMAN", 16, () => AppendBatchMatches(BotArchetype.HumanFitted, LlmIntegrationMode.Off, 4), ButtonBg, ArchColors[0]);
            Anchor((RectTransform)add4H.transform, 0.31f, 0.02f, 0.56f, 0.098f);

            var add4L = IconBtn(pr, "brain", "4 LLM", 16, () => AppendBatchMatches(BotArchetype.LlmEnhanced, LlmIntegrationMode.Person, 4), ButtonBg, ArchColors[2]);
            Anchor((RectTransform)add4L.transform, 0.57f, 0.02f, 0.80f, 0.098f);

            var clr = IconBtn(pr, "trash", "", 15, () =>
            {
                _cfg.matches.Clear();
                var m = ExperimentSessionRunner.MakeMatch("MATCH 01", false, GameModeType.Duel, 0, 10, 180f, LlmIntegrationMode.Off);
                m.bots.Add(new ExperimentBotSlot { archetype = BotArchetype.HumanFitted, humanSubtype = HumanBotSubtype.TokeyFit, difficulty = 1, team = TeamId.None });
                _cfg.matches.Add(m);
                _selectedMatch = 0;
                // a cleared queue is an ordinary one again: the recording template sets both
                _cfg.plainWorld = _cfg.blindCondition = false;
                SaveAndRebuild();
            }, ButtonBg, new Color(1f, 0.45f, 0.4f));
            Anchor((RectTransform)clr.transform, 0.815f, 0.02f, 0.98f, 0.098f);
        }

        private void AppendBatchMatches(BotArchetype arch, LlmIntegrationMode llmMode, int count)
        {
            string tag = arch == BotArchetype.HumanFitted ? "TOKEY" : ArchShort[Mathf.Clamp((int)arch, 0, ArchShort.Length - 1)];
            int combatMaps = Mathf.Min(4, LR2Session.MapScenes.Length);
            for (int i = 0; i < count; i++)
            {
                var m = ExperimentSessionRunner.MakeMatch($"{tag} #{i + 1}", false, GameModeType.TeamDeathmatch, i % combatMaps, 15, 180f, llmMode);
                m.bots.Add(new ExperimentBotSlot { archetype = arch, humanSubtype = HumanBotSubtype.TokeyFit, difficulty = 1, team = TeamId.Alpha });
                m.bots.Add(new ExperimentBotSlot { archetype = arch, humanSubtype = HumanBotSubtype.TokeyFit, difficulty = 1, team = TeamId.Bravo });
                m.bots.Add(new ExperimentBotSlot { archetype = arch, humanSubtype = HumanBotSubtype.TokeyFit, difficulty = 1, team = TeamId.Bravo });
                _cfg.matches.Add(m);
            }
            _selectedMatch = _cfg.matches.Count - 1;
            SaveAndRebuild();
        }

        private void BuildMatchConfigColumn(RectTransform root)
        {
            var panel = Img(root, "MatchConfigPanel", Panel);
            Anchor(panel.rectTransform, 0.465f, 0.122f, 0.865f, 0.762f);
            AddAccentTopBar(panel.rectTransform, Accent);
            var pr = panel.rectTransform;

            Icon(pr, "mode", Accent, 0.025f, 0.918f, 0.07f, 0.982f);
            _rosterTitle = Label(pr, "MATCH CONFIG", 22, Text, true);
            Anchor(_rosterTitle.rectTransform, 0.08f, 0.915f, 0.56f, 0.985f);

            // Experiments can still run either with the player or in Spectate mode.
            Stepper(pr, 0.57f, 0.92f, 0.975f, 0.98f,
                () => CurrentMatch() != null && CurrentMatch().aiVsAi ? "SPECTATE" : "YOU PLAY",
                d =>
                {
                    var m = CurrentMatch(); if (m == null) return;
                    m.aiVsAi = !m.aiVsAi;
                    if (m.aiVsAi && m.bots.Count < 2)
                    {
                        m.bots.Add(new ExperimentBotSlot { archetype = BotArchetype.HumanFitted, humanSubtype = HumanBotSubtype.TokeyFit, difficulty = 1, team = TeamId.Alpha });
                        m.bots.Add(new ExperimentBotSlot { archetype = BotArchetype.DumbRobotic, difficulty = 1, team = TeamId.Bravo });
                    }
                    SaveAndRebuild();
                }, new Color(0.75f, 0.56f, 1f), () => CurrentMatch() != null && CurrentMatch().aiVsAi ? "spectate" : "player");

            // 2-column compact stepper rows (4 rows, y: 0.545..0.900)
            void Cell(float x0, float y0, float x1, float y1, string lbl, Func<string> val, Action<int> step, Func<string> icon = null)
            {
                var t = Label(pr, lbl, 18, new Color(1f, 1f, 1f, 0.8f));
                Anchor(t.rectTransform, x0, y1 - 0.037f, x1, y1);
                Stepper(pr, x0, y0, x1, y1 - 0.037f, val, step, Text, icon);
            }

            Cell(0.025f, 0.815f, 0.485f, 0.900f, "MODE", () =>
            {
                var m = CurrentMatch(); if (m == null) return "-";
                int i = Mathf.Max(0, Array.IndexOf(SkirmishSetup.Modes, m.mode));
                return SkirmishSetup.ModeNames[i];
            }, d =>
            {
                var m = CurrentMatch(); if (m == null) return;
                int i = (Mathf.Max(0, Array.IndexOf(SkirmishSetup.Modes, m.mode)) + d + SkirmishSetup.Modes.Length) % SkirmishSetup.Modes.Length;
                m.mode = SkirmishSetup.Modes[i];
                int aimIdx = Array.IndexOf(LR2Session.MapScenes, "LR2_AimLab");
                if (m.mode == GameModeType.AimLab)
                {
                    if (aimIdx >= 0) m.mapIndex = aimIdx;
                    m.spawnOrbs = true;
                }
                else if (aimIdx >= 0 && m.mapIndex == aimIdx)
                {
                    m.mapIndex = 0;
                }
                OnModeChanged?.Invoke(m.mode);
                SaveAndRebuild();
            });

            Cell(0.51f, 0.815f, 0.975f, 0.900f, "MAP", () =>
            {
                var m = CurrentMatch(); if (m == null) return "-";
                return LR2Session.MapDisplayNames[Mathf.Clamp(m.mapIndex, 0, LR2Session.MapDisplayNames.Length - 1)].Split('-')[0].Trim();
            }, d =>
            {
                var m = CurrentMatch(); if (m == null) return;
                int aimIdx = Array.IndexOf(LR2Session.MapScenes, "LR2_AimLab");
                if (m.mode == GameModeType.AimLab)
                {
                    if (aimIdx >= 0 && m.mapIndex != aimIdx)
                    {
                        m.mapIndex = aimIdx;
                        SaveAndRebuild();
                    }
                    return;
                }
                int n = LR2Session.MapScenes.Length;
                int next = m.mapIndex;
                do next = (next + d + n) % n; while (next == aimIdx && n > 1);
                m.mapIndex = next;
                SaveAndRebuild();
            }, () => "map");

            Cell(0.025f, 0.725f, 0.485f, 0.810f, "LLM INTEGRATION DEPTH", () =>
            {
                var m = CurrentMatch(); if (m == null) return "OFF";
                return LlmDepthNames[Mathf.Clamp((int)m.llmMode, 0, LlmDepthNames.Length - 1)];
            }, d =>
            {
                var m = CurrentMatch(); if (m == null) return;
                m.llmMode = (LlmIntegrationMode)(((int)m.llmMode + d + LlmDepthNames.Length) % LlmDepthNames.Length);
                SaveAndRebuild();
            }, () => "brain");

            Cell(0.51f, 0.725f, 0.975f, 0.810f, "SCORE LIMIT", () =>
            {
                var m = CurrentMatch(); if (m == null) return "-";
                return $"{m.scoreLimit} KILLS";
            }, d =>
            {
                var m = CurrentMatch(); if (m == null) return;
                m.scoreLimit = Mathf.Clamp(m.scoreLimit + d * 5, 5, 100);
                SaveAndRebuild();
            }, () => "score");

            Cell(0.025f, 0.635f, 0.335f, 0.720f, "YOUR WEAPON", () =>
            {
                var m = CurrentMatch(); if (m == null) return "-";
                return LR2Session.PrimaryWeaponNames[Mathf.Clamp(m.playerWeapon, 0, LR2Session.PrimaryWeaponNames.Length - 1)];
            }, d =>
            {
                var m = CurrentMatch(); if (m == null) return;
                int n = LR2Session.PrimaryWeaponNames.Length;
                m.playerWeapon = (m.playerWeapon + d + n) % n;
                SaveAndRebuild();
            });

            Cell(0.345f, 0.635f, 0.655f, 0.720f, "YOUR SCOPE", () =>
            {
                var m = CurrentMatch(); if (m == null) return "-";
                return LR2Session.ScopeNames[Mathf.Clamp(m.playerScope, 0, LR2Session.ScopeNames.Length - 1)];
            }, d =>
            {
                var m = CurrentMatch(); if (m == null) return;
                int n = LR2Session.ScopeNames.Length;
                m.playerScope = (m.playerScope + d + n) % n;
                SaveAndRebuild();
            });

            // -1: the choice of the lobby
            Cell(0.665f, 0.635f, 0.975f, 0.720f, "YOUR MUZZLE", () =>
            {
                var m = CurrentMatch(); if (m == null) return "-";
                return LR2Session.MuzzleNames[Mathf.Clamp(m.playerMuzzle >= 0 ? m.playerMuzzle : LR2Session.SelectedMuzzle, 0, LR2Session.MuzzleNames.Length - 1)];
            }, d =>
            {
                var m = CurrentMatch(); if (m == null) return;
                int n = LR2Session.MuzzleNames.Length;
                m.playerMuzzle = ((m.playerMuzzle >= 0 ? m.playerMuzzle : LR2Session.SelectedMuzzle) + d + n) % n;
                SaveAndRebuild();
            });

            Cell(0.025f, 0.545f, 0.485f, 0.630f, "RESPAWN DELAY", () =>
            {
                var m = CurrentMatch(); if (m == null) return "-";
                return $"{m.respawnDelay:0.0} S";
            }, d =>
            {
                var m = CurrentMatch(); if (m == null) return;
                m.respawnDelay = Mathf.Clamp(m.respawnDelay + d * 0.5f, 0.5f, 15f);
                SaveAndRebuild();
            }, () => "respawn");

            Cell(0.51f, 0.545f, 0.975f, 0.630f, "TIME LIMIT", () =>
            {
                var m = CurrentMatch(); if (m == null) return "-";
                return $"{Mathf.RoundToInt(m.timeLimitSeconds / 60f)} MIN";
            }, d =>
            {
                var m = CurrentMatch(); if (m == null) return;
                m.timeLimitSeconds = Mathf.Clamp(m.timeLimitSeconds + d * 60f, 60f, 900f);
                SaveAndRebuild();
            }, () => "clock");

            // Bot roster bar inside match
            var rHead = Label(pr, "BOTS IN THIS MATCH", 17, Text);
            Anchor(rHead.rectTransform, 0.025f, 0.492f, 0.56f, 0.536f);

            Stepper(pr, 0.57f, 0.492f, 0.77f, 0.536f, () => "ALL TYPE", d =>
            {
                var m = CurrentMatch(); if (m == null || m.bots.Count == 0) return;
                int cur = m.bots[0].TopTypeIndex;
                int next = (cur + d + ArchShort.Length) % ArchShort.Length;
                foreach (var b in m.bots) b.SetTopType(next);
                if (next == 2 && m.llmMode == LlmIntegrationMode.Off)
                    m.llmMode = LlmIntegrationMode.Person;
                SaveAndRebuild();
            }, Accent);

            Stepper(pr, 0.78f, 0.492f, 0.975f, 0.536f, () => "ALL SKILL", d =>
            {
                var m = CurrentMatch(); if (m == null || m.bots.Count == 0) return;
                int diffCount = SkirmishSetup.DifficultyNames.Length;
                int next = (m.bots[0].difficulty + d + diffCount) % diffCount;
                foreach (var b in m.bots) b.difficulty = next;
                SaveAndRebuild();
            }, Text);

            var rView = Rect(pr, "RosterViewport");
            var rvr = rView.rectTransform();
            Anchor(rvr, 0.02f, 0.115f, 0.975f, 0.486f);
            rView.AddComponent<RectMask2D>();
            var rCont = Rect(rvr, "Content");
            _rosterContent = rCont.rectTransform();
            _rosterContent.anchorMin = new Vector2(0f, 1f); _rosterContent.anchorMax = new Vector2(1f, 1f); _rosterContent.pivot = new Vector2(0.5f, 1f);
            _rosterContent.offsetMin = _rosterContent.offsetMax = Vector2.zero;
            var rvl = rCont.AddComponent<VerticalLayoutGroup>();
            rvl.spacing = 4f; rvl.childControlHeight = true; rvl.childControlWidth = true; rvl.childForceExpandHeight = false;
            rvl.padding = new RectOffset(4, 8, 4, 4);
            rCont.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _rosterScroll = panel.gameObject.AddComponent<ScrollRect>();
            _rosterScroll.viewport = rvr; _rosterScroll.content = _rosterContent; _rosterScroll.horizontal = false;
            _rosterScroll.movementType = ScrollRect.MovementType.Clamped; _rosterScroll.scrollSensitivity = 36f;

            var addBot = IconBtn(pr, "plus", "ADD BOT", 17, () =>
            {
                var m = CurrentMatch(); if (m == null || m.bots.Count >= SkirmishSetup.MaxBots) return;
                bool tMode = m.mode != GameModeType.FreeForAll && m.mode != GameModeType.Duel && m.mode != GameModeType.AimLab;
                m.bots.Add(new ExperimentBotSlot { archetype = BotArchetype.HumanFitted, humanSubtype = HumanBotSubtype.TokeyFit, difficulty = 1, team = tMode ? TeamId.Bravo : TeamId.None });
                SaveAndRebuild();
            }, ButtonBg, Accent);
            Anchor((RectTransform)addBot.transform, 0.025f, 0.02f, 0.28f, 0.098f);

            var bal = IconBtn(pr, "balance", "BALANCE", 17, () =>
            {
                var m = CurrentMatch(); if (m == null) return;
                for (int i = 0; i < m.bots.Count; i++) m.bots[i].team = (i % 2 == 0) ? TeamId.Bravo : TeamId.Alpha;
                SaveAndRebuild();
            }, ButtonBg, Text);
            Anchor((RectTransform)bal.transform, 0.295f, 0.02f, 0.58f, 0.098f);

            var copyAll = IconBtn(pr, "copy", "COPY SETUP TO ALL", 16, () =>
            {
                var cur = CurrentMatch(); if (cur == null) return;
                foreach (var m in _cfg.matches)
                {
                    if (m == cur) continue;
                    m.aiVsAi = cur.aiVsAi; m.mode = cur.mode; m.mapIndex = cur.mapIndex; m.scoreLimit = cur.scoreLimit;
                    m.timeLimitSeconds = cur.timeLimitSeconds; m.respawnDelay = cur.respawnDelay; m.llmMode = cur.llmMode;
                    m.playerWeapon = cur.playerWeapon; m.playerScope = cur.playerScope; m.playerMuzzle = cur.playerMuzzle;
                }
                _toastText = "SETTINGS COPIED TO ALL MATCHES";
                SaveAndRebuild();
            }, ButtonBg, Accent);
            Anchor((RectTransform)copyAll.transform, 0.595f, 0.02f, 0.975f, 0.098f);
        }

        private ExperimentMatchSpec CurrentMatch() =>
            _cfg != null && _cfg.matches != null && _selectedMatch >= 0 && _selectedMatch < _cfg.matches.Count
                ? _cfg.matches[_selectedMatch] : null;

        private void SaveAndRebuild()
        {
            ExperimentSessionRunner.SaveDraft(_cfg);
            RebuildAll();
        }

        private void RefreshStatic()
        {
            foreach (var r in _refresh) r();
        }

        private void RebuildAll()
        {
            _rebuilding = true;
            _selectedMatch = Mathf.Clamp(_selectedMatch, 0, Mathf.Max(0, _cfg.matches.Count - 1));
            RebuildQueueRows();
            RebuildRosterRows();
            _rebuilding = false;
            RefreshStatic();

            var cur = CurrentMatch();
            _queueTitle.text = $"MATCH QUEUE  <color=#{Hex(Accent)}>{_cfg.matches.Count}</color>";
            _rosterTitle.text = cur != null ? $"MATCH {_selectedMatch + 1:00}  ·  {cur.label}" : "MATCH CONFIG";

            int nH = 0, nD = 0, nL = 0;
            foreach (var m in _cfg.matches)
                foreach (var b in m.bots)
                {
                    if (b.archetype == BotArchetype.DumbRobotic) nD++;
                    else if (b.archetype == BotArchetype.LlmEnhanced) nL++;
                    else nH++;
                }
            string status = !string.IsNullOrEmpty(_toastText) ? $"{_toastText}  ·  " : "";
            string rateText = _cfg.telemetryHz <= 0 ? "1:1 FPS CSV" : $"{_cfg.telemetryHz} HZ CSV";
            string world = _cfg.plainWorld ? "PLAIN WORLD · " : "";
            _footerSummary.text = $"{status}{world}{_cfg.matches.Count} MATCHES ({nH} HUMAN, {nD} DUMB, {nL} LLM BOT SLOTS) · {(_cfg.blindCondition ? "BLIND" : "TAGGED")} · {rateText}";
        }

        private void RebuildQueueRows()
        {
            for (int i = _queueContent.childCount - 1; i >= 0; i--)
            {
                var g = _queueContent.GetChild(i).gameObject; g.SetActive(false); Destroy(g);
            }
            for (int i = 0; i < _cfg.matches.Count; i++)
            {
                int idx = i;
                var m = _cfg.matches[i];
                bool sel = i == _selectedMatch;
                var row = Img(_queueContent, "MRow", sel ? SelColor : RowColor);
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = 62f;
                var b = row.gameObject.AddComponent<Button>();
                b.onClick.AddListener(() => { _selectedMatch = idx; _toastText = ""; RebuildAll(); });
                LR2UIPolish.States(b, false);
                row.gameObject.AddComponent<LR2FocusMark>();

                var rr = row.rectTransform;
                var num = Label(rr, $"{i + 1:00}", 21, sel ? Accent : Dim, true);
                Anchor(num.rectTransform, 0.03f, 0f, 0.13f, 1f);

                string who = m.aiVsAi ? "AIvAI" : "PLAY";
                string mapShort = LR2Session.MapScenes[Mathf.Clamp(m.mapIndex, 0, LR2Session.MapScenes.Length - 1)].Replace("LR2_", "");
                string archHint = m.bots.Count > 0 ? ArchShort[m.bots[0].TopTypeIndex] : "-";
                var title = Label(rr, $"{m.label}\n<color=#{Hex(Dim)}><size=92%>{who} · {m.bots.Count} {archHint} · {mapShort}</size></color>", 18, Text);
                title.textWrappingMode = TextWrappingModes.Normal;
                Anchor(title.rectTransform, 0.14f, 0.05f, 0.67f, 0.95f);

                var dup = IconBtn(rr, "copy", "", 14, () =>
                {
                    var clone = m.Clone(); clone.label += " COPY";
                    _cfg.matches.Insert(idx + 1, clone); _selectedMatch = idx + 1; SaveAndRebuild();
                }, Chip, Accent);
                Anchor((RectTransform)dup.transform, 0.68f, 0.16f, 0.775f, 0.84f);

                var up = IconBtn(rr, "chev-left", "", 16, () =>
                {
                    if (idx <= 0) return;
                    (_cfg.matches[idx - 1], _cfg.matches[idx]) = (_cfg.matches[idx], _cfg.matches[idx - 1]);
                    _selectedMatch = idx - 1; SaveAndRebuild();
                }, Chip, Text);
                up.transform.GetChild(1).localEulerAngles = new Vector3(0f, 0f, -90f); // the left chevron turned: up
                Anchor((RectTransform)up.transform, 0.785f, 0.16f, 0.875f, 0.84f);

                var del = IconBtn(rr, "trash", "", 14, () =>
                {
                    if (_cfg.matches.Count <= 1) return;
                    _cfg.matches.RemoveAt(idx);
                    _selectedMatch = Mathf.Clamp(_selectedMatch, 0, _cfg.matches.Count - 1);
                    SaveAndRebuild();
                }, LR2UIPolish.DangerFace, new Color(1f, 0.5f, 0.45f));
                Anchor((RectTransform)del.transform, 0.885f, 0.16f, 0.98f, 0.84f);
            }
        }

        private void RebuildRosterRows()
        {
            for (int i = _rosterContent.childCount - 1; i >= 0; i--)
            {
                var g = _rosterContent.GetChild(i).gameObject; g.SetActive(false); Destroy(g);
            }
            var m = CurrentMatch();
            if (m == null) return;
            bool teamsMatter = m.mode != GameModeType.FreeForAll && m.mode != GameModeType.Duel && m.mode != GameModeType.AimLab;

            for (int i = 0; i < m.bots.Count; i++)
            {
                var bot = m.bots[i];
                var row = Img(_rosterContent, "BRow", RowColor);
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = 64f;
                var rr = row.rectTransform;

                var idxLbl = Label(rr, $"{i + 1:00}", 17, Dim, true);
                Anchor(idxLbl.rectTransform, 0.02f, 0f, 0.10f, 1f);

                int ai = bot.TopTypeIndex;
                if (ai == 0)
                {
                    Stepper(rr, 0.105f, 0.52f, 0.40f, 0.93f, () => ArchShort[ai], d =>
                    {
                        int next = (ai + d + ArchShort.Length) % ArchShort.Length;
                        bot.SetTopType(next);
                        if (next == 2 && m.llmMode == LlmIntegrationMode.Off)
                            m.llmMode = LlmIntegrationMode.Person;
                        SaveAndRebuild();
                    }, ArchColors[ai]);
                    int st = Mathf.Clamp((int)bot.humanSubtype, 0, SkirmishSetup.HumanSubtypeNames.Length - 1);
                    Stepper(rr, 0.105f, 0.07f, 0.40f, 0.47f, () => SkirmishSetup.HumanSubtypeNames[st], d =>
                    {
                        int next = (st + d + SkirmishSetup.HumanSubtypeNames.Length) % SkirmishSetup.HumanSubtypeNames.Length;
                        bot.humanSubtype = (HumanBotSubtype)next;
                        bot.archetype = bot.ResolvedArchetype;
                        SaveAndRebuild();
                    }, SubtypeColors[st]);
                }
                else
                {
                    Stepper(rr, 0.105f, 0.12f, 0.40f, 0.88f, () => ArchShort[ai], d =>
                    {
                        int next = (ai + d + ArchShort.Length) % ArchShort.Length;
                        bot.SetTopType(next);
                        if (next == 2 && m.llmMode == LlmIntegrationMode.Off)
                            m.llmMode = LlmIntegrationMode.Person;
                        SaveAndRebuild();
                    }, ArchColors[ai]);
                }

                int diffCount = SkirmishSetup.DifficultyNames.Length;
                Stepper(rr, 0.41f, 0.12f, 0.695f, 0.88f, () => SkirmishSetup.DifficultyNames[Mathf.Clamp(bot.difficulty, 0, diffCount - 1)], d =>
                {
                    bot.difficulty = (bot.difficulty + d + diffCount) % diffCount; SaveAndRebuild();
                }, Text);

                if (teamsMatter)
                {
                    Color tc = bot.team == TeamId.None ? TeamUtil.EnemyColor : TeamUtil.TeamColor(bot.team);
                    Stepper(rr, 0.705f, 0.12f, 0.91f, 0.88f, () => TeamUtil.ShortName(bot.team), d =>
                    {
                        bot.team = SkirmishSetup.NextTeam(bot.team, d); SaveAndRebuild();
                    }, tc);
                }
                else
                {
                    var ffaLbl = Label(rr, "NO TEAM", 17, Dim);
                    Anchor(ffaLbl.rectTransform, 0.715f, 0f, 0.91f, 1f);
                }

                var del = IconBtn(rr, "trash", "", 13, () => { m.bots.Remove(bot); SaveAndRebuild(); }, LR2UIPolish.DangerFace, new Color(1f, 0.5f, 0.45f));
                Anchor((RectTransform)del.transform, 0.92f, 0.14f, 0.988f, 0.86f);
            }
        }

        // ------------------------------------------------------------------ widgets
        private void Stepper(RectTransform parent, float x0, float y0, float x1, float y1, Func<string> value, Action<int> step, Color? vc = null, Func<string> icon = null)
        {
            var box = Img(parent, "Stepper", Chip);
            Anchor(box.rectTransform, x0, y0, x1, y1);
            var prev = IconBtn(box.rectTransform, "chev-left", "", 22, () => step(-1), LR2UIPolish.ArrowFace, Text);
            Anchor((RectTransform)prev.transform, 0f, 0f, 0.16f, 1f);
            var next = IconBtn(box.rectTransform, "chev-right", "", 22, () => step(1), LR2UIPolish.ArrowFace, Text);
            Anchor((RectTransform)next.transform, 0.84f, 0f, 1f, 1f);
            Color col = vc ?? Text;
            Image ic = null;
            if (icon != null) { ic = Icon(box.rectTransform, icon(), col, 0.17f, 0.22f, 0.25f, 0.78f); }
            var v = Label(box.rectTransform, value(), 17, col, true);
            v.enableAutoSizing = true; v.fontSizeMin = 16f; v.fontSizeMax = 18f; v.alignment = TextAlignmentOptions.Center;
            Anchor(v.rectTransform, icon != null ? 0.27f : 0.17f, 0f, 0.83f, 1f);
            if (!_rebuilding)
                _refresh.Add(() =>
                {
                    if (v != null) v.text = value();
                    if (ic != null) { ic.sprite = LR2Icons.Get(icon()); ic.enabled = ic.sprite != null; }
                });
        }

        private Button IconBtn(Transform parent, string icon, string text, float size, Action onClick, Color bg, Color iconColor)
        {
            var b = Btn(parent, text, size, onClick, bg);
            if (string.IsNullOrEmpty(icon)) return b;
            var label = b.GetComponentInChildren<TMP_Text>();
            bool iconOnly = string.IsNullOrEmpty(text);
            var ic = Icon((RectTransform)b.transform, icon, iconColor, iconOnly ? 0.2f : 0.06f, 0.2f, iconOnly ? 0.8f : 0.06f, 0.8f);
            if (!iconOnly)
            {
                LR2IconLabel.On(b, ic, label, size * 1.2f);
            }
            return b;
        }

        private Image Icon(RectTransform parent, string name, Color col, float x0, float y0, float x1, float y1)
        {
            var img = Img(parent, "Icon_" + name, col);
            img.sprite = LR2Icons.Get(name); img.preserveAspect = true; img.raycastTarget = false; img.enabled = img.sprite != null;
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
            l.alignment = TextAlignmentOptions.Center; l.enableAutoSizing = true; l.fontSizeMin = Mathf.Min(16f, size); l.fontSizeMax = size;
            Anchor(l.rectTransform, 0f, 0f, 1f, 1f);
            return b;
        }

        private TMP_Text Label(Transform parent, string text, float size, Color color, bool heading = false)
        {
            var go = new GameObject("Text", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            if (_theme != null && (heading ? _theme.headingFont : _theme.bodyFont) != null) t.font = heading ? _theme.headingFont : _theme.bodyFont;
            t.text = text; t.fontSize = size; t.color = color; t.richText = true; t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap; t.overflowMode = TextOverflowModes.Ellipsis;
            t.alignment = TextAlignmentOptions.MidlineLeft;
            return t;
        }

        private static Image Img(Transform parent, string name, Color col)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var i = go.GetComponent<Image>(); i.color = col; return i;
        }

        private static void AddAccentTopBar(RectTransform panel, Color col)
        {
            var top = Img(panel, "TopAccent", col);
            top.raycastTarget = false;
            Anchor(top.rectTransform, 0f, 0.994f, 1f, 1f);
            var bot = Img(panel, "BottomLine", new Color(1f, 1f, 1f, 0.08f));
            bot.raycastTarget = false;
            Anchor(bot.rectTransform, 0f, 0f, 1f, 0.002f);
        }

        private static GameObject Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(parent, false); return go;
        }

        private static void Anchor(RectTransform rt, float x0, float y0, float x1, float y1)
        {
            rt.anchorMin = new Vector2(x0, y0); rt.anchorMax = new Vector2(x1, y1); rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        private static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);
    }
}
