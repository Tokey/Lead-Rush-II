using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using LR2.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LR2.World
{
    /// <summary>
    /// The measured part of <see cref="LR2UiTour"/> (user 12-22: "Make sure all ui texts are perfectly readable. Menu, ingame,
    /// allmodes."): <c>-lr2UiAudit</c> writes one line for every visible text of every screen to uitour/text.tsv: size in units of
    /// a 1080 high screen, contrast, cut or not, letters the font does not have, texts it covers.
    /// The contrast is taken from pictures. A plain white and then a plain black sheet stand behind the whole interface in place
    /// of the scene, which no map can be brighter or darker than, each once with the texts and once without them. What the texts change
    /// gives their letters; the letters are compared with the pixels right around them, so a plate or a dark rim counts and
    /// nothing has to be guessed. <c>-lr2UiAuditFast</c> instead leaves the contrast out (0), for large screens. OnGUI texts cannot be listed; their styles are written with size and colours instead.
    /// </summary>
    public sealed class LR2UiTextAudit
    {
        private readonly StringBuilder _out = new StringBuilder("screen\ttext\tpath\tfont\tsize\tauto\twhite\tblack\talpha\tcut\tmissing\tcovers\n");
        private readonly HashSet<string> _styles = new HashSet<string>();
        private readonly List<TMP_Text> _texts = new List<TMP_Text>();
        private readonly string _path;
        private GameObject _sheet;
        private Image _sheetImage;

        public static bool Wanted => LR2RunFlags.HasFlag("-lr2UiAudit") || LR2RunFlags.HasFlag("-lr2UiAuditFast");

        public LR2UiTextAudit(string dir) => _path = Path.Combine(dir, "text.tsv");

        private void Sheet(bool on, Color c)
        {
            if (_sheet == null)
            {
                _sheet = new GameObject("[UiAudit sheet]", typeof(Canvas));
                Object.DontDestroyOnLoad(_sheet);
                var canvas = _sheet.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = -32000;
                _sheetImage = new GameObject("Fill", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                _sheetImage.transform.SetParent(_sheet.transform, false);
                _sheetImage.raycastTarget = false;
                _sheetImage.rectTransform.anchorMin = Vector2.zero;
                _sheetImage.rectTransform.anchorMax = Vector2.one;
                _sheetImage.rectTransform.offsetMin = _sheetImage.rectTransform.offsetMax = Vector2.zero;
            }
            _sheet.SetActive(on);
            _sheetImage.color = c;
        }

        private static float Alpha(TMP_Text t)
        {
            float a = t.color.a;
            for (var tr = t.transform; tr != null; tr = tr.parent)
                if (tr.TryGetComponent<CanvasGroup>(out var g)) { a *= g.alpha; if (g.ignoreParentGroups) break; }
            return a;
        }

        private void Cull(bool hide)
        {
            foreach (var t in _texts)
            {
                if (t == null) continue;
                foreach (var r in t.GetComponentsInChildren<CanvasRenderer>(true))
                    if (r.transform == t.transform || r.GetComponent<TMP_SubMeshUI>() != null) { r.cull = hide; r.SetAlpha(hide ? 0f : 1f); } // both: the compass writes the alpha in every frame, a scroll view writes the cull
            }
        }

        private static float[] Grab(out int w, out int h)
        {
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            w = tex.width; h = tex.height;
            var px = tex.GetPixels32();
            Object.Destroy(tex);
            var lum = new float[px.Length];
            for (int i = 0; i < px.Length; i++) lum[i] = 0.2126f * Lin[px[i].r] + 0.7152f * Lin[px[i].g] + 0.0722f * Lin[px[i].b];
            return lum;
        }

        private static readonly float[] Lin = MakeLin();
        private static float[] MakeLin()
        {
            var l = new float[256];
            for (int i = 0; i < 256; i++) l[i] = Mathf.GammaToLinearSpace(i / 255f);
            return l;
        }

        private struct Seen
        {
            public TMP_Text text;
            public Rect px;
            public float alpha, size;
            public string cut, missing;
        }

        public IEnumerator Measure(string screen)
        {
            float unit = Screen.height / 1080f;
            _texts.Clear();
            var seen = new List<Seen>();
            foreach (var t in Object.FindObjectsByType<TextMeshProUGUI>(FindObjectsSortMode.None))
            {
                if (!t.isActiveAndEnabled || string.IsNullOrWhiteSpace(t.text)) continue;
                var canvas = t.canvas;
                if (canvas == null || !canvas.isActiveAndEnabled) continue;
                float a = Alpha(t);
                if (a < 0.3f) continue;
                if (Look(t, a, unit, out var s)) { seen.Add(s); _texts.Add(t); }
            }
            var shots = new float[4][];
            int w = 0, h = 0;
            bool fast = LR2RunFlags.HasFlag("-lr2UiAuditFast");
            for (int i = 0; i < 4 && !fast; i++)
            {
                Sheet(true, i < 2 ? Color.white : Color.black);
                Cull(i % 2 == 1);
                yield return new WaitForEndOfFrame();
                Cull(i % 2 == 1);
                yield return new WaitForEndOfFrame();
                shots[i] = Grab(out w, out h);
            }
            if (!fast) { Cull(false); Sheet(false, Color.black); }
            for (int i = 0; i < seen.Count; i++)
            {
                var s = seen[i];
                if (s.text == null) continue; // gone while the four pictures were taken
                float white = 0f, black = 0f;
                if (!fast) Contrast(shots, w, h, s.px, unit, out white, out black);
                string covers = "";
                for (int k = i + 1; k < seen.Count; k++)
                {
                    if (seen[k].text == null) continue;
                    float ox = Mathf.Min(s.px.xMax, seen[k].px.xMax) - Mathf.Max(s.px.xMin, seen[k].px.xMin);
                    float oy = Mathf.Min(s.px.yMax, seen[k].px.yMax) - Mathf.Max(s.px.yMin, seen[k].px.yMin);
                    if (ox > 3f * unit && oy > 3f * unit) covers += Clean(seen[k].text.text, 24) + "; ";
                }
                Row(screen, Clean(s.text.text, 60), PathOf(s.text.transform), s.text.font != null ? s.text.font.name : "-", s.size,
                    s.text.enableAutoSizing ? s.text.fontSizeMax.ToString("0.#", CultureInfo.InvariantCulture) : "", white, black, s.alpha, s.cut, s.missing, covers);
            }
            Styles(screen);
            File.WriteAllText(_path, _out.ToString());
        }

        private void Row(string screen, string text, string path, string font, float size, string auto, float white, float black, float alpha, string cut, string missing, string covers)
        {
            string N(float f) => f.ToString("0.0", CultureInfo.InvariantCulture);
            _out.Append(screen).Append('\t').Append(text).Append('\t').Append(path).Append('\t').Append(font).Append('\t').Append(N(size)).Append('\t').Append(auto).Append('\t')
                .Append(N(white)).Append('\t').Append(N(black)).Append('\t').Append(N(alpha)).Append('\t').Append(cut).Append('\t').Append(missing).Append('\t').Append(covers).Append('\n');
        }

        private static string Clean(string s, int max)
        {
            var sb = new StringBuilder();
            bool tag = false;
            foreach (char c in s)
            {
                if (c == '<') tag = true;
                if (!tag) sb.Append(c == '\n' || c == '\t' || c == '\r' ? ' ' : c);
                if (c == '>') tag = false;
            }
            return sb.Length > max ? sb.ToString(0, max) : sb.ToString();
        }

        private static string PathOf(Transform t)
        {
            string p = t.name;
            for (int i = 0; i < 3 && t.parent != null; i++) { t = t.parent; p = t.name + "/" + p; }
            return p;
        }

        private static bool Look(TMP_Text t, float alpha, float unit, out Seen s)
        {
            s = new Seen { text = t, alpha = alpha };
            var info = t.textInfo;
            float min = float.MaxValue, x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            int shown = 0;
            string missing = "";
            for (int i = 0; i < info.characterCount && i < info.characterInfo.Length; i++)
            {
                var c = info.characterInfo[i];
                if (!char.IsWhiteSpace(c.character) && t.font != null && !t.font.HasCharacter(c.character, true, true) && missing.IndexOf(c.character) < 0) missing += c.character;
                if (!c.isVisible) continue;
                shown++;
                min = Mathf.Min(min, c.pointSize);
                Vector3 a = t.transform.TransformPoint(c.bottomLeft), b = t.transform.TransformPoint(c.topRight);
                x0 = Mathf.Min(x0, a.x); y0 = Mathf.Min(y0, a.y); x1 = Mathf.Max(x1, b.x); y1 = Mathf.Max(y1, b.y);
            }
            if (shown == 0)
            {
                // a box lower than a line hides the whole text: the worst cut of all
                var corners = new Vector3[4];
                t.rectTransform.GetWorldCorners(corners);
                if (corners[2].x < 0f || corners[0].x > Screen.width || corners[2].y < 0f || corners[0].y > Screen.height) return false;
                s.px = Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
                s.cut = "ALL";
                return !Clipped(t, s.px, out _);
            }
            if (x1 < 0f || y1 < 0f || x0 > Screen.width || y0 > Screen.height) return false;
            s.px = Rect.MinMaxRect(x0, y0, x1, y1);
            if (Clipped(t, s.px, out bool part)) return false;
            s.size = min * t.transform.lossyScale.y / unit;
            s.missing = missing;
            bool cut = t.isTextTruncated || (t.overflowMode == TextOverflowModes.Ellipsis && t.isTextOverflowing);
            bool off = x0 < -1f || y0 < -1f || x1 > Screen.width + 1f || y1 > Screen.height + 1f;
            bool wide = false;
            // letters outside of the button or box they belong to
            var box = t.transform.parent != null ? t.transform.parent.GetComponent<Selectable>() : null;
            if (box != null)
            {
                var corners = new Vector3[4];
                ((RectTransform)box.transform).GetWorldCorners(corners);
                wide = x0 < corners[0].x - 1f || x1 > corners[2].x + 1f || y0 < corners[0].y - 1f || y1 > corners[2].y + 1f;
            }
            s.cut = cut ? "CUT" : off ? "OFF SCREEN" : wide ? "OUT OF BOX" : part ? "scrolled" : "";
            return true;
        }

        /// <summary>True when a scroll view hides the text; <paramref name="part"/> when it hides a part of it.</summary>
        private static bool Clipped(TMP_Text t, Rect r, out bool part)
        {
            part = false;
            var corners = new Vector3[4];
            for (var p = t.transform.parent; p != null; p = p.parent)
            {
                if (!p.TryGetComponent<RectMask2D>(out var m) || !m.isActiveAndEnabled) continue;
                ((RectTransform)p).GetWorldCorners(corners);
                float in_ = Mathf.Min(r.yMax, corners[2].y) - Mathf.Max(r.yMin, corners[0].y);
                if (in_ < r.height * 0.5f) return true;
                if (in_ < r.height - 1f) part = true;
            }
            return false;
        }

        private static void Contrast(float[][] shots, int w, int h, Rect r, float unit, out float white, out float black)
        {
            white = black = 1f;
            int pad = Mathf.CeilToInt(4f * unit);
            int x0 = Mathf.Clamp((int)r.xMin - pad, 0, w - 1), x1 = Mathf.Clamp((int)r.xMax + pad, 0, w - 1);
            int y0 = Mathf.Clamp((int)r.yMin - pad, 0, h - 1), y1 = Mathf.Clamp((int)r.yMax + pad, 0, h - 1);
            int bw = x1 - x0 + 1, bh = y1 - y0 + 1;
            if (bw < 3 || bh < 3) return;
            // the letters: light ones show best over the black sheet, dark ones over the white one
            float best = 0f; int pass = 0; bool light = true;
            for (int p = 0; p < 2; p++)
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        int i = y * w + x;
                        float d = Mathf.Sqrt(shots[p * 2][i]) - Mathf.Sqrt(shots[p * 2 + 1][i]);
                        // over white a darker change is a rim or the letter itself; the letter wins only when nothing light is found
                        float v = d > 0f ? d : p == 0 ? -d * 0.35f : -d;
                        if (v > best) { best = v; pass = p; light = d > 0f; }
                    }
            if (best < 0.02f) return;
            var core = new bool[bw * bh];
            float top = 0f;
            for (int y = 0; y < bh; y++)
                for (int x = 0; x < bw; x++)
                {
                    int i = (y + y0) * w + x + x0;
                    float d = Mathf.Sqrt(shots[pass * 2][i]) - Mathf.Sqrt(shots[pass * 2 + 1][i]);
                    top = Mathf.Max(top, light ? d : -d);
                }
            for (int y = 0; y < bh; y++)
                for (int x = 0; x < bw; x++)
                {
                    int i = (y + y0) * w + x + x0;
                    float d = Mathf.Sqrt(shots[pass * 2][i]) - Mathf.Sqrt(shots[pass * 2 + 1][i]);
                    core[y * bw + x] = (light ? d : -d) > top * 0.7f;
                }
            int near = Mathf.Max(1, Mathf.RoundToInt(unit)), far = near + Mathf.Max(1, Mathf.RoundToInt(unit));
            var fg = new List<float>[] { new List<float>(), new List<float>() };
            var bg = new List<float>[] { new List<float>(), new List<float>() };
            var rim = new List<float>[] { new List<float>(), new List<float>() }; // the pixels that touch the letter: a thin dark rim is only there
            for (int y = 0; y < bh; y++)
                for (int x = 0; x < bw; x++)
                {
                    int i = (y + y0) * w + x + x0;
                    if (core[y * bw + x]) { fg[0].Add(shots[0][i]); fg[1].Add(shots[2][i]); continue; }
                    int nearest = 99;
                    for (int dy = -far; dy <= far; dy++)
                        for (int dx = -far; dx <= far; dx++)
                        {
                            int xx = x + dx, yy = y + dy;
                            if (xx < 0 || yy < 0 || xx >= bw || yy >= bh || !core[yy * bw + xx]) continue;
                            nearest = Mathf.Min(nearest, Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)));
                        }
                    if (nearest <= near) { rim[0].Add(shots[0][i]); rim[1].Add(shots[2][i]); }
                    else if (nearest <= far) { bg[0].Add(shots[0][i]); bg[1].Add(shots[2][i]); }
                }
            if (fg[0].Count == 0 || bg[0].Count == 0) return;
            float[] res = new float[2];
            for (int p = 0; p < 2; p++)
            {
                fg[p].Sort(); bg[p].Sort();
                float f = fg[p][fg[p].Count / 2];
                float b = bg[p][Mathf.Clamp((int)(bg[p].Count * (light ? 0.8f : 0.2f)), 0, bg[p].Count - 1)];
                res[p] = (Mathf.Max(f, b) + 0.05f) / (Mathf.Min(f, b) + 0.05f);
                if (light ? f < b : f > b) res[p] = 1f;
                if (rim[p].Count > 0)
                {
                    rim[p].Sort();
                    float e = rim[p][rim[p].Count / 2];
                    if (light ? f > e : f < e) res[p] = Mathf.Max(res[p], (Mathf.Max(f, e) + 0.05f) / (Mathf.Min(f, e) + 0.05f));
                }
            }
            white = res[0];
            black = res[1];
        }

        // ------------------------------------------------------------------ OnGUI
        private void Styles(string screen)
        {
            foreach (var m in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                var type = m.GetType();
                if (type.Namespace == null || !type.Namespace.StartsWith("LR2")) continue;
                foreach (var f in type.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public))
                {
                    if (f.FieldType != typeof(GUIStyle)) continue;
                    if (!(f.GetValue(m) is GUIStyle st) || st.fontSize <= 0 || !_styles.Add(type.Name + f.Name)) continue;
                    Row(screen, "(OnGUI style) #" + ColorUtility.ToHtmlStringRGBA(st.normal.textColor), type.Name + "." + f.Name, st.font != null ? st.font.name : "DEFAULT FONT",
                        st.fontSize, "", 0f, 0f, st.normal.textColor.a, "", "", "");
                }
            }
        }
    }
}
