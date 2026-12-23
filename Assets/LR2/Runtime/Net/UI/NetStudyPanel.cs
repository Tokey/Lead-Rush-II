// B320: the screens of the Turing test for two PCs. The playtester gets the question after each round; the proctor
// gets the state of the test, the answers so far, and a line that says whether this round is theirs or the AI's.
using LR2.Core;
using LR2.Game;
using UnityEngine;
using UnityEngine.UI;

namespace LR2.Net
{
    public sealed class NetStudyPanel : MonoBehaviour
    {
        public static NetStudyPanel Instance { get; private set; }

        private int _guess, _confidence, _forRound = -1;
        private GameObject _blocker;
        private float _autoAt = -1f;
        private readonly System.Random _rng = new System.Random(20261218);
        private bool _stylesReady;
        private GUIStyle _panel, _h1, _text, _dim, _button, _buttonOn, _banner;
        private Color _accent = new Color(1f, 0.71f, 0.28f);

        public static NetStudyPanel Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("[LR2 NetStudyPanel]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<NetStudyPanel>();
            return Instance;
        }

        private static bool Active(out NetSession s, out NetStudyPhase phase)
        {
            s = NetSession.Instance;
            phase = NetStudyPhase.Off;
            if (s == null || s.Role == NetRole.Off || !s.Lobby.turing || MatchManager.Instance == null) return false;
            phase = (NetStudyPhase)s.Lobby.phase;
            return phase != NetStudyPhase.Off;
        }

        private void Update()
        {
            bool active = Active(out var s, out var phase);
            bool modal = active && phase != NetStudyPhase.Playing && !NetConsole.Visible && !s.Loading;
            if (modal && _blocker == null)
            {
                // a sheet over the game's own end-of-match screen: it dims it and takes its clicks
                _blocker = new GameObject("[LR2 NetStudyPanel blocker]", typeof(Canvas), typeof(GraphicRaycaster), typeof(Image));
                DontDestroyOnLoad(_blocker);
                var canvas = _blocker.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 29990;
                var img = _blocker.GetComponent<Image>();
                img.color = new Color(0.01f, 0.012f, 0.016f, 0.86f);
                img.raycastTarget = true;
            }
            if (_blocker != null && _blocker.activeSelf != modal) _blocker.SetActive(modal);
            if (!active) { _autoAt = -1f; _forRound = -1; return; } // the next test can begin with the round the last one ended with
            if (modal) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            if (s.Lobby.round != _forRound) { _forRound = s.Lobby.round; _guess = 0; _confidence = 0; _autoAt = -1f; }

            // a scripted run answers by itself, so the whole test can be checked without a person
            var me = s.LocalPlayer;
            if (LR2RunFlags.IsAutomatedRun && phase == NetStudyPhase.Asking && me != null && me.role == NetRoles.Playtester
                && s.StudyAnsweredRound != s.Lobby.round)
            {
                if (_autoAt < 0f) _autoAt = Time.realtimeSinceStartup + 1.0f;
                else if (Time.realtimeSinceStartup >= _autoAt)
                {
                    _autoAt = -1f;
                    s.StudyAnswer(1 + _rng.Next(2), s.Lobby.askConfidence ? 1 + _rng.Next(5) : 0);
                }
            }
        }

        private void Styles()
        {
            if (_stylesReady) return;
            _stylesReady = true;
            var theme = Resources.Load<LR2.UI.UITheme>("LR2/UITheme");
            if (theme != null) _accent = theme.accent;
            Font font = null, heading = null;
            if (theme != null && theme.bodyFont != null) font = theme.bodyFont.sourceFontFile;
            if (theme != null && theme.headingFont != null) heading = theme.headingFont.sourceFontFile;
            if (heading == null) heading = font;
            Color amber = _accent.gamma, onAmber = LR2.UI.LR2UIPolish.OnAmber; // OnGUI takes text colours as shown, not as linear light
            _panel = new GUIStyle { normal = { background = Tex(new Color(0.035f, 0.042f, 0.05f, 0.97f)) }, padding = new RectOffset(34, 34, 26, 26) };
            _text = new GUIStyle { font = font, fontSize = 22, wordWrap = true, normal = { textColor = new Color(1f, 1f, 1f, 0.92f) }, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(4, 4, 4, 4) };
            _dim = new GUIStyle(_text) { fontSize = 18, normal = { textColor = new Color(1f, 1f, 1f, 0.78f) }, alignment = TextAnchor.UpperLeft };
            _h1 = new GUIStyle(_text) { font = heading, fontSize = 38, normal = { textColor = amber } };
            _banner = new GUIStyle(_text) { fontSize = 22, alignment = TextAnchor.MiddleCenter, wordWrap = false };
            var on = Tex(new Color(_accent.r, _accent.g, _accent.b, 0.9f));
            _button = new GUIStyle(_text)
            {
                font = heading, alignment = TextAnchor.MiddleCenter, wordWrap = false,
                normal = { background = Tex(LR2.UI.LR2UIPolish.ButtonFace), textColor = Color.white },
                hover = { background = Tex(new Color(0.23f, 0.24f, 0.25f, 1f)), textColor = Color.white },
                active = { background = on, textColor = onAmber }, margin = new RectOffset(5, 5, 5, 5)
            };
            _buttonOn = new GUIStyle(_button) { normal = { background = on, textColor = onAmber }, hover = { background = on, textColor = onAmber } };
        }

