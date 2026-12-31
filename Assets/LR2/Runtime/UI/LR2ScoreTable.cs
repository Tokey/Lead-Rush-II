using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LR2.UI
{
    /// <summary>
    /// The score list of the Tab view and of the end screen: one card, one block for each team with its score, your team first, and
    /// real columns. The rows are made once and used again, and a cell gets a new text only when its number changed.
    /// </summary>
    public sealed class LR2ScoreTable : MonoBehaviour
    {
        private const float HeaderH = 30f, TeamH = 36f, RowMax = 38f, RowMin = 19f, RowSplit = 22f, BlockGap = 10f, Pad = 18f;
        // right edges of the number columns, as a part of the width; the name takes what is left of the first one
        private static readonly float[] Columns = { 0.60f, 0.70f, 0.80f, 0.97f };
        private static readonly string[] Heads = { "KILLS", "DEATHS", "ASSISTS", "SCORE" };
        private static readonly float[] HalfColumns = { 0.67f, 0.76f, 0.85f, 0.97f };
        private static readonly string[] ShortHeads = { "K", "D", "A" };
        private static readonly float[] AimColumns = { 0.46f, 0.70f, 0.83f, 0.97f };
        private static readonly string[] AimHeads = { "DRONES", "HIT RATE", "STREAK", "PER MIN" };

        private sealed class Row
        {
            public RectTransform root;
            public Image band, strip;
            public TMP_Text name, phone;
            public readonly TMP_Text[] cells = new TMP_Text[4];
            public readonly long[] shown = { long.MinValue, long.MinValue, long.MinValue, long.MinValue };
        }

        private UITheme _theme;
        private RectTransform _root;
        private readonly TMP_Text[] _heads = new TMP_Text[4];
        private readonly List<Row> _rows = new List<Row>();
        private readonly List<Combatant> _list = new List<Combatant>();
        private readonly List<TeamId> _teams = new List<TeamId>();
        private Combatant _local;
        private MatchManager _mm;
        private bool _aimLab;
        private float _next;
        private System.Comparison<Combatant> _order;
        private System.Comparison<TeamId> _teamOrder;

        /// <summary>Takes the place of the old rich text list: it sits inside that text's box and follows it.</summary>
        public static LR2ScoreTable In(TMP_Text old)
        {
            old.text = "";
            var go = new GameObject("ScoreTable", typeof(RectTransform));
            go.transform.SetParent(old.transform, false);
            var t = go.AddComponent<LR2ScoreTable>();
            t.Build();
            return t;
        }

        private void Build()
        {
            _theme = Resources.Load<UITheme>("LR2/UITheme");
            _order = Compare;
            _teamOrder = CompareTeams;
            var rt = (RectTransform)transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var card = LR2UIPolish.Picture(rt, "Card", LR2UIPolish.Card);
            _root = card.rectTransform;
            _root.anchorMin = new Vector2(0f, 1f);
            _root.anchorMax = Vector2.one;
            _root.pivot = new Vector2(0.5f, 1f);
            _root.anchoredPosition = Vector2.zero;
            var top = LR2UIPolish.Picture(_root, "Top", LR2UIPolish.Amber);
            top.rectTransform.anchorMin = new Vector2(0f, 1f);
            top.rectTransform.anchorMax = Vector2.one;
            top.rectTransform.pivot = new Vector2(0.5f, 1f);
            top.rectTransform.sizeDelta = new Vector2(0f, 3f);
            for (int i = 0; i < 4; i++)
            {
                _heads[i] = Text(_root, "Head", 18f, false, TextAlignmentOptions.MidlineRight, new Color(1f, 1f, 1f, 0.8f));
                _heads[i].rectTransform.pivot = new Vector2(1f, 1f);
                _heads[i].rectTransform.sizeDelta = new Vector2(150f, HeaderH);
            }
        }

        private TMP_Text _note;

        /// <summary>One small line under the card, for example what the LLM bots cost. Empty: no line.</summary>
        public void Note(string line)
        {
            if (string.IsNullOrEmpty(line)) { if (_note != null) _note.gameObject.SetActive(false); return; }
            if (_note == null)
            {
                _note = Text(_root, "Note", 18f, false, TextAlignmentOptions.Top, new Color(1f, 1f, 1f, 0.92f));
                var rt = _note.rectTransform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = new Vector2(1f, 0f);
                rt.pivot = new Vector2(0.5f, 1f);
                rt.anchoredPosition = new Vector2(0f, -6f);
                rt.sizeDelta = new Vector2(0f, 26f);
                LR2UIPolish.OnScene(_note);
            }
            _note.gameObject.SetActive(true);
            _note.text = line.Replace('\n', ' ').Trim();
        }

        /// <summary>Four times a second is enough for numbers that change with a kill.</summary>
        public void Refresh(MatchManager mm, bool now = false)
        {
            if (!now && Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.25f;
            _mm = mm;
            _aimLab = mm != null && mm.IsAimLabMode;
            _local = Combatant.FindLocalPlayer();
            _list.Clear();
            var from = mm != null ? mm.Participants : Combatant.All;
            foreach (var c in from) if (c != null && c.Team != TeamId.Hostile) _list.Add(c);
            _list.Sort(_order);

            bool teams = mm != null && mm.IsTeamMode && !_aimLab;
            _teams.Clear();
            if (teams)
            {
                foreach (var c in _list) if (!_teams.Contains(c.Team)) _teams.Add(c.Team);
                _teams.Sort(_teamOrder);
            }
            else _teams.Add(TeamId.None);

            // Many soldiers in teams: the blocks stand side by side, so every row stays readable and nothing runs under the buttons.
            float height = ((RectTransform)transform).rect.height;
            bool split = _teams.Count > 1 && (height - HeaderH - Pad - _teams.Count * (TeamH + BlockGap)) / Mathf.Max(1, _list.Count) < RowSplit;
            var cols = _aimLab ? AimColumns : split ? HalfColumns : Columns;
            var heads = _aimLab ? AimHeads : Heads;
            for (int i = 0; i < 4; i++)
            {
                if (_heads[i].enabled == split) _heads[i].enabled = !split;
                if (!ReferenceEquals(_heads[i].text, heads[i])) _heads[i].text = heads[i];
                Right(_heads[i].rectTransform, cols[i], -6f);
            }

            int most = _list.Count, blocks = teams ? _teams.Count : 0;
            if (split)
            {
                most = 0;
                blocks = (_teams.Count + 1) / 2;
                for (int side = 0; side < 2; side++)
                {
                    int n = 0;
                    foreach (var c in _list) if (_teams.IndexOf(c.Team) % 2 == side) n++;
                    most = Mathf.Max(most, n);
                }
            }
            float top = split ? -12f : -6f - HeaderH;
            float space = height + top - Pad + 6f - blocks * (TeamH + BlockGap);
            float rowH = Mathf.Clamp(space / Mathf.Max(1, most), RowMin, RowMax);
            float y = top, yLeft = top, yRight = top;
            int used = 0;
            for (int b = 0; b < _teams.Count; b++)
            {
                var team = _teams[b];
                _half = split ? b % 2 + 1 : 0;
                if (split) y = _half == 1 ? yLeft : yRight;
                if (teams)
                {
                    var head = Get(used++);
                    if (head.phone != null) head.phone.enabled = false;
                    Color tc = TeamUtil.TeamColor(team);
                    Place(head, y, TeamH, new Color(tc.r * 0.16f, tc.g * 0.16f, tc.b * 0.16f, 0.9f), tc);
                    head.name.text = TeamUtil.ShortName(team);
                    head.name.font = _theme != null && _theme.headingFont != null ? _theme.headingFont : head.name.font;
                    head.name.color = tc;
                    head.name.fontSize = 21f;
                    for (int i = 0; i < 3; i++)
                    {
                        Cell(head, i, long.MinValue + (split ? 2 : 1), split ? ShortHeads[i] : "", cols[i], tc);
                        head.cells[i].fontSize = 18f;
                    }
                    Cell(head, 3, mm.GetTeamScore(team), null, cols[3], tc);
                    head.cells[3].fontSize = 24f;
                    y -= TeamH + 2f;
                }
                foreach (var c in _list)
                {
                    if (teams && c.Team != team) continue;
                    var r = Get(used++);
                    bool me = c == _local;
                    bool dead = HUDController.HudScoreFixEnabled && mm != null && mm.State == MatchState.Playing && !c.IsAlive;
                    Color col = me ? LR2UIPolish.Amber : teams ? TeamUtil.TeamColor(team) : TeamUtil.ColorFor(_local, c);
                    Color stripCol = col;
                    if (dead) stripCol.a *= 0.45f;
                    Place(r, y, rowH - 2f, me ? new Color(0.17f, 0.115f, 0.04f, 0.9f) : new Color(0.062f, 0.070f, 0.082f, 0.62f), stripCol);
                    r.name.text = c.DisplayName;
                    PhoneSign(r, c, size: Mathf.Clamp(rowH * 0.5f, 12f, 16f));
                    if (_theme != null && _theme.bodyFont != null) r.name.font = _theme.bodyFont;
                    Color nameCol = me ? LR2UIPolish.Amber : new Color(1f, 1f, 1f, 0.94f);
                    if (dead) nameCol.a *= 0.45f;
                    r.name.color = nameCol;
                    float size = Mathf.Clamp(rowH * 0.7f, 16f, split ? 19f : 23f);
                    r.name.fontSize = size;
                    Color nc = me ? LR2UIPolish.Amber : new Color(1f, 1f, 1f, 0.88f);
                    if (dead) nc.a *= 0.45f;
                    var st = c.stats;
                    if (_aimLab)
                    {
                        Cell(r, 0, st.kills, null, cols[0], nc);
                        long hit = st.shotsHit * 100000L + st.shotsFired;
                        if (r.shown[1] != hit) { Cell(r, 1, hit, $"{st.Accuracy * 100f:0.0}%  ({st.shotsHit} of {st.shotsFired})", cols[1], nc); }
                        Cell(r, 2, st.bestStreak, null, cols[2], nc);
                        long per = Mathf.RoundToInt(mm.GetAimLabDronesPerMinute(c) * 10f);
                        if (r.shown[3] != per) Cell(r, 3, per, (per / 10f).ToString("0.0"), cols[3], nc);
                    }
                    else
                    {
                        Cell(r, 0, st.kills, null, cols[0], nc);
                        Cell(r, 1, st.deaths, null, cols[1], nc);
                        Cell(r, 2, st.assists, null, cols[2], nc);
                        Cell(r, 3, st.score, null, cols[3], nc);
                    }
                    for (int i = 0; i < 4; i++) r.cells[i].fontSize = size;
                    y -= rowH;
                }
                if (teams) y -= BlockGap;
                if (_half == 1) yLeft = y; else if (_half == 2) yRight = y;
            }
            if (split) y = Mathf.Min(yLeft, yRight);
            if (teams) y += BlockGap;
            for (int i = used; i < _rows.Count; i++) if (_rows[i].root.gameObject.activeSelf) _rows[i].root.gameObject.SetActive(false);
            _root.sizeDelta = new Vector2(Pad * 2f, -y + 14f);
        }

        /// <summary>A small quiet word after the name of a player on a phone, in network games that do not hide who plays how.</summary>
        private void PhoneSign(Row r, Combatant c, float size)
        {
            var g = LR2.Net.NetGame.Instance;
            var e = g != null ? g.Find(c) : null;
            var s = LR2.Net.NetSession.Instance;
            bool on = e != null && e.player.phone && s != null && !s.Lobby.blind;
            if (!on) { if (r.phone != null) r.phone.enabled = false; return; }
            if (r.phone == null)
            {
                r.phone = Text(r.name.rectTransform, "Phone", size, false, TextAlignmentOptions.MidlineRight, new Color(1f, 1f, 1f, 0.55f));
                var rt = r.phone.rectTransform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = rt.offsetMax = Vector2.zero;
                r.phone.text = "PHONE";
            }
            r.phone.enabled = true;
            r.phone.fontSize = size;
        }

        private int Compare(Combatant a, Combatant b)
        {
            if (_aimLab)
            {
                int k = b.stats.kills.CompareTo(a.stats.kills);
                if (k != 0) return k;
                int acc = b.stats.Accuracy.CompareTo(a.stats.Accuracy);
                if (acc != 0) return acc;
            }
            int s = b.stats.score.CompareTo(a.stats.score);
            return s != 0 ? s : b.stats.kills.CompareTo(a.stats.kills);
        }

        private int CompareTeams(TeamId a, TeamId b)
        {
            if (_local != null)
            {
                if (a == _local.Team) return b == _local.Team ? 0 : -1;
                if (b == _local.Team) return 1;
            }
            int s = _mm.GetTeamScore(b).CompareTo(_mm.GetTeamScore(a));
            return s != 0 ? s : a.CompareTo(b);
        }

        private Row Get(int i)
        {
            while (_rows.Count <= i)
            {
                var r = new Row();
                r.band = LR2UIPolish.Picture(_root, "Row", Color.clear);
                r.root = r.band.rectTransform;
                r.root.anchorMin = new Vector2(0f, 1f);
                r.root.anchorMax = Vector2.one;
                r.root.pivot = new Vector2(0.5f, 1f);
                r.strip = LR2UIPolish.Picture(r.root, "Strip", Color.white);
                r.strip.rectTransform.anchorMin = Vector2.zero;
                r.strip.rectTransform.anchorMax = new Vector2(0f, 1f);
                r.strip.rectTransform.pivot = new Vector2(0f, 0.5f);
                r.strip.rectTransform.sizeDelta = new Vector2(4f, 0f);
                r.name = Text(r.root, "Name", 22f, false, TextAlignmentOptions.MidlineLeft, Color.white);
                r.name.overflowMode = TextOverflowModes.Ellipsis;
                r.name.rectTransform.anchorMin = Vector2.zero;
                r.name.rectTransform.anchorMax = new Vector2(0.50f, 1f);
                r.name.rectTransform.offsetMin = new Vector2(18f, -4f);
                r.name.rectTransform.offsetMax = new Vector2(0f, 4f);
                for (int k = 0; k < 4; k++)
                {
                    r.cells[k] = Text(r.root, "Cell", 22f, false, TextAlignmentOptions.MidlineRight, Color.white);
                    r.cells[k].rectTransform.pivot = new Vector2(1f, 0.5f);
                    r.cells[k].rectTransform.sizeDelta = new Vector2(220f, 34f);
                }
                _rows.Add(r);
            }
            if (!_rows[i].root.gameObject.activeSelf) _rows[i].root.gameObject.SetActive(true);
            return _rows[i];
        }

        private int _half;      // 0 the whole width, 1 the left and 2 the right half of the card

        private void Place(Row r, float y, float h, Color band, Color strip)
        {
            r.root.anchorMin = new Vector2(_half == 2 ? 0.5f : 0f, 1f);
            r.root.anchorMax = new Vector2(_half == 1 ? 0.5f : 1f, 1f);
            const float side = Pad - 4f, mid = 6f;
            float left = _half == 2 ? mid : side, right = _half == 1 ? mid : side;
            r.root.anchoredPosition = new Vector2((left - right) * 0.5f, y);
            r.root.sizeDelta = new Vector2(-left - right, h);
            r.name.rectTransform.anchorMax = new Vector2(_half == 0 ? 0.50f : 0.585f, 1f);
            r.band.color = band;
            r.strip.color = strip;
        }

        private static void Cell(Row r, int i, long number, string text, float x, Color color)
        {
            var c = r.cells[i];
            if (r.shown[i] != number || (text == null && c.text.Length == 0))
            {
                r.shown[i] = number;
                c.text = text ?? number.ToString();
            }
            c.color = color;
            var rt = c.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(x, 0.5f);
            rt.anchoredPosition = Vector2.zero;
        }

        private static void Right(RectTransform rt, float x, float y)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(x, 1f);
            rt.anchoredPosition = new Vector2(0f, y);
        }

        private TMP_Text Text(Transform parent, string name, float size, bool heading, TextAlignmentOptions align, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>();
            var font = _theme != null ? (heading ? _theme.headingFont : _theme.bodyFont) : null;
            if (font != null) t.font = font;
            t.fontSize = size;
            t.alignment = align;
            t.color = color;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            return t;
        }
    }
}
