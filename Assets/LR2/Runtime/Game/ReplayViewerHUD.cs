using LR2.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LR2.Game
{
    /// <summary>
    /// 12-11 full-match replay viewer controls (see ReplayStudio). The normal spectator camera does the watching (mouse /
    /// arrows: follow anyone, V: eye / chase / free, F: free fly, Space: auto director); this adds the transport:
    /// K pause, J / L back / forward 10 s, comma / period slower / faster, Home restart, click the bar to seek.
    /// </summary>
    public class ReplayViewerHUD : MonoBehaviour
    {
        /// <summary>True while Alt is held: SpectatorCamera frees the cursor and ignores mouse look / clicks, so the bar can be clicked.</summary>
        public static bool CursorFree { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { CursorFree = false; Shown = false; }

        /// <summary>True in a full match replay: this bar takes the foot of the screen, so the spectator line stays away and the bot details stand higher.</summary>
        public static bool Shown { get; private set; }
        private static readonly float[] Speeds = { 0.25f, 0.5f, 1f, 2f, 4f };
        private LR2.UI.GameMenuController _menu;
        private TelemetryMatchReplayer _rep;
        private int _speedIdx = 2;
        private bool _paused;
        private GUIStyle _text, _hint;
        private Texture2D _white;

        public static void Create(TelemetryMatchReplayer rep)
        {
            var go = new GameObject("[LR2 Replay Viewer HUD]");
            var hud = go.AddComponent<ReplayViewerHUD>();
            hud._rep = rep;
            Shown = true;
            // start at the speed set in the Replay Studio dialog (nearest step)
            float want = ReplayStudio.Config != null ? ReplayStudio.Config.viewerSpeed : 1f;
            for (int i = 0; i < Speeds.Length; i++)
                if (Mathf.Abs(Speeds[i] - want) < Mathf.Abs(Speeds[hud._speedIdx] - want)) hud._speedIdx = i;
            hud.Apply();
        }

        private void OnDestroy()
        {
            if (_white != null) Destroy(_white);
            CursorFree = false;
            Shown = false;
            Time.timeScale = 1f;
        }

        private void Apply() => Time.timeScale = _paused ? 0f : Speeds[_speedIdx];

        private void Update()
        {
            if (_rep == null) return;
            var kb = Keyboard.current;
            if (kb == null) return;
            if (_menu == null) _menu = FindAnyObjectByType<LR2.UI.GameMenuController>();
            bool menuOpen = _menu != null && _menu.IsPaused;
            CursorFree = !menuOpen && (kb.leftAltKey.isPressed || kb.rightAltKey.isPressed);
            if (menuOpen) return;
            if (kb.kKey.wasPressedThisFrame) { _paused = !_paused; Apply(); }
            if (kb.commaKey.wasPressedThisFrame) { _speedIdx = Mathf.Max(0, _speedIdx - 1); Apply(); }
            if (kb.periodKey.wasPressedThisFrame) { _speedIdx = Mathf.Min(Speeds.Length - 1, _speedIdx + 1); Apply(); }
            if (kb.jKey.wasPressedThisFrame) _rep.SeekTo(_rep.MatchTime - 10f);
            if (kb.lKey.wasPressedThisFrame) _rep.SeekTo(_rep.MatchTime + 10f);
            if (kb.homeKey.wasPressedThisFrame) _rep.SeekTo(_rep.ClipStartT);
            // the pause menu sets the time scale back to 1 when it closes; keep ours (paused or not)
            float want = _paused ? 0f : Speeds[_speedIdx];
            if (!Mathf.Approximately(Time.timeScale, want)) Apply();
        }

        private void OnGUI()
        {
            if (_rep == null || LR2TrailerRig.NoOverlay) return;
            if (_text == null)
            {
                _white = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                _white.SetPixel(0, 0, Color.white);
                _white.Apply();
                _text = new GUIStyle { fontSize = 21, alignment = TextAnchor.MiddleLeft, normal = { textColor = new Color(0.95f, 0.96f, 0.97f).gamma } };
                _hint = new GUIStyle { fontSize = 18, alignment = TextAnchor.MiddleRight, normal = { textColor = new Color(0.78f, 0.8f, 0.83f, 1f).gamma } };
                var theme = Resources.Load<LR2.UI.UITheme>("LR2/UITheme");
                var font = theme != null && theme.bodyFont != null ? theme.bodyFont.sourceFontFile : null;
                if (font != null) { _text.font = font; _hint.font = font; }
            }
            float s = Screen.height / 1080f; // the same letter size on every screen
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(s, s, 1f));
            float w = Screen.width / s, h = 1080f;
            var bar = new Rect((w - 1120f) * 0.5f, h - 50f, 1120f, 10f);
            float u = _rep.ClipDuration > 0f ? Mathf.Clamp01(_rep.ClipElapsed / _rep.ClipDuration) : 0f;
            var old = GUI.color;
            GUI.color = new Color(0.02f, 0.026f, 0.034f, 0.86f);
            GUI.DrawTexture(new Rect(bar.x - 8f, bar.y - 38f, bar.width + 16f, 58f), _white);
            GUI.color = new Color(1f, 1f, 1f, 0.22f);
            GUI.DrawTexture(bar, _white);
            GUI.color = new Color(1f, 0.65f, 0.16f, 0.95f);
            GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * u, bar.height), _white);
            GUI.color = old;
            var e = Event.current;
            if (CursorFree && e != null && e.type == EventType.MouseDown && new Rect(bar.x, bar.y - 6f, bar.width, bar.height + 12f).Contains(e.mousePosition))
            {
                _rep.SeekTo(_rep.ClipStartT + (e.mousePosition.x - bar.x) / bar.width * _rep.ClipDuration);
                e.Use();
            }
            float t = _rep.ClipElapsed, d = _rep.ClipDuration;
            string state = _paused ? "PAUSED" : $"{Speeds[_speedIdx]:0.##}x";
            GUI.Label(new Rect(bar.x, bar.y - 34f, 255f, 30f), $"REPLAY  {Fmt(t)} / {Fmt(d)}   {state}", _text);
            GUI.Label(new Rect(bar.x + bar.width - 870f, bar.y - 34f, 870f, 30f),
                "K PAUSE  ·  J / L 10 S BACK / ON  ·  , / . SPEED  ·  HOME RESTART  ·  ALT + CLICK SEEK  ·  ARROWS FOLLOW  ·  V VIEW  ·  F FREE  ·  F3 DETAILS", _hint);
        }

        private static string Fmt(float s) => $"{Mathf.FloorToInt(s / 60f)}:{s % 60f:00}";
    }
}