        private static Texture2D Tex(Color c)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, c); t.Apply();
            return t;
        }

        private bool Btn(string label, float width, float height, bool on = false, bool enabled = true)
        {
            bool was = GUI.enabled;
            GUI.enabled = was && enabled;
            bool hit = GUILayout.Button(label, on ? _buttonOn : _button, GUILayout.Width(width), GUILayout.Height(height));
            GUI.enabled = was;
            return hit && enabled;
        }

        private void OnGUI()
        {
            if (!Active(out var s, out var phase) || NetConsole.Visible || s.Loading) return;
            Styles();
            var L = s.Lobby;
            var me = s.LocalPlayer;
            bool tester = me != null && me.role == NetRoles.Playtester;
            float k = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(k, k, 1f));
            float W = Screen.width / k;
            string roundText = "ROUND " + L.round + " OF " + L.rounds;

            if (phase == NetStudyPhase.Playing)
            {
                if (Event.current.type != EventType.Repaint) { GUI.matrix = Matrix4x4.identity; return; }
                string line = roundText;
                if (me != null && me.role == NetRoles.Proctor)
                    line += me.pilot ? "   ·   THE AI PLAYS FOR YOU. KEEP YOUR HANDS ON THE CONTROLS." : "   ·   YOU PLAY THIS ROUND.";
                var r = new Rect(W * 0.5f - 480f, 92f, 960f, 30f);
                float lw = _banner.CalcSize(new GUIContent(line)).x + 40f;
                GUI.Box(new Rect(W * 0.5f - lw * 0.5f, r.y - 2f, lw, 34f), GUIContent.none, _panel);
                GUI.Label(r, line, _banner);
                GUI.matrix = Matrix4x4.identity;
                return;
            }

            var area = new Rect(W * 0.5f - 520f, 210f, 1040f, 640f);
            GUI.Box(area, GUIContent.none, _panel);
            GUILayout.BeginArea(new Rect(area.x + 34f, area.y + 24f, area.width - 68f, area.height - 48f));
            string truth = L.lastTruth == 1 ? "In that round you played against a person." : L.lastTruth == 2 ? "In that round you played against a bot." : null;
            string waits = s.StudyWaits();

            if (tester)
            {
                if (phase == NetStudyPhase.Asking && s.StudyAnsweredRound != L.round)
                {
                    GUILayout.Label(roundText + " IS OVER", _h1);
                    GUILayout.Space(10f);
                    GUILayout.Label("Who was your opponent in this round?", _text);
                    GUILayout.BeginHorizontal();
                    if (Btn("A PERSON", 300f, 84f, _guess == 1)) _guess = 1;
                    if (Btn("A BOT", 300f, 84f, _guess == 2)) _guess = 2;
                    GUILayout.EndHorizontal();
                    if (L.askConfidence)
                    {
                        GUILayout.Space(18f);
                        GUILayout.Label("How sure are you?   1 is a guess, 5 is certain.", _text);
                        GUILayout.BeginHorizontal();
                        for (int i = 1; i <= 5; i++)
                            if (Btn(i.ToString(), 110f, 64f, _confidence == i)) _confidence = i;
                        GUILayout.EndHorizontal();
                    }
                    GUILayout.FlexibleSpace();
                    bool complete = _guess != 0 && (!L.askConfidence || _confidence != 0);
                    if (Btn("SEND ANSWER", 320f, 64f, complete, complete)) s.StudyAnswer(_guess, L.askConfidence ? _confidence : 0);
                }
                else if (phase == NetStudyPhase.Asking)
                {
                    GUILayout.Label(roundText, _h1);
                    GUILayout.Label("Your answer is in. Please wait.", _text);
                }
                else if (phase == NetStudyPhase.Break)
                {
                    GUILayout.Label(roundText + " IS DONE", _h1);
                    if (truth != null) GUILayout.Label(truth, _text);
                    GUILayout.Label(waits ?? (L.manualNext ? "The next round starts when the proctor is ready." : "The next round starts in " + L.phaseLeft + " s."), _text);
                }
                else
                {
                    GUILayout.Label("THE TEST IS OVER", _h1);
                    if (truth != null) GUILayout.Label(truth, _text);
                    GUILayout.Label("Thank you for playing.", _text);
                    GUILayout.FlexibleSpace();
                    if (s.CanEdit && Btn("BACK TO THE LOBBY", 320f, 64f)) s.ReturnToLobby();
                }
            }
            else
            {
                GUILayout.Label(phase == NetStudyPhase.Done ? "THE TEST IS OVER" : roundText, _h1);
                if (phase == NetStudyPhase.Asking) GUILayout.Label(waits ?? "The playtester is answering.", _text);
                else if (phase == NetStudyPhase.Break)
                    GUILayout.Label(waits ?? (L.manualNext ? "Start the next round when both of you are ready." : "The next round starts in " + L.phaseLeft + " s."), _text);
                GUILayout.Space(8f);
                GUILayout.Label(string.IsNullOrEmpty(s.StudySummary) ? "No answers yet." : s.StudySummary, _dim);
                GUILayout.FlexibleSpace();
                GUILayout.BeginHorizontal();
                if (phase == NetStudyPhase.Break && L.manualNext && s.CanStartRound && Btn("START ROUND " + (L.round + 1), 320f, 64f, true, waits == null)) s.StudyNext();
                if (s.CanEdit && Btn(phase == NetStudyPhase.Done ? "BACK TO THE LOBBY" : "STOP THE TEST", 320f, 64f)) s.ReturnToLobby();
                GUILayout.EndHorizontal();
            }
            GUILayout.EndArea();
            GUI.matrix = Matrix4x4.identity;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_blocker != null) Destroy(_blocker);
        }
    }
}
