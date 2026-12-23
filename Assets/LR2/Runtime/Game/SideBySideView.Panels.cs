using System.Collections;
using System.Collections.Generic;
using System.IO;
using LR2.Characters;
using LR2.Core;
using LR2.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LR2.Game
{
    /// <summary>
    /// What stands over the two halves: the line of the showcase with its clock, the letters A and B, the keys, the question, the answer and
    /// the results. Since 12-22 with the parts of the menus (<see cref="LR2UIKit"/>); before, the engine's grey debug buttons.
    /// Everything is built once behind the loading curtain and written to only when it says something else.
    /// </summary>
    public partial class SideBySideView
    {
        /// <summary>The canvas of this view: the check of what gives the person away leaves it out.</summary>
        internal const string CanvasName = "[LR2 SideBySide UI]";

        private Canvas _canvas;
        private CanvasGroup _canvasGroup;
        private RectTransform _root;
        private Image _bar, _barFill, _flash, _cueBox;
        private TMP_Text _head, _sub, _clock, _cue;
        private float _barWidth;
        private readonly TMP_Text[] _ears = new TMP_Text[2];
        private readonly Image[] _earLine = new Image[2];
        private RectTransform _keys, _tiny;
        private readonly GameObject[] _dots = new GameObject[2];
        private readonly CanvasGroup[] _hits = new CanvasGroup[2];
        private readonly Image[][] _hitArms = new Image[2][];

        private RectTransform _askCard, _answerCard, _resultCard;
        private TMP_Text _askTime, _answerTitle, _answerText;
        private readonly LR2UIKit.Button[] _side = new LR2UIKit.Button[2];
        private readonly LR2UIKit.Button[] _sure = new LR2UIKit.Button[5];
        private LR2UIKit.Button _submit, _next;
        private int _saidClock = int.MinValue, _saidSub = int.MinValue;
        private bool _pictures;

        private static readonly Vector2 Mid = new Vector2(0.5f, 0.5f), Top = new Vector2(0.5f, 1f), Bottom = new Vector2(0.5f, 0f);

        private void BuildPanels()
        {
            _root = LR2UIKit.Canvas(CanvasName, transform, 120, out _canvas, out _canvasGroup);
            LR2UIKit.NeedEvents(transform);
            _canvasGroup.blocksRaycasts = !Scripted;

            var middle = LR2UIKit.Box(_root, "Middle", new Color(0f, 0f, 0f, 0.92f));
            middle.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            middle.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            middle.rectTransform.sizeDelta = new Vector2(4f, 0f);

            for (int i = 0; i < 2; i++)
            {
                BuildAim(i);
                BuildLetter(i);
            }

            _flash = LR2UIKit.Fill(LR2UIKit.Box(_root, "Flash", Color.black));
            _flash.gameObject.SetActive(false);

            // which showcase, which moment, how long still
            _barWidth = 620f;
            _bar = LR2UIKit.At(LR2UIKit.Box(_root, "Bar", LR2UIKit.PanelThin), Top, Vector2.zero, new Vector2(_barWidth, 78f));
            _head = LR2UIKit.At(LR2UIKit.Label(_bar.transform, "", 26f, LR2UIKit.Text, true, TextAlignmentOptions.MidlineLeft),
                                new Vector2(0f, 1f), new Vector2(22f, -8f), new Vector2(430f, 34f));
            _clock = LR2UIKit.At(LR2UIKit.Label(_bar.transform, "", 30f, LR2UIKit.Accent, true, TextAlignmentOptions.MidlineRight),
                                 new Vector2(1f, 1f), new Vector2(-22f, -8f), new Vector2(150f, 34f));
            _sub = LR2UIKit.At(LR2UIKit.Label(_bar.transform, "", 19f, LR2UIKit.Dim, false, TextAlignmentOptions.MidlineLeft),
                               new Vector2(0f, 1f), new Vector2(22f, -42f), new Vector2(576f, 26f));
            LR2UIKit.At(LR2UIKit.Box(_bar.transform, "Track", LR2UIKit.Line), Bottom, Vector2.zero, new Vector2(_barWidth, 4f));
            _barFill = LR2UIKit.At(LR2UIKit.Box(_bar.transform, "Done", LR2UIKit.Text), Vector2.zero, Vector2.zero, new Vector2(0f, 4f));

            // the keys, while there is nothing to answer
            _keys = LR2UIKit.At(LR2UIKit.Box(_root, "Keys", LR2UIKit.PanelThin), Bottom, new Vector2(0f, 14f), new Vector2(100f, 42f)).rectTransform;
            var row = LR2UIKit.At(LR2UIKit.Group(_keys, "Row"), Mid, Vector2.zero, Vector2.zero);
            float x = 0f;
            x += LR2UIKit.Key(row, "F8", "DECIDE NOW", Mid, x, 0f) + 28f;
            x += LR2UIKit.Key(row, "1", "", Mid, x, 0f) + 6f;
            x += LR2UIKit.Key(row, "2", "LISTEN LEFT OR RIGHT", Mid, x, 0f) + 28f;
            x += LR2UIKit.Key(row, "ESC", "PAUSE", Mid, x, 0f);
            row.anchoredPosition = new Vector2(-x * 0.5f, 0f);
            _keys.sizeDelta = new Vector2(x + 40f, 42f);

            // which way the bodies are drawn, and the build: for reports
            _tiny = LR2UIKit.At(LR2UIKit.Label(_root, _rep != null ? $"{(_rep.UsingPoseLog ? "POSE LOG" : "RE-SIM")}  \u00b7  v{Application.version}" : "",
                16f, new Color(1f, 1f, 1f, 0.8f), false, TextAlignmentOptions.MidlineLeft), Vector2.zero, new Vector2(14f, 8f), new Vector2(420f, 24f)).rectTransform;
            var tiny = _tiny.GetComponent<TMP_Text>();
            var under = LR2UIKit.At(LR2UIKit.Box(_root, "TinyPlate", LR2UIKit.PanelThin), Vector2.zero, new Vector2(6f, 7f), new Vector2(Mathf.Ceil(tiny.GetPreferredValues(tiny.text).x) + 16f, 26f));
            under.transform.SetSiblingIndex(_tiny.GetSiblingIndex());
            if (_rep == null) under.gameObject.SetActive(false);

            _cueBox = LR2UIKit.At(LR2UIKit.Box(_root, "Cue", LR2UIKit.Panel), Mid, new Vector2(0f, 220f), new Vector2(900f, 52f));
            LR2UIKit.At(LR2UIKit.Box(_cueBox.transform, "Side", LR2UIKit.Accent), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(5f, 52f));
            _cue = LR2UIKit.Fill(LR2UIKit.Label(_cueBox.transform, "", 23f, LR2UIKit.Text, true));
            _cueBox.gameObject.SetActive(false);

            BuildAsk();
            BuildAnswer();
            _pictures = LR2RunFlags.HasFlag("-lr2SbsPictures");
        }

        /// <summary>The letter of a half in its outer corner, and whether it is the one that is heard.</summary>
        private void BuildLetter(int side)
        {
            var corner = new Vector2(side, 1f);
            float inward = side == 0 ? 1f : -1f;
            var align = side == 0 ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.MidlineRight;
            var plate = LR2UIKit.At(LR2UIKit.Box(_root, side == 0 ? "A" : "B", LR2UIKit.PanelThin), corner, Vector2.zero, new Vector2(286f, 64f));
            LR2UIKit.At(LR2UIKit.Label(plate.transform, side == 0 ? "A" : "B", 44f, LR2UIKit.Text, true), corner, new Vector2(inward * 10f, 0f), new Vector2(64f, 64f));
            _ears[side] = LR2UIKit.At(LR2UIKit.Label(plate.transform, "", 18f, LR2UIKit.Dim, false, align), corner, new Vector2(inward * 84f, 0f), new Vector2(190f, 64f));
            _earLine[side] = LR2UIKit.At(LR2UIKit.Box(plate.transform, "Heard", LR2UIKit.Accent), new Vector2(side, 0f), Vector2.zero, new Vector2(286f, 3f));
        }

        /// <summary>The dot and the hit marks in the middle of a half.</summary>
        private void BuildAim(int side)
        {
            var at = new Vector2(side == 0 ? 0.25f : 0.75f, 0.5f);
            var dot = LR2UIKit.Box(_root, "Dot", new Color(0f, 0f, 0f, 0.85f));
            dot.rectTransform.anchorMin = dot.rectTransform.anchorMax = at;
            dot.rectTransform.sizeDelta = new Vector2(4f, 4f);
            LR2UIKit.At(LR2UIKit.Box(dot.transform, "In", new Color(1f, 1f, 1f, 0.85f)), Mid, Vector2.zero, new Vector2(2f, 2f));
            _dots[side] = dot.gameObject;
            var hit = LR2UIKit.Group(_root, "Hit");
            hit.anchorMin = hit.anchorMax = at;
            hit.sizeDelta = Vector2.zero;
            _hits[side] = hit.gameObject.AddComponent<CanvasGroup>();
            _hitArms[side] = new Image[4];
            for (int i = 0; i < 4; i++)
            {
                var arm = LR2UIKit.Box(hit, "Arm", Color.white);
                arm.rectTransform.pivot = new Vector2(0f, 0.5f);
                var turn = Quaternion.Euler(0f, 0f, 45f + 90f * i);
                arm.rectTransform.localRotation = turn;
                arm.rectTransform.anchoredPosition = turn * new Vector3(7f, 0f, 0f);
                _hitArms[side][i] = arm;
            }
            hit.gameObject.SetActive(false);
        }

        private void BuildAsk()
        {
            bool sure = Cfg.askConfidence;
            float h = sure ? 352f : 282f;
            _askCard = LR2UIKit.Card(_root, "Question", Mid, Vector2.zero, new Vector2(860f, h)).rectTransform;
            LR2UIKit.At(LR2UIKit.Label(_askCard, "WHICH ONE IS THE HUMAN?", 36f, LR2UIKit.Text, true), Top, new Vector2(0f, -20f), new Vector2(800f, 46f));
            LR2UIKit.At(LR2UIKit.Label(_askCard, "One side is a real player, the other is a bot from the same match.", 20f, LR2UIKit.Dim), Top, new Vector2(0f, -66f), new Vector2(800f, 28f));
            _askTime = LR2UIKit.At(LR2UIKit.Label(_askCard, "", 26f, LR2UIKit.Accent, true, TextAlignmentOptions.MidlineRight), Vector2.one, new Vector2(-24f, -22f), new Vector2(120f, 40f));
            for (int i = 0; i < 2; i++)
            {
                int side = i;
                _side[i] = LR2UIKit.Press(_askCard, i == 0 ? "<size=46>A</size>   LEFT" : "RIGHT   <size=46>B</size>", 28f, new Vector2(i, 1f),
                                          new Vector2(i == 0 ? 30f : -30f, -108f), new Vector2(392f, 78f), () => _pick = side);
            }
            if (sure)
            {
                LR2UIKit.At(LR2UIKit.Label(_askCard, "HOW SURE", 19f, LR2UIKit.Dim, false, TextAlignmentOptions.MidlineLeft), new Vector2(0f, 1f), new Vector2(30f, -206f), new Vector2(110f, 46f));
                string[] words = { "1  GUESS", "2", "3", "4", "5  CERTAIN" };
                for (int i = 0; i < 5; i++)
                {
                    int value = i + 1;
                    _sure[i] = LR2UIKit.Press(_askCard, words[i], 20f, new Vector2(0f, 1f), new Vector2(146f + i * 138f, -206f), new Vector2(132f, 46f), () => _confidence = value);
                }
            }
            _submit = LR2UIKit.Press(_askCard, "", 25f, Bottom, new Vector2(0f, 24f), new Vector2(800f, 58f), () => { if (_pick >= 0) Submit(); }, primary: true);
            _askCard.gameObject.SetActive(false);
        }

        private void BuildAnswer()
        {
            _answerCard = LR2UIKit.Card(_root, "Answer", Mid, Vector2.zero, new Vector2(760f, 268f)).rectTransform;
            _answerTitle = LR2UIKit.At(LR2UIKit.Label(_answerCard, "", 46f, LR2UIKit.Text, true), Top, new Vector2(0f, -24f), new Vector2(700f, 56f));
            _answerText = LR2UIKit.At(LR2UIKit.Label(_answerCard, "", 23f, LR2UIKit.Text), Top, new Vector2(0f, -86f), new Vector2(700f, 70f));
            _next = LR2UIKit.Press(_answerCard, "", 25f, Bottom, new Vector2(0f, 24f), new Vector2(700f, 58f), Advance, primary: true);
            _answerCard.gameObject.SetActive(false);
        }

        /// <summary>The names of the lobby for the kinds of bot in the log.</summary>
        private static string BotName(string logged)
        {
            switch (logged)
            {
                case "HumanFitted": return "TOKEY FIT";
                case "HumanLike": return "RESEARCH";
                case "LlmEnhanced": return "LLM";
                case "DumbRobotic": return "DUMB";
                default: return string.IsNullOrEmpty(logged) ? "BOT" : logged.ToUpperInvariant();
            }
        }

        /// <summary>"MATCH 04 from 4:46" for "8_Tokey_iKCo/match_04_player_h0_d0_l4_f0".</summary>
        private static string MatchName(SideBySideResult x)
        {
            string name = x.matchLabel ?? "";
            int at = name.IndexOf("match_", System.StringComparison.OrdinalIgnoreCase);
            if (at >= 0)
            {
                int end = at + 6;
                while (end < name.Length && char.IsDigit(name[end])) end++;
                name = "MATCH " + name.Substring(at + 6, end - at - 6);
            }
            int t = Mathf.Max(0, Mathf.FloorToInt(x.clipStartT));
            return $"{name}  from {t / 60}:{t % 60:00}";
        }

        private void BuildResults()
        {
            var res = ReplayStudio.Results;
            const float W = 1240f;
            _resultCard = LR2UIKit.Card(_root, "Results", Mid, Vector2.zero, new Vector2(W, 860f)).rectTransform;
            LR2UIKit.At(LR2UIKit.Label(_resultCard, "THE ANSWERS", 40f, LR2UIKit.Text, true, TextAlignmentOptions.MidlineLeft), new Vector2(0f, 1f), new Vector2(34f, -20f), new Vector2(700f, 52f));

            int right = 0, answered = 0;
            var kinds = new List<string>();
            var ofKind = new Dictionary<string, (int seen, int found)>();
            foreach (var x in res)
            {
                if (x.correct) right++;
                if (!x.answered) continue;
                answered++;
                string kind = BotName(x.botArchetype);
                if (!ofKind.TryGetValue(kind, out var k)) kinds.Add(kind);
                ofKind[kind] = (k.seen + 1, k.found + (x.correct ? 1 : 0));
            }
            // the whole first, then how each kind of bot did
            int cards = 1 + Mathf.Min(4, kinds.Count);
            float gap = 14f, cw = (W - 68f - gap * (cards - 1)) / cards;
            for (int i = 0; i < cards; i++)
            {
                var card = LR2UIKit.At(LR2UIKit.Box(_resultCard, "Sum", LR2UIKit.Raised), new Vector2(0f, 1f), new Vector2(34f + i * (cw + gap), -86f), new Vector2(cw, 104f));
                string value, says;
                if (i == 0)
                {
                    value = res.Count > 0 ? $"{right} / {res.Count}" : "0";
                    says = res.Count == 0 ? "NOTHING RATED" : answered < res.Count ? $"FOUND THE HUMAN  \u00b7  {res.Count - answered} WITHOUT ANSWER" : "FOUND THE HUMAN  \u00b7  GUESSING GIVES HALF";
                }
                else
                {
                    var k = ofKind[kinds[i - 1]];
                    value = $"{k.seen - k.found} / {k.seen}";
                    says = $"{kinds[i - 1]} FOOLED YOU";
                }
                LR2UIKit.At(LR2UIKit.Label(card.transform, value, 40f, i == 0 ? LR2UIKit.Accent : LR2UIKit.Text, true), Top, new Vector2(0f, -12f), new Vector2(cw - 16f, 50f));
                LR2UIKit.At(LR2UIKit.Label(card.transform, says, 18f, LR2UIKit.Dim), Bottom, new Vector2(0f, 12f), new Vector2(cw - 16f, 24f));
            }

            bool sure = Cfg.askConfidence;
            float[] at = { 0f, 56f, 236f, 416f, 566f, 766f, 916f };
            string[] heads = { "", "HUMAN WAS", "YOU PICKED", "", "BOT", sure ? "SURE" : "", "MATCH" };
            float[] wide = { 50f, 170f, 170f, 140f, 190f, 140f, 250f };
            const float Row = 40f;
            for (int c = 0; c < at.Length; c++)
                LR2UIKit.At(LR2UIKit.Label(_resultCard, heads[c], 18f, LR2UIKit.Dim, false, TextAlignmentOptions.MidlineLeft), new Vector2(0f, 1f), new Vector2(46f + at[c], -204f), new Vector2(wide[c], 28f));
            LR2UIKit.At(LR2UIKit.Box(_resultCard, "Line", LR2UIKit.Line), new Vector2(0f, 1f), new Vector2(34f, -233f), new Vector2(W - 68f, 1f));

            var view = LR2UIKit.At(LR2UIKit.Box(_resultCard, "Rows", new Color(0f, 0f, 0f, 0.004f)), new Vector2(0f, 1f), new Vector2(34f, -236f), new Vector2(W - 68f, 500f));
            view.raycastTarget = true;
            view.gameObject.AddComponent<RectMask2D>();
            var list = LR2UIKit.At(LR2UIKit.Group(view.transform, "List"), new Vector2(0f, 1f), Vector2.zero, new Vector2(W - 68f, res.Count * Row));
            var scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = view.rectTransform;
            scroll.content = list;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;
            for (int i = 0; i < res.Count; i++)
            {
                var x = res[i];
                var line = LR2UIKit.At(LR2UIKit.Box(list, "Row", i % 2 == 0 ? LR2UIKit.Row : new Color(0f, 0f, 0f, 0f)), new Vector2(0f, 1f), new Vector2(0f, -i * Row), new Vector2(W - 68f, Row));
                void Cell(int c, string text, Color colour, bool heading = false) =>
                    LR2UIKit.At(LR2UIKit.Label(line.transform, text, heading ? 18f : 19f, colour, heading, TextAlignmentOptions.MidlineLeft), new Vector2(0f, 0.5f), new Vector2(12f + at[c], 0f), new Vector2(wide[c], Row));
                Cell(0, (x.pairIndex + 1).ToString(), LR2UIKit.Dim);
                Cell(1, x.humanOnLeft ? "A  LEFT" : "B  RIGHT", LR2UIKit.Text);
                Cell(2, !x.answered ? "NOTHING" : x.pickedLeft ? "A  LEFT" : "B  RIGHT", x.answered ? LR2UIKit.Text : LR2UIKit.Dim);
                Cell(3, !x.answered ? "" : x.correct ? "CORRECT" : "WRONG", x.correct ? LR2UIKit.Good : LR2UIKit.Bad, true);
                Cell(4, BotName(x.botArchetype), LR2UIKit.Text);
                if (sure) Cell(5, x.answered ? $"{x.confidence1to5} of 5" : "", LR2UIKit.Dim);
                Cell(6, MatchName(x), LR2UIKit.Dim);
            }
            if (!string.IsNullOrEmpty(ReplayStudio.ExportedCsvPath))
                LR2UIKit.At(LR2UIKit.Label(_resultCard, "SAVED AS  " + Path.GetFileName(ReplayStudio.ExportedCsvPath), 18f, LR2UIKit.Dim, false, TextAlignmentOptions.MidlineLeft),
                            Vector2.zero, new Vector2(34f, 38f), new Vector2(760f, 30f));
            LR2UIKit.Press(_resultCard, "BACK TO MENU", 25f, new Vector2(1f, 0f), new Vector2(-34f, 24f), new Vector2(360f, 58f), ReplayStudio.ExitToMenu, primary: true);
        }

        /// <summary>Once a frame, after the keys were read.</summary>
        private void DrawPanels()
        {
            if (_canvas == null) return;
            // not over the pause menu and its buttons
            if (_canvas.enabled == _pausedNow) _canvas.enabled = !_pausedNow;
            if (_pausedNow) return;
            bool results = ReplayStudio.RevealReady, asking = _verdictOpen && !_answerShown && !results;

            for (int i = 0; i < 2; i++)
            {
                var sc = i == 0 ? _scL : _scR;
                bool dot = Cfg.crosshair && Cfg.view == SbsView.Eye && !_verdictOpen && !results && sc != null && !sc.IsDead && sc.AimBlend <= 0.6f;   // aimed, the sight is the mark
                if (_dots[i].activeSelf != dot) _dots[i].SetActive(dot);
                DrawHit(i, i == 0 ? _hitL : _hitR, i == 0 ? _hitLKill : _hitRKill, i == 0 ? _hitLHead : _hitRHead, Cfg.hitMarkers && !_verdictOpen && !results);
                bool heard = _audioRight == (i == 1);
                LR2UIKit.Say(_ears[i], heard ? "LISTENING" : i == 0 ? "PRESS 1 TO LISTEN" : "PRESS 2 TO LISTEN");
                var colour = heard ? LR2UIKit.Accent : LR2UIKit.Dim;
                if (_ears[i].color != colour) _ears[i].color = colour;
                LR2UIKit.Show(_earLine[i], heard);
            }

            DrawBar(results);
            LR2UIKit.Show(_keys, !_verdictOpen && !results);
            DrawCue(results);

            LR2UIKit.Show(_askCard, asking);
            if (asking) DrawAsk();
            bool answer = _answerShown && !results;
            if (answer && !_answerCard.gameObject.activeSelf) FillAnswer();
            LR2UIKit.Show(_answerCard, answer);
            if (results && _resultCard == null) BuildResults();
            if (_resultCard != null) LR2UIKit.Show(_resultCard, results);
            LR2UIKit.Show(_bar, !results);
            if (_pictures) Picture(results ? "results" : answer ? "answer" : asking ? _pick >= 0 ? "picked" : "question" : "clip");
        }

        private void DrawBar(bool results)
        {
            var p = ReplayStudio.CurrentPair;
            if (results || p == null || _rep == null) return;
            float total = 0f, done = 0f, remain = Mathf.Max(0f, _rep.ClipDuration - _rep.ClipElapsed);
            for (int i = 0; i < p.segments.Count; i++)
            {
                float seconds = i == ReplayStudio.SegmentIndex ? _rep.ClipDuration : p.segments[i].seconds;
                total += seconds;
                if (i < ReplayStudio.SegmentIndex) done += seconds;
                if (i > ReplayStudio.SegmentIndex) remain += seconds;
            }
            done += _rep.ClipElapsed;
            remain /= Mathf.Max(0.05f, Cfg.playbackSpeed);   // real seconds
            bool ending = remain <= 3f && !_frozen;
            _barFill.rectTransform.sizeDelta = new Vector2(_barWidth * (total > 0.01f ? Mathf.Clamp01(done / total) : 0f), 4f);
            var fill = ending ? LR2UIKit.Accent : LR2UIKit.Text;
            if (_barFill.color != fill) _barFill.color = fill;

            int left = Mathf.CeilToInt(remain);
            if (_saidClock != left)
            {
                _saidClock = left;
                _clock.text = $"{left / 60}:{left % 60:00}";
            }
            int say = (ending ? 1 : 0) | (_frozen ? 2 : 0) | (_verdictOpen ? 4 : 0) | ReplayStudio.LoopPass << 3;
            if (_saidSub == say) return;
            _saidSub = say;
            string part = p.segments.Count > 1 ? $"  \u00b7  PART {ReplayStudio.SegmentIndex + 1} OF {p.segments.Count}" : "";
            _head.text = $"SHOWCASE {p.index + 1} OF {ReplayStudio.Pairs.Count}{part}";
            string moment = "";
            if (Cfg.showMoment) moment = string.IsNullOrEmpty(ReplayStudio.ShownMoment) ? ReplayStudio.MomentLabel(p) : ReplayStudio.ShownMoment;
            string state = _frozen ? "PICK A OR B"
                : ending ? Cfg.loopUntilPicked ? "ENDS, THEN PLAYS AGAIN" : "ENDS"
                : ReplayStudio.LoopPass > 0 ? $"PLAYING AGAIN  {ReplayStudio.LoopPass}" : "";
            string speed = Mathf.Approximately(Cfg.playbackSpeed, 1f) ? "" : $"{Cfg.playbackSpeed:0.##} x SPEED";
            _sub.text = Join(moment, state, speed);
        }

        private static string Join(params string[] parts)
        {
            string s = "";
            foreach (var p in parts) if (!string.IsNullOrEmpty(p)) s += (s.Length > 0 ? "  \u00b7  " : "") + p;
            return s;
        }

        private void DrawCue(bool results)
        {
            // a short dark flash where the clip left out the wait after a death, and where it starts again
            float dark = 0f;
            if (!results)
            {
                if (_cutAge < 0.35f) dark = 0.8f * (1f - _cutAge / 0.35f);
                if (_cueAge >= 0f && _cueAge < 0.35f) dark = Mathf.Max(dark, 0.6f * (1f - _cueAge / 0.35f));
            }
            LR2UIKit.Show(_flash, dark > 0.001f);
            if (dark > 0.001f) _flash.color = new Color(0f, 0f, 0f, dark);
            bool cue = !results && _cueAge >= 0f && _cueAge < 1.8f;
            LR2UIKit.Show(_cueBox, cue);
            if (!cue) return;
            LR2UIKit.Say(_cue, _cueText);
            _cueBox.canvasRenderer.SetAlpha(1f);
            float a = _cueAge < 1.4f ? 1f : 1f - (_cueAge - 1.4f) / 0.4f;
            var c = LR2UIKit.Panel;
            _cueBox.color = new Color(c.r, c.g, c.b, c.a * a);
            _cue.alpha = a;
        }

        private void DrawAsk()
        {
            // while the clip still plays the panel stands at the bottom, so that both halves stay visible
            var anchor = _frozen ? Mid : Bottom;
            if (_askCard.anchorMin != anchor)
            {
                _askCard.anchorMin = _askCard.anchorMax = _askCard.pivot = anchor;
                _askCard.anchoredPosition = _frozen ? Vector2.zero : new Vector2(0f, 14f);
            }
            for (int i = 0; i < 2; i++) _side[i].On = _pick == i;
            if (_sure[0] != null) for (int i = 0; i < 5; i++) _sure[i].On = _confidence == i + 1;
            _submit.Enabled = _pick >= 0;
            bool last = ReplayStudio.PairIndex >= ReplayStudio.Pairs.Count - 1;
            LR2UIKit.Say(_submit.label, _pick < 0 ? "PICK A OR B" : Cfg.reveal == SbsReveal.AfterEach ? "SHOW THE ANSWER" : last ? "SHOW THE RESULTS" : "NEXT SHOWCASE");
            if (Cfg.decisionSeconds > 0f)
            {
                int left = Mathf.Max(0, Mathf.CeilToInt(Cfg.decisionSeconds - _decideElapsed));
                if (_askLeft != left) { _askLeft = left; _askTime.text = left + " s"; }
            }
        }

        private int _askLeft = -1;

        private void FillAnswer()
        {
            var p = ReplayStudio.CurrentPair;
            if (p == null) return;
            bool answered = _pick >= 0, right = answered && (_pick == 0) == p.humanOnLeft;
            _answerTitle.text = !answered ? "NO ANSWER IN TIME" : right ? "CORRECT" : "WRONG";
            _answerTitle.color = !answered ? LR2UIKit.Accent : right ? LR2UIKit.Good : LR2UIKit.Bad;
            _answerText.text = $"The human was {(p.humanOnLeft ? "A, on the left" : "B, on the right")}.\nThe other one was the bot, {BotName(p.botArchetype)}.";
            _next.label.text = ReplayStudio.PairIndex >= ReplayStudio.Pairs.Count - 1 ? "SHOW THE RESULTS" : "NEXT SHOWCASE";
        }

        private void DrawHit(int side, float at, bool kill, bool head, bool wanted)
        {
            float age = Time.unscaledTime - at, life = kill ? 0.45f : 0.22f;
            bool on = wanted && age >= 0f && age <= life;
            LR2UIKit.Show(_hits[side], on);
            if (!on) return;
            var colour = kill ? head ? new Color(0.72f, 0.02f, 0.04f) : new Color(1f, 0.36f, 0.10f) : head ? new Color(1f, 0.7f, 0.1f) : Color.white;
            var size = new Vector2(kill ? 12f : 9f, 3f);
            foreach (var arm in _hitArms[side])
            {
                if (arm.color != colour) arm.color = colour;
                if (arm.rectTransform.sizeDelta != size) arm.rectTransform.sizeDelta = size;
            }
            _hits[side].alpha = 1f - age / life;
        }

        // ---- pictures of these panels, for checks: -lr2SbsPictures with -lr2OutDir
        private readonly HashSet<string> _taken = new HashSet<string>();

        private void Picture(string what)
        {
            if (_rep == null || _rep.Holding || _cueAge < 2f && what == "clip" || !_taken.Add(what)) return;
            StartCoroutine(TakePicture(what));
        }

        private IEnumerator TakePicture(string what)
        {
            if (what != "picked") yield return new WaitForSecondsRealtime(what == "clip" ? 1.5f : 0.15f);
            yield return new WaitForEndOfFrame();
            string dir = "Logs";
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-lr2OutDir") dir = args[i + 1];
            dir = Path.Combine(dir, "sbspictures");
            Directory.CreateDirectory(dir);
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(dir, $"{ReplayStudio.PairIndex + 1:00}_{what}.png"), tex.EncodeToPNG());
            Destroy(tex);
        }
    }
}
