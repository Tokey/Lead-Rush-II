// B320: the multiplayer screen. Host, join by address, LAN games, the lobby, every network setting and each player's
// network condition. It is drawn with Unity's immediate GUI, so the same screen works in the main menu and over a
// running match (F8).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using LR2.Core;
using LR2.Game;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LR2.Net
{
    public sealed class NetConsole : MonoBehaviour
    {
        public static NetConsole Instance { get; private set; }
        public static bool Visible => Instance != null && Instance._visible;

        private enum Tab { Lobby, Network, Conditions, Turing }

        private bool _visible;
        private Action _onClose;
        private Tab _tab;
        private string _address = "127.0.0.1";
        private string _port = "27500";
        private string _group;
        private int _condPlayer = -1;
        private Vector2 _scrollPlayers, _scrollOptions, _scrollServers, _scrollCond;
        private GameObject _blocker;
        private CursorLockMode _lockBefore;
        private bool _cursorBefore;
        private bool _inMatchWhenOpened;
        private string _hint = "";
        private bool _wasInMatch;
        private float _leaveUntil;
        private bool _leaveSure;
        // fingers: everything that is pressed is larger (units of a 1080 line screen), and lists are dragged
        private static bool Touch => NetCross.Touch;
        private const float TouchButton = 70f, TouchRow = 62f, TouchArrow = 66f;
        private Vector2 _scrollMatch;
        private readonly Drag _dragServers = new Drag(), _dragPlayers = new Drag(), _dragMatch = new Drag(), _dragOptions = new Drag(), _dragCond = new Drag();
        private LR2.UI.GameMenuController _pauseMenu;
        private float _nextMenuLook;

        // styles
        private bool _stylesReady;
        private GUIStyle _panel, _h1, _h2, _label, _dim, _button, _buttonOn, _field, _row, _small, _accentLabel, _value, _valueOff;
        private Texture2D _texPanel, _texRow, _texBtn, _texBtnHover, _texBtnOn, _texField, _texShade, _texLine, _texLeft, _texRight;
        private Color _accent = new Color(1f, 0.71f, 0.28f);

        private const string AddressKey = "LR2.Net.LastAddress";
        private const string PortKey = "LR2.Net.LastPort";

        public static NetConsole Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("[LR2 NetConsole]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<NetConsole>();
            return Instance;
        }

        /// <summary>Opens the screen. <paramref name="onClose"/> runs when the player goes back.</summary>
        public static void Show(Action onClose = null)
        {
            var c = Ensure();
            c._onClose = onClose;
            c.Open();
        }

        private void Awake()
        {
            _address = PlayerPrefs.GetString(AddressKey, "127.0.0.1");
            _port = PlayerPrefs.GetString(PortKey, NetMsg.DefaultPort.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>For the scripted pictures of this screen: shows a page by its number.</summary>
        public void ShowPage(int page) { _tab = (Tab)Mathf.Clamp(page, 0, 3); }

        private static bool InMatch => MatchManager.Instance != null && MatchManager.NetRole != MatchManager.NetMatchRole.Off;

        private void Open()
        {
            if (_visible) return;
            _visible = true;
            _inMatchWhenOpened = InMatch;
            _lockBefore = Cursor.lockState; _cursorBefore = Cursor.visible;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            var s = NetSession.Ensure();
            if (s.Role == NetRole.Off) s.StartBrowse();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            if (_blocker == null)
            {
                // a full-screen sheet above the game's own menus: it dims them and takes their clicks
                _blocker = new GameObject("[LR2 NetConsole blocker]", typeof(Canvas), typeof(GraphicRaycaster), typeof(Image));
                DontDestroyOnLoad(_blocker);
                var canvas = _blocker.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 30000;
                var img = _blocker.GetComponent<Image>();
                img.color = new Color(0.01f, 0.012f, 0.016f, 0.82f);
                img.raycastTarget = true;
            }
            _blocker.SetActive(true);
        }

        public void Close()
        {
            if (!_visible) return;
            _visible = false;
            if (_blocker != null) _blocker.SetActive(false);
            var s = NetSession.Instance;
            if (s != null) s.StopBrowse();
            if (InMatch)
            {
                var mm = MatchManager.Instance;
                bool playing = mm != null && mm.State != MatchState.Ended;
                var menu = FindAnyObjectByType<LR2.UI.GameMenuController>();
                if (playing && (menu == null || !menu.IsPaused)) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
            }
            else if (_inMatchWhenOpened) { Cursor.lockState = _lockBefore; Cursor.visible = _cursorBefore; }
            var cb = _onClose;
            if (!InMatch) { _onClose = null; cb?.Invoke(); }
        }

        private bool _reopen;
        private int _sentWeapon = -2, _sentScope = -2;

        private void Update()
        {
            var s = NetSession.Instance;
            bool active = s != null && s.Role != NetRole.Off;
            bool inMatch = InMatch;
            // the screen closes itself when the map starts and comes back when everyone returns to the lobby
            if (inMatch && !_wasInMatch && _visible) { _visible = false; if (_blocker != null) _blocker.SetActive(false); }
            if (!inMatch && _wasInMatch && active) _reopen = true;
            if (inMatch || !active) _reopen = false;
            if (_reopen && !s.Loading && !LR2RunFlags.IsAutomatedRun
                && UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == LR2Session.MenuScene)
            {
                _reopen = false;
                Open();
            }
            _wasInMatch = inMatch;
            // a session that ended from outside (removed, host gone): the list of LAN games searches again
            if (_visible && s != null && s.Role == NetRole.Off && !s.Browsing && !s.Loading) s.StartBrowse();
            var kb = Keyboard.current;
            if (kb != null && active && inMatch && kb.f8Key.wasPressedThisFrame)
            {
                if (_visible) Close(); else Open();
            }
            if (_visible && inMatch && Cursor.lockState != CursorLockMode.None) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            if (Touch && inMatch && _pauseMenu == null && Time.unscaledTime >= _nextMenuLook)
            {
                _nextMenuLook = Time.unscaledTime + 1f;
                _pauseMenu = FindAnyObjectByType<LR2.UI.GameMenuController>();
            }
        }

        private void DrawPauseButton()
        {
            if (!Touch || !InMatch || _pauseMenu == null || !_pauseMenu.IsPaused) return;
            MakeStyles();
            float k = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(k, k, 1f));
            // top right, clear of the rounded corner
            if (GUI.Button(new Rect(Screen.width / k - 440f, 44f, 340f, 82f), "MULTIPLAYER", _button)) Open();
            GUI.matrix = Matrix4x4.identity;
        }

        /// <summary>A list that a finger drags. A short tap still presses what is under it.</summary>
        private sealed class Drag
        {
            private Rect _view;
            private float _moved;

            public void Begin(ref Vector2 scroll)
            {
                if (!Touch) return;
                var e = Event.current;
                if (e.type == EventType.MouseDown) _moved = 0f;
                if (e.type != EventType.MouseDrag || !_view.Contains(e.mousePosition)) return;
                _moved += Mathf.Abs(e.delta.y);
                if (_moved < 14f) return;
                scroll.y = Mathf.Max(0f, scroll.y - e.delta.y);
                GUIUtility.hotControl = 0; // the button under the finger is not pressed
                e.Use();
            }

            /// <summary>Call right after the scroll view has ended: where it is on the screen.</summary>
            public void End()
            {
                if (Touch && Event.current.type == EventType.Repaint) _view = GUILayoutUtility.GetLastRect();
            }
        }

        // ================================================================ drawing
        private void MakeStyles()
        {
            if (_stylesReady) return;
            _stylesReady = true;
            var theme = Resources.Load<LR2.UI.UITheme>("LR2/UITheme");
            if (theme != null) _accent = theme.accent;
            _texShade = Tex(new Color(0f, 0f, 0f, 0.62f));
            _texLine = Tex(_accent);
            _texPanel = Tex(new Color(0.028f, 0.034f, 0.042f, 0.985f));
            _texRow = Tex(new Color(0.062f, 0.070f, 0.082f, 1f));
            _texBtn = Tex(LR2.UI.LR2UIPolish.ButtonFace);
            _texBtnHover = Tex(new Color(0.23f, 0.24f, 0.25f, 1f));
            _texBtnOn = Tex(new Color(_accent.r, _accent.g, _accent.b, 0.95f));
            _texField = Tex(new Color(0.008f, 0.01f, 0.013f, 1f));
            _texLeft = LR2.UI.LR2Icons.Get("chev-left").texture;
            _texRight = LR2.UI.LR2Icons.Get("chev-right").texture;
            Font font = null, heading = null;
            if (theme != null && theme.bodyFont != null) font = theme.bodyFont.sourceFontFile;
            if (theme != null && theme.headingFont != null) heading = theme.headingFont.sourceFontFile;
            if (heading == null) heading = font;
            // IMGUI takes text colours as they are shown, not as linear light: without the turn to gamma amber came out orange
            Color text = new Color(1f, 1f, 1f, 0.94f), dim = new Color(1f, 1f, 1f, 0.76f), amber = _accent.gamma, onAmber = LR2.UI.LR2UIPolish.OnAmber;
            _panel = new GUIStyle { normal = { background = _texPanel }, padding = new RectOffset(26, 26, 20, 20) };
            _label = new GUIStyle { font = font, fontSize = 20, normal = { textColor = text }, alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Clip, padding = new RectOffset(4, 4, 2, 2) };
            _dim = new GUIStyle(_label) { fontSize = 18, normal = { textColor = dim }, wordWrap = true };
            _small = new GUIStyle(_dim) { fontSize = 18, wordWrap = true, alignment = TextAnchor.UpperLeft };
            _h1 = new GUIStyle(_label) { font = heading, fontSize = 42, normal = { textColor = Color.white } };
            _h2 = new GUIStyle(_label) { font = heading, fontSize = 21, normal = { textColor = amber } };
            _accentLabel = new GUIStyle(_label) { normal = { textColor = amber } };
            _value = new GUIStyle(_label) { alignment = TextAnchor.MiddleCenter, fontSize = 19, normal = { background = _texField, textColor = text } };
            _valueOff = new GUIStyle(_value) { normal = { background = _texField, textColor = dim } };
            _button = new GUIStyle(_label)
            {
                font = heading, fontSize = 18, alignment = TextAnchor.MiddleCenter, normal = { background = _texBtn, textColor = text },
                hover = { background = _texBtnHover, textColor = Color.white }, active = { background = _texBtnOn, textColor = onAmber },
                padding = new RectOffset(12, 12, 6, 6), margin = new RectOffset(3, 3, 3, 3)
            };
            _buttonOn = new GUIStyle(_button) { normal = { background = _texBtnOn, textColor = onAmber }, hover = { background = _texBtnOn, textColor = onAmber } };
            _field = new GUIStyle(_label) { normal = { background = _texField, textColor = Color.white }, focused = { background = _texField, textColor = Color.white }, padding = new RectOffset(10, 10, 6, 6), margin = new RectOffset(3, 3, 3, 3) };
            _row = new GUIStyle { normal = { background = _texRow }, margin = new RectOffset(0, 0, 2, 2), padding = new RectOffset(12, 12, 4, 4) };
            if (Touch)
            {
                _label.fontSize = 23; _dim.fontSize = 21; _small.fontSize = 19; _value.fontSize = _valueOff.fontSize = 23;
                _button.fontSize = _buttonOn.fontSize = 23; _field.fontSize = 26; _field.alignment = TextAnchor.MiddleLeft;
            }
        }

        private static Texture2D Tex(Color c)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, c); t.Apply();
            return t;
        }

        private void OnGUI()
        {
            if (!_visible) { DrawPauseButton(); return; }
            MakeStyles();
            float k = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(k, k, 1f));
            float W = Screen.width / k;
            float w = Mathf.Min(1640f, W - 60f);
            var area = new Rect((W - w) * 0.5f, 60f, w, 960f);
            GUI.DrawTexture(new Rect(0f, 0f, W, 1080f), _texShade); // the title screen shone through beside and behind the panel
            GUI.Box(area, GUIContent.none, _panel);
            GUI.DrawTexture(new Rect(area.x, area.y, area.width, 3f), _texLine);
            GUILayout.BeginArea(new Rect(area.x + 26f, area.y + 18f, area.width - 52f, area.height - 36f));
            var s = NetSession.Ensure();
            GUILayout.BeginHorizontal();
            GUILayout.Label("MULTIPLAYER", _h1, GUILayout.Height(52f));
            GUILayout.FlexibleSpace();
            GUILayout.Label(s.Status ?? "", _dim, GUILayout.Height(52f));
            GUILayout.EndHorizontal();
            if (s.Role == NetRole.Off) DrawHome(s);
            else DrawSession(s);
            GUILayout.EndArea();
            GUI.matrix = Matrix4x4.identity;
        }

        private bool Btn(string text, float width = 0f, bool on = false, bool enabled = true, float height = 40f)
        {
            bool was = GUI.enabled;
            GUI.enabled = was && enabled;
            if (Touch) height = Mathf.Max(height, TouchButton);
            bool hit = width > 0f ? GUILayout.Button(text, on ? _buttonOn : _button, GUILayout.Width(width), GUILayout.Height(height))
                : GUILayout.Button(text, on ? _buttonOn : _button, GUILayout.Height(height));
            GUI.enabled = was;
            return hit;
        }

        /// <summary>"&lt; value &gt;": returns -1, 0 or +1.</summary>
        private int Stepper(string value, float width, bool enabled)
        {
            float arrow = Touch ? TouchArrow : 34f, height = Touch ? TouchRow : 34f;
            var r = GUILayoutUtility.GetRect(width + arrow * 2f, height, _button, GUILayout.Width(width + arrow * 2f), GUILayout.Height(height));
            GUI.Label(new Rect(r.x + arrow, r.y, r.width - arrow * 2f, r.height), value, enabled ? _value : _valueOff);
            bool was = GUI.enabled;
            GUI.enabled = was && enabled;
            int d = 0;
            if (Arrow(new Rect(r.x, r.y, arrow, r.height), _texLeft)) d = -1;
            if (Arrow(new Rect(r.xMax - arrow, r.y, arrow, r.height), _texRight)) d = 1;
            GUI.enabled = was;
            return d;
        }

        private bool Arrow(Rect r, Texture2D icon)
        {
            bool hit = GUI.Button(r, GUIContent.none, _button);
            if (GUI.enabled) GUI.DrawTexture(new Rect(r.center.x - 8f, r.center.y - 8f, 16f, 16f), icon, ScaleMode.ScaleToFit);
            return hit;
        }

        /// <summary>The height of a line with a field or a stepper in it.</summary>
        private static float Row(float pc = 36f) => Touch ? TouchRow : pc;

        // ---------------------------------------------------------------- not connected
        private void DrawHome(NetSession s)
        {
            GUILayout.Space(8f);
            if (!string.IsNullOrEmpty(s.LastLeaveReason)) GUILayout.Label(s.LastLeaveReason, _accentLabel);
            s.BrowsePort = ParsePort();
            GUILayout.BeginHorizontal();

            GUILayout.BeginVertical(GUILayout.Width(560f));
            GUILayout.Label("HOST", _h2);
            GUILayout.Label((NetCross.Phone ? "This phone" : "Your PC") + " runs the match. PCs and phones play together. On the same network the game is found by itself (ports 27500 to 27507, or the port typed here), and your address is shown once you host; over the internet they need your public address and the port forwarded (UDP).", _small);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Port", _label, GUILayout.Width(70f), GUILayout.Height(Row()));
            _port = GUILayout.TextField(_port, 5, _field, GUILayout.Width(Touch ? 170f : 110f), GUILayout.Height(Row()));
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (Btn("HOST A GAME", 270f, true, !s.FairPending, 52f))
            {
                PlayerPrefs.SetString(PortKey, _port);
                s.StopBrowse();
                s.Host(ParsePort());
            }
            // (a phone cannot start a second program, which a fair game and a client bot are)
            if (!NetCross.Phone && Btn(s.FairPending ? "STARTING ..." : "HOST A FAIR GAME", 270f, false, !s.FairPending && !s.Connecting, 52f))
            {
                PlayerPrefs.SetString(PortKey, _port);
                s.HostFair(ParsePort());
            }
            GUILayout.EndHorizontal();
            if (!NetCross.Phone) GUILayout.Label("A fair game runs the server as a second program on this PC and you join it like everyone else, so the host has no head start: your own input takes the same path as the other players'.", _small);
            GUILayout.Space(14f);
            GUILayout.Label("JOIN BY ADDRESS", _h2);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Address", _label, GUILayout.Width(Touch ? 110f : 90f), GUILayout.Height(Row()));
            _address = GUILayout.TextField(_address, 64, _field, GUILayout.Width(Touch ? 440f : 300f), GUILayout.Height(Row()));
            GUILayout.EndHorizontal();
            GUILayout.Label("An address may carry its port, as in 192.168.1.20:27500. Without one the port above is used.", _small);
            if (Btn(s.Connecting ? "CONNECTING ..." : "JOIN", 300f, false, !s.Connecting, 52f)) JoinAddress(s, _address);
            GUILayout.FlexibleSpace();
            GUILayout.Label("Playing as " + NetSession.LocalName + ". The name is the callsign on the title screen.", _small);
            if (Btn("BACK", 200f)) { s.StopBrowse(); Close(); }
            GUILayout.EndVertical();

            GUILayout.Space(40f);
            GUILayout.BeginVertical();
            GUILayout.Label("GAMES ON THIS NETWORK", _h2);
            _dragServers.Begin(ref _scrollServers);
            _scrollServers = GUILayout.BeginScrollView(_scrollServers, GUILayout.Height(640f));
            if (s.Servers.Count == 0) GUILayout.Label("Searching ...  No game answered yet.", _dim);
            foreach (var g in s.Servers)
            {
                GUILayout.BeginHorizontal(_row, GUILayout.Height(Touch ? 80f : 46f));
                GUILayout.Label(g.name, _label, GUILayout.Width(330f));
                GUILayout.Label(g.map, _dim, GUILayout.Width(170f));
                GUILayout.Label(g.players + " / " + g.maxPlayers, _label, GUILayout.Width(80f));
                GUILayout.Label(g.problem ?? (g.inMatch ? "in a match" : "in the lobby"), g.problem != null ? _accentLabel : _dim, GUILayout.Width(Touch ? 170f : 120f));
                GUILayout.Label(g.address + ":" + g.port, _dim, GUILayout.Width(200f));
                GUILayout.FlexibleSpace();
                if (Btn("JOIN", 110f, false, !s.Connecting && g.problem == null, 36f)) JoinAddress(s, g.address + ":" + g.port);
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            _dragServers.End();
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();
        }

        private int ParsePort()
        {
            return int.TryParse(_port, NumberStyles.Integer, CultureInfo.InvariantCulture, out int p) && p > 1023 && p < 65536 ? p : NetMsg.DefaultPort;
        }

        private void JoinAddress(NetSession s, string text)
        {
            string addr = (text ?? "").Trim();
            if (addr.Length == 0) return;
            int port = ParsePort();
            int colon = addr.LastIndexOf(':');
            if (colon > 0 && int.TryParse(addr.Substring(colon + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int p))
            {
                port = p; addr = addr.Substring(0, colon);
            }
            PlayerPrefs.SetString(AddressKey, text.Trim());
            PlayerPrefs.SetString(PortKey, _port);
            s.Join(addr, port);
        }

        // ---------------------------------------------------------------- in a session
        private void DrawSession(NetSession s)
        {
            // "host" on this screen: whoever may change the lobby (the server's own player, or the admin of a server
            // that has no player of its own)
            bool host = s.CanEdit;
            var L = s.Lobby;
            GUILayout.BeginHorizontal();
            if (Btn("LOBBY", 170f, _tab == Tab.Lobby)) _tab = Tab.Lobby;
            if (Btn("NETWORK SETTINGS", 250f, _tab == Tab.Network)) _tab = Tab.Network;
            if (Btn("CONDITIONS", 190f, _tab == Tab.Conditions)) _tab = Tab.Conditions;
            if (LR2Edition.Research && Btn(L.turing ? "TURING TEST  ON" : "TURING TEST", 220f, _tab == Tab.Turing)) _tab = Tab.Turing;
            if (!LR2Edition.Research && _tab == Tab.Turing) _tab = Tab.Lobby;
            GUILayout.FlexibleSpace();
            GUILayout.Label(L.serverName + "   port " + s.Port + (s.Role == NetRole.Host ? "   you are the host" : host ? "   you run this lobby" : ""), _dim, GUILayout.Height(40f));
            GUILayout.EndHorizontal();
            // direct joining, above all from a PC to a phone, needs the address
            if (s.Role == NetRole.Host && s.OwnAddresses.Length > 0 && !L.turing)
            {
                GUILayout.BeginHorizontal();
                GUILayout.FlexibleSpace();
                GUILayout.Label("Friends on your network join  " + s.OwnAddresses + "   port " + s.Port, _accentLabel, GUILayout.Height(26f));
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(6f);
            switch (_tab)
            {
                case Tab.Lobby: DrawLobby(s, L, host); break;
                case Tab.Network: DrawNetwork(s, L, host); break;
                case Tab.Turing: DrawTuring(s, L, host); break;
                default: DrawConditions(s, L, host); break;
            }
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            bool inMatch = InMatch;
            if (inMatch)
            {
                if (Btn(Touch ? "BACK TO THE MATCH" : "BACK TO THE MATCH (F8)", 300f, true, true, 50f)) Close();
                if (host && Btn("END MATCH, BACK TO THE LOBBY", Touch ? 500f : 360f, false, true, 50f)) s.ReturnToLobby();
            }
            else if (host)
            {
                int notReady = 0;
                foreach (var p in L.players) if (p.kind == NetPlayerKind.Human && !p.ready && !p.admin) notReady++;
                string problem = L.turing ? s.StudyProblem() : null;
                string start = L.turing ? "START THE TEST" : "START MATCH";
                if (Btn(notReady == 0 ? start : start + " (" + notReady + " not ready)", 360f, true, !s.Loading && problem == null, 50f)) s.StartMatch();
                if (problem != null) GUILayout.Label(problem, _accentLabel, GUILayout.Height(50f));
            }
            else
            {
                var me = s.LocalPlayer;
                bool ready = me != null && me.ready;
                if (Btn(ready ? "READY  (click to cancel)" : "CLICK WHEN READY", 360f, ready, me != null, 50f) && me != null)
                    s.RequestLobby(!ready, me.team, me.weapon, me.scope);
                if (L.inMatch) GUILayout.Label("A match is running. You will be taken in.", _dim, GUILayout.Height(50f));
            }
            GUILayout.FlexibleSpace();
            string news = L.hostPaused && s.Role == NetRole.Client ? NetCross.HostPausedText : L.notice;
            if (!string.IsNullOrEmpty(news)) GUILayout.Label(news, _accentLabel, GUILayout.Height(50f));
            // B224: a slip of the mouse must not end a match, or a lobby others wait in. The question of the menus would lie under
            // this screen (IMGUI draws last), so the button itself asks and takes the second press. Decided once a frame, at the
            // layout pass: a label that comes or goes between the passes is an error in IMGUI.
            bool asks = InMatch || (s.Role == NetRole.Host && L.players.Count > 1);
            if (Event.current.type == EventType.Layout) _leaveSure = asks && Time.unscaledTime < _leaveUntil;
            string hint = !_leaveSure ? _hint : s.Role == NetRole.Host ? "The game closes for everyone." : "You leave the match. It goes on for the others.";
            if (!string.IsNullOrEmpty(hint)) GUILayout.Label(hint, _dim, GUILayout.Height(50f), GUILayout.MaxWidth(520f));
            if (Btn(_leaveSure ? "SURE? PRESS AGAIN" : s.Role == NetRole.Host ? "CLOSE THE GAME" : "LEAVE", 220f, _leaveSure, true, 50f))
            {
                if (asks && !_leaveSure) { _leaveUntil = Time.unscaledTime + 4f; GUIUtility.ExitGUI(); }
                _leaveUntil = 0f;
                s.Leave();
                if (!InMatch) s.StartBrowse();
            }
            GUILayout.EndHorizontal();
        }

        private static readonly string[] ModeNames = { "1V1 DUEL", "FREE FOR ALL", "TEAM DEATHMATCH" };
        private static readonly string[] TeamNames = { "AUTO", "ALPHA", "BRAVO" };
        private static readonly string[] BotLevels = { "RECRUIT", "REGULAR", "HARDENED", "VETERAN", "GOD", "ADAPTIVE" };

        private void DrawLobby(NetSession s, NetLobby L, bool host)
        {
            bool blindForMe = L.blind && !host;
            GUILayout.BeginHorizontal();

            // ---- players
            GUILayout.BeginVertical(GUILayout.Width(980f));
            GUILayout.Label("PLAYERS  " + L.players.Count + " / " + NetLobby.MaxPlayers, _h2);
            _dragPlayers.Begin(ref _scrollPlayers);
            _scrollPlayers = GUILayout.BeginScrollView(_scrollPlayers, GUILayout.Height(Touch ? 470f : 560f));
            NetPlayer remove = null;
            foreach (var p in L.players)
            {
                bool mine = p.id == s.LocalId;
                GUILayout.BeginHorizontal(_row, GUILayout.Height(Touch ? 72f : 44f));
                GUILayout.Label(p.name + (p.isHost ? "  (host)" : p.admin ? "  (admin)" : ""), mine ? _accentLabel : _label, GUILayout.Width(Touch ? 180f : 250f), GUILayout.Height(36f));
                string kind = blindForMe ? "PLAYER" : p.kind == NetPlayerKind.Human ? (p.phone ? "PHONE" : "PERSON") : p.kind == NetPlayerKind.ServerBot ? "BOT ON SERVER" : "BOT CLIENT";
                GUILayout.Label(kind, _dim, GUILayout.Width(130f));
                if (L.IsTeamMode)
                {
                    bool canTeam = host || mine;
                    int d = Stepper(TeamNames[Mathf.Clamp(p.team, 0, 2)], 70f, canTeam);
                    if (d != 0)
                    {
                        byte t = (byte)((p.team + d + 3) % 3);
                        if (host) { p.team = t; s.MarkLobby(); }
                        else s.RequestLobby(p.ready, t, p.weapon, p.scope);
                    }
                }
                if (p.kind == NetPlayerKind.ServerBot && host)
                {
                    int d = Stepper(BotLevels[Mathf.Clamp(p.difficulty, 0, 5)], Touch ? 90f : 110f, true);
                    if (d != 0) { p.difficulty = (p.difficulty + d + 6) % 6; s.MarkLobby(); }
                }
                else
                {
                    // a bot never waits to be ready: where the bots are hidden, only the own row says it
                    bool say = p.kind == NetPlayerKind.Human && (!blindForMe || mine);
                    GUILayout.Label(say ? (p.ready ? "ready" : "not ready") : "", p.ready ? _label : _dim, GUILayout.Width(100f));
                }
                GUILayout.FlexibleSpace();
                if (!blindForMe && p.kind != NetPlayerKind.ServerBot)
                {
                    GUILayout.Label(p.isHost ? "host" : p.pingMs + " ms", _label, GUILayout.Width(80f));
                    if (!Touch) GUILayout.Label(p.condition != null && !p.condition.IsClean ? p.condition.preset : "", _dim, GUILayout.Width(110f));
                }
                if (host && !p.isHost && Btn("X", 40f, false, true, 32f)) remove = p;
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            _dragPlayers.End();
            if (remove != null) s.Remove(remove.id);
            if (host)
            {
                GUILayout.BeginHorizontal();
                bool room = L.players.Count < NetLobby.MaxPlayers;
                if (Btn("ADD A SERVER BOT", 260f, false, room)) s.AddServerBot();
                if (!NetCross.Phone && Btn("ADD A CLIENT BOT", 240f, false, room)) s.AddClientBot();
                if (Btn("FILL WITH BOTS", 200f, false, room)) s.FillBots();
                GUILayout.EndHorizontal();
                if (!NetCross.Phone) GUILayout.Label("A bot on the server has no lag. A bot as a client is a second copy of the game on this PC: it plays through a real connection, so the CONDITIONS page can give it latency, jitter and loss.", _small);
            }
            GUILayout.EndVertical();

            GUILayout.Space(30f);

            // ---- match
            GUILayout.BeginVertical();
            // with rows for fingers this column is taller than the screen: it scrolls
            if (Touch)
            {
                _dragMatch.Begin(ref _scrollMatch);
                _scrollMatch = GUILayout.BeginScrollView(_scrollMatch, GUILayout.Height(690f));
            }
            GUILayout.Label("MATCH", _h2);
            bool setup = host && !L.inMatch; // map and mode belong to the match that runs: they change in the lobby only
            Line("Map", LR2Session.MapDisplayNames[Mathf.Clamp(L.mapIndex, 0, LR2Session.MapDisplayNames.Length - 1)].Split('-')[0].Trim().ToUpperInvariant(), setup, d => { L.mapIndex = NetCross.StepMap(L, L.mapIndex, d); });
            Line("Mode", ModeNames[Mathf.Clamp(L.mode, 0, 2)], setup, d => { L.mode = (byte)((L.mode + d + 3) % 3); });
            Line("Score to win", L.scoreLimit.ToString(CultureInfo.InvariantCulture), setup, d => { L.scoreLimit = Mathf.Clamp(L.scoreLimit + d * 5, 5, 200); });
            Line("Time limit", (L.timeLimitSeconds / 60f).ToString("0", CultureInfo.InvariantCulture) + " min", setup, d => { L.timeLimitSeconds = Mathf.Clamp(L.timeLimitSeconds + d * 60f, 60f, 3600f); });
            Line("Respawn after", L.respawnDelay.ToString("0", CultureInfo.InvariantCulture) + " s", setup, d => { L.respawnDelay = Mathf.Clamp(L.respawnDelay + d, 0f, 15f); });
            Line("Countdown", L.countdownSeconds.ToString("0", CultureInfo.InvariantCulture) + " s", setup, d => { L.countdownSeconds = Mathf.Clamp(L.countdownSeconds + d, 0f, 15f); });
            Line("Special weapons", LR2Session.SpecialWeaponModeLabels[Mathf.Clamp(L.SpecialMode, 0, 3)], setup && !L.turing, d => { L.specialWeapons = (byte)((L.specialWeapons + d + 4) % 4); });
            GUILayout.Space(10f);
            GUILayout.Label("NETWORK PROFILE", _h2);
            int pi = Mathf.Max(0, Array.IndexOf(NetSettings.PresetNames, L.preset));
            Line("Profile", NetSettings.PresetNames[pi], host, d =>
            {
                int n = NetSettings.PresetNames.Length;
                string name = NetSettings.PresetNames[(pi + d + n) % n];
                if (name != "Custom") L.settings = NetSettings.Preset(name);
                L.preset = name;
            });
            GUILayout.Label(NetSettings.PresetHelp(L.preset), _small);
            Line("Hide who is a bot", L.blind ? "ON" : "OFF", host, d => { L.blind = !L.blind; });
            GUILayout.Space(10f);
            GUILayout.Label("YOUR LOADOUT", _h2);
            var me = s.LocalPlayer;
            if (me != null)
            {
                int wn = LR2Session.WeaponMaxIndexFor(L.SpecialMode) + 1, sn = LR2Session.ScopeNames.Length;
                int wi = me.weapon >= 0 ? me.weapon : LR2Session.SelectedPrimaryWeapon;
                int si = me.scope >= 0 ? me.scope : LR2Session.SelectedPrimaryScope;
                GUILayout.BeginHorizontal();
                GUILayout.Label("Weapon", _label, GUILayout.Width(170f), GUILayout.Height(Row()));
                int d1 = Stepper(LR2Session.AllPrimaryWeaponNames[Mathf.Clamp(wi, 0, wn - 1)], 200f, true);
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                GUILayout.Label("Sight", _label, GUILayout.Width(170f), GUILayout.Height(Row()));
                int d2 = Stepper(LR2Session.ScopeNames[Mathf.Clamp(si, 0, sn - 1)], 200f, true);
                GUILayout.EndHorizontal();
                int nw = (wi + d1 + wn) % wn, ns = (si + d2 + sn) % sn;
                // said once for each change (the first time: this PC's own saved choice)
                if (d1 != 0 || d2 != 0 || ((me.weapon < 0 || me.scope < 0) && (_sentWeapon != nw || _sentScope != ns)))
                {
                    _sentWeapon = nw; _sentScope = ns;
                    s.RequestLobby(me.ready, me.team, nw, ns);
                }
                if (InMatch) GUILayout.Label("A change takes effect in the next match.", _small);
            }
            if (Touch)
            {
                GUILayout.EndScrollView();
                _dragMatch.End();
            }
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();

            void Line(string label, string value, bool can, Action<int> change)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(label, _label, GUILayout.Width(170f), GUILayout.Height(Row()));
                int d = Stepper(value, Touch ? 200f : 230f, can);
                GUILayout.EndHorizontal();
                if (d != 0) { change(d); s.MarkLobby(); }
            }
        }

        // ---------------------------------------------------------------- the Turing test for two PCs
        private static readonly string[] OrderNames = { "PERSON FIRST, THEN IN TURN", "BOT FIRST, THEN IN TURN", "RANDOM, HALF OF EACH", "CUSTOM" };
        private static readonly float[] BreakSteps = { 0f, 3f, 5f, 8f, 10f, 15f, 20f, 30f, 60f };
        private static readonly byte[] ProctorBotArchIds = { (byte)LR2.AI.BotArchetype.HumanFitted, (byte)LR2.AI.BotArchetype.HumanLike, (byte)LR2.AI.BotArchetype.DumbRobotic };
        private static readonly string[] ProctorBotArchNames = { "TOKEY FIT", "HUMAN-LIKE", "DUMB" };

        private void DrawTuring(NetSession s, NetLobby L, bool host)
        {
            bool setup = host && !L.inMatch;
            // the playtester does not see the order or the answers, also when the lobby is theirs
            bool blindPlaytester = L.turing && s.LocalPlayer != null && s.LocalPlayer.role == NetRoles.Playtester;
            bool testOver = (NetStudyPhase)L.phase == NetStudyPhase.Done;
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(760f));
            GUILayout.Label("TURING TEST FOR TWO PCS", _h2);
            GUILayout.Label("One person is the playtester and plays every round. The other is the proctor. In a person round the proctor plays. In a bot round the AI plays the proctor's soldier on the proctor's own PC, through the same connection, and the proctor acts as if playing. After each round the playtester says which it was.", _small);
            GUILayout.Space(8f);
            Line("Test", L.turing ? "ON" : "OFF", setup, d =>
            {
                L.turing = !L.turing;
                if (L.turing) { s.StudyDefaultRoles(); L.blind = true; if (L.mode == 2) L.mode = 0; }
                else foreach (var p in L.players) p.role = NetRoles.Player;
            });
            Line("Rounds", L.rounds.ToString(CultureInfo.InvariantCulture), setup, d => { L.rounds = Mathf.Clamp(L.rounds + d, 1, 40); });
            Line("Round length", L.roundSeconds.ToString("0", CultureInfo.InvariantCulture) + " s", setup, d => { L.roundSeconds = Mathf.Clamp(L.roundSeconds + d * 15f, 15f, 1800f); });
            if (blindPlaytester)
            {
                GUILayout.Label("Round order and proctor bot settings are hidden for playtesters."
                    + (host ? " Set them before you take this role: with RANDOM the order is not known to you either." : "")
                    + (s.Role == NetRole.Host ? " This PC is the server, so its result file holds the truth of every round: do not open it before the test is over." : ""), _small);
            }
            else
            {
                Line("Order of rounds", OrderNames[Mathf.Clamp(L.order, 0, 3)], setup, d => { L.order = (byte)((L.order + d + 4) % 4); });
                if (L.order == (byte)NetStudyOrder.Custom)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("Custom order", _label, GUILayout.Width(230f), GUILayout.Height(36f));
                    if (setup)
                    {
                        string text = GUILayout.TextField(L.orderText ?? "", 40, _field, GUILayout.Width(330f), GUILayout.Height(36f)).ToUpperInvariant();
                        if (text != L.orderText) { L.orderText = text; s.MarkLobby(); }
                    }
                    else GUILayout.Label(L.orderText ?? "", _label);
                    GUILayout.EndHorizontal();
                    GUILayout.Label("P is a person round, B is a bot round. A text shorter than the number of rounds repeats.", _small);
                }
                else if (L.order == (byte)NetStudyOrder.Random) GUILayout.Label("The order is drawn when the test starts. Nobody sees it; the result file holds it.", _small);
            }
            Line("Pause between rounds", L.manualNext ? "PROCTOR STARTS EACH" : L.breakSeconds.ToString("0", CultureInfo.InvariantCulture) + " s", host, d =>
            {
                // the steps of the pause, and one step below the shortest: the proctor starts each round by hand
                int i = L.manualNext ? -1 : 0;
                if (!L.manualNext) for (int k = 0; k < BreakSteps.Length; k++) if (BreakSteps[k] <= L.breakSeconds + 0.01f) i = k;
                i = Mathf.Clamp(i + d, -1, BreakSteps.Length - 1);
                L.manualNext = i < 0;
                if (i >= 0) L.breakSeconds = BreakSteps[i];
            });
            Line("Ask how sure", L.askConfidence ? "ON, 1 TO 5" : "OFF", host, d => { L.askConfidence = !L.askConfidence; });
            Line("Time to answer", L.answerSeconds <= 0f ? "NO LIMIT" : L.answerSeconds.ToString("0", CultureInfo.InvariantCulture) + " s", host, d => { L.answerSeconds = Mathf.Clamp(L.answerSeconds + d * 15f, 0f, 300f); });
            Line("Tell the truth after each answer", L.reveal ? "ON" : "OFF", host, d => { L.reveal = !L.reveal; });
            GUILayout.Space(8f);
            GUILayout.Label("Map, respawn time and countdown come from the LOBBY page; every network setting and each player's condition applies to the rounds. A round always runs its full length. The usual mode is 1V1 DUEL. The server writes one row for each answer to Data/Logs/Multiplayer/(session)/study_(time).csv, beside the folders of the matches.", _small);
            GUILayout.EndVertical();

            GUILayout.Space(30f);
            GUILayout.BeginVertical();
            GUILayout.Label("ROLES", _h2);
            foreach (var p in L.players)
            {
                if (p.kind == NetPlayerKind.ServerBot) continue;
                GUILayout.BeginHorizontal(_row, GUILayout.Height(44f));
                GUILayout.Label(p.name + (p.isHost ? "  (host)" : p.admin ? "  (admin)" : ""), p.id == s.LocalId ? _accentLabel : _label, GUILayout.Width(250f), GUILayout.Height(36f));
                int d = Stepper(NetRoles.Names[Mathf.Clamp(p.role, 0, 2)], 150f, setup && L.turing);
                if (d != 0) { p.role = (byte)((p.role + d + 3) % 3); s.MarkLobby(); }
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                if (p.role != NetRoles.Proctor || p.kind != NetPlayerKind.Human || !host || blindPlaytester) continue;
                // a line of its own: beside the role it is wider than the column. Locked while the test runs, so every round of
                // one test has the same bot
                GUILayout.BeginHorizontal(_row, GUILayout.Height(44f));
                GUILayout.Label("bot rounds", _dim, GUILayout.Width(110f));
                int b = Stepper(BotLevels[Mathf.Clamp(p.difficulty, 0, 5)], 120f, setup);
                if (b != 0) { p.difficulty = (p.difficulty + b + 6) % 6; s.MarkLobby(); }
                int aIdx = Array.IndexOf(ProctorBotArchIds, p.archetype);
                int ad = Stepper(aIdx < 0 ? "OTHER" : ProctorBotArchNames[aIdx], 130f, setup);
                if (ad != 0)
                {
                    int next = aIdx < 0 ? 0 : (aIdx + ad + ProctorBotArchIds.Length) % ProctorBotArchIds.Length;
                    p.archetype = ProctorBotArchIds[next];
                    p.subtype = p.archetype == (byte)LR2.AI.BotArchetype.HumanFitted ? (byte)LR2.AI.HumanBotSubtype.TokeyFit : (byte)0;
                    s.MarkLobby();
                }
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
            }
            GUILayout.Label("PLAYTESTER: plays every round and answers after each. PROCTOR: plays the person rounds; the bot of the level set here plays the proctor's soldier in the bot rounds. PLAYER: takes part, is never replaced and is not asked.", _small);
            if (L.turing)
            {
                string problem = s.StudyRuns ? null : s.StudyProblem();
                if (problem != null) GUILayout.Label(problem, _accentLabel);
                if (s.StudyRuns) GUILayout.Label("The test is running: round " + L.round + " of " + L.rounds + ".", _accentLabel);
                else if (testOver) GUILayout.Label("The test is over.", _accentLabel);
                string waits = s.StudyWaits();
                if (waits != null) GUILayout.Label(waits, _dim);
            }
            if (host && (!blindPlaytester || testOver) && !string.IsNullOrEmpty(s.StudySummary))
            {
                GUILayout.Space(8f);
                GUILayout.Label("ANSWERS", _h2);
                GUILayout.Label(s.StudySummary, _small);
            }
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();

            void Line(string label, string value, bool can, Action<int> change)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(label, _label, GUILayout.Width(300f), GUILayout.Height(36f));
                int d = Stepper(value, 300f, can);
                GUILayout.EndHorizontal();
                if (d != 0) { change(d); s.MarkLobby(); }
            }
        }

        // ---------------------------------------------------------------- every network setting
        private void DrawNetwork(NetSession s, NetLobby L, bool host)
        {
            if (_group == null) foreach (var g in NetSettings.Groups) { _group = g; break; }
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(300f));
            GUILayout.Label("TECHNIQUES", _h2);
            foreach (var g in NetSettings.Groups)
                if (Btn(g.ToUpperInvariant(), 290f, g == _group, true, 40f)) { _group = g; _scrollOptions = Vector2.zero; }
            GUILayout.Space(14f);
            GUILayout.Label("Profile: " + L.preset, _accentLabel);
            GUILayout.Label(host ? "Changes reach every player at once, also during a match. Hold Shift for steps ten times as large."
                : "Only the host can change these. You see the values the match uses.", _small);
            if (host && Btn("BACK TO \"MODERN SHOOTER\"", 290f)) { L.settings = NetSettings.Preset("Modern shooter"); L.preset = "Modern shooter"; s.MarkLobby(); }
            GUILayout.EndVertical();
            GUILayout.Space(20f);
            GUILayout.BeginVertical();
            _dragOptions.Begin(ref _scrollOptions);
            _scrollOptions = GUILayout.BeginScrollView(_scrollOptions, GUILayout.Height(Touch ? 640f : 690f));
            bool shift = Keyboard.current != null && (Keyboard.current.leftShiftKey.isPressed || Keyboard.current.rightShiftKey.isPressed);
            foreach (var o in NetSettings.Options)
            {
                if (o.Info.Group != _group) continue;
                GUILayout.BeginVertical(_row);
                GUILayout.BeginHorizontal(GUILayout.Height(36f));
                GUILayout.Label(o.Info.Label, _label, GUILayout.Width(420f), GUILayout.Height(36f));
                if (DrawValue(L.settings, o.Field, o.Info.Min, o.Info.Max, o.Info.Step, host, shift))
                {
                    L.preset = "Custom";
                    s.MarkLobby();
                }
                GUILayout.EndHorizontal();
                if (!string.IsNullOrEmpty(o.Info.Help)) GUILayout.Label(o.Info.Help, _small);
                GUILayout.EndVertical();
            }
            GUILayout.EndScrollView();
            _dragOptions.End();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        /// <summary>A switch, a list or a number for one field. Returns true when the value changed.</summary>
        private bool DrawValue(object target, FieldInfo f, float min, float max, float step, bool can, bool big)
        {
            var t = f.FieldType;
            object v = f.GetValue(target);
            if (t == typeof(bool))
            {
                bool b = (bool)v;
                if (Btn(b ? "ON" : "OFF", 110f, b, can, 32f)) { f.SetValue(target, !b); return true; }
                return false;
            }
            if (t.IsEnum)
            {
                var names = Enum.GetNames(t);
                int i = Array.IndexOf(names, v.ToString());
                int d = Stepper(Nice(names[Mathf.Max(0, i)]), 300f, can);
                if (d == 0) return false;
                f.SetValue(target, Enum.Parse(t, names[(i + d + names.Length) % names.Length]));
                return true;
            }
            if (t == typeof(int))
            {
                int n = (int)v;
                int d = Stepper(n.ToString(CultureInfo.InvariantCulture), 300f, can);
                if (d == 0) return false;
                float st = Mathf.Max(1f, step) * (big ? 10f : 1f);
                f.SetValue(target, (int)Mathf.Clamp(n + d * st, min, max));
                return true;
            }
            if (t == typeof(float))
            {
                float x = (float)v;
                int d = Stepper(x.ToString("0.###", CultureInfo.InvariantCulture), 300f, can);
                if (d == 0) return false;
                float st = (step > 0f ? step : 1f) * (big ? 10f : 1f);
                float nv = Mathf.Clamp(Mathf.Round((x + d * st) / (step > 0f ? step : 1f)) * (step > 0f ? step : 1f), min, max);
                f.SetValue(target, nv);
                return true;
            }
            GUILayout.Label(Convert.ToString(v, CultureInfo.InvariantCulture), _label);
            return false;
        }

        /// <summary>"LagDifference" to "Lag difference".</summary>
        private static string Nice(string name)
        {
            var sb = new System.Text.StringBuilder(name.Length + 6);
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (i > 0 && char.IsUpper(c) && !char.IsUpper(name[i - 1])) { sb.Append(' '); sb.Append(char.ToLowerInvariant(c)); }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        // ---------------------------------------------------------------- each player's simulated network
        private struct LinkRow
        {
            public string field, label, help;
            public float min, max, step;
        }

        private static readonly LinkRow[] LinkRows =
        {
            new LinkRow { field = "delayMs", label = "Latency, ms (one way)", help = "Every packet waits this long. The ping grows by the sum of both directions.", min = 0, max = 2000, step = 5 },
            new LinkRow { field = "jitterMs", label = "Jitter, ms", help = "How much the latency varies from packet to packet.", min = 0, max = 500, step = 1 },
            new LinkRow { field = "jitterShape", label = "Jitter shape", help = "Normal is even; Pareto has rare long delays, like a busy home network.", min = 0, max = 0, step = 0 },
            new LinkRow { field = "jitterCorrelation", label = "Jitter follows the last value", help = "0: each packet on its own. Near 1: the delay drifts slowly.", min = 0, max = 0.99f, step = 0.05f },
            new LinkRow { field = "lossPercent", label = "Packet loss, %", help = "Share of packets that never arrive. Reliable messages are sent again instead.", min = 0, max = 90, step = 0.5f },
            new LinkRow { field = "lossModel", label = "Loss pattern", help = "Random, or in bursts (several packets in a row).", min = 0, max = 0, step = 0 },
            new LinkRow { field = "burstLength", label = "Burst length, packets", help = "Mean number of packets lost in a row with the burst pattern.", min = 1, max = 50, step = 1 },
            new LinkRow { field = "duplicatePercent", label = "Doubled packets, %", help = "Share of packets that arrive twice.", min = 0, max = 50, step = 0.5f },
            new LinkRow { field = "reorderPercent", label = "Out of order, %", help = "Share of packets held back so later ones overtake them.", min = 0, max = 50, step = 0.5f },
            new LinkRow { field = "reorderMs", label = "Held back by, ms", help = "How long an out-of-order packet waits.", min = 0, max = 500, step = 5 },
            new LinkRow { field = "rateKbps", label = "Rate limit, kbit/s", help = "0 means no limit. Packets over the limit queue up, then drop.", min = 0, max = 10000, step = 16 },
            new LinkRow { field = "spikeEverySeconds", label = "Lag spike every, s", help = "0 means none. During a spike nothing passes.", min = 0, max = 120, step = 1 },
            new LinkRow { field = "spikeMs", label = "Spike length, ms", help = "Everything held during the spike arrives together when it ends.", min = 0, max = 5000, step = 50 },
        };

        private void DrawConditions(NetSession s, NetLobby L, bool host)
        {
            if (L.blind && !host) { GUILayout.Label("The host has hidden the network conditions for this session.", _dim); return; }
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(330f));
            GUILayout.Label("PLAYER", _h2);
            NetPlayer sel = null;
            foreach (var p in L.players)
            {
                if (p.kind == NetPlayerKind.ServerBot) continue;
                if (_condPlayer < 0) _condPlayer = p.id;
                if (p.id == _condPlayer) sel = p;
                if (Btn(p.name + (p.isHost ? " (host)" : ""), 320f, p.id == _condPlayer, true, 38f)) { _condPlayer = p.id; sel = p; }
            }
            GUILayout.Space(10f);
            GUILayout.Label("The host's PC shapes each player's packets on the way in and on the way out, so a condition needs nothing installed on the other PC. A bot on the server has no connection and so no condition.", _small);
            GUILayout.EndVertical();
            GUILayout.Space(20f);
            GUILayout.BeginVertical();
            if (sel == null) { GUILayout.Label("No player chosen.", _dim); GUILayout.EndVertical(); GUILayout.EndHorizontal(); return; }
            var c = sel.condition ?? (sel.condition = new NetCondition());
            bool shift = Keyboard.current != null && (Keyboard.current.leftShiftKey.isPressed || Keyboard.current.rightShiftKey.isPressed);
            bool changed = false;
            GUILayout.BeginHorizontal();
            GUILayout.Label("Condition", _h2, GUILayout.Width(170f));
            int pi = Mathf.Max(0, Array.IndexOf(NetCondition.PresetNames, c.preset));
            int pd = Stepper(NetCondition.PresetNames[pi], 200f, host);
            if (pd != 0)
            {
                int n = NetCondition.PresetNames.Length;
                string name = NetCondition.PresetNames[(pi + pd + n) % n];
                if (name == "Custom") c.preset = name;
                else { sel.condition = NetCondition.Preset(name); c = sel.condition; }
                s.MarkLobby();
            }
            GUILayout.Label(sel.isHost ? "The host has no connection: only the input delay applies." : c.Summary() + "   measured ping " + sel.pingMs + " ms, loss "
                + sel.lossPercent.ToString("0.#", CultureInfo.InvariantCulture) + " %", _dim, GUILayout.Height(Touch ? 70f : 32f));
            GUILayout.FlexibleSpace();
            if (host && Btn("GIVE THIS TO EVERY CLIENT", Touch ? 450f : 320f, false, !sel.isHost, 34f))
            {
                foreach (var p in L.players)
                    if (p != sel && p.peer >= 0) p.condition = c.Clone();
                s.MarkLobby();
            }
            GUILayout.EndHorizontal();

            _dragCond.Begin(ref _scrollCond);
            _scrollCond = GUILayout.BeginScrollView(_scrollCond, GUILayout.Height(Touch ? 580f : 640f));
            GUILayout.BeginHorizontal(_row, GUILayout.Height(36f));
            GUILayout.Label("Input delay, ms (on the player's own PC)", _label, GUILayout.Width(420f), GUILayout.Height(36f));
            changed |= DrawValue(c, typeof(NetCondition).GetField("inputDelayMs"), 0f, 500f, 5f, host, shift);
            GUILayout.EndHorizontal();
            if (!sel.isHost)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("", _label, GUILayout.Width(420f), GUILayout.Height(36f));
                GUILayout.Label("TO THE SERVER", _h2, GUILayout.Width(380f));
                GUILayout.Label("FROM THE SERVER", _h2, GUILayout.Width(380f));
                GUILayout.EndHorizontal();
                foreach (var row in LinkRows)
                {
                    var f = typeof(NetLink).GetField(row.field);
                    if (f == null) continue;
                    GUILayout.BeginVertical(_row);
                    GUILayout.BeginHorizontal(GUILayout.Height(36f));
                    GUILayout.Label(row.label, _label, GUILayout.Width(420f), GUILayout.Height(36f));
                    GUILayout.BeginHorizontal(GUILayout.Width(380f));
                    changed |= DrawValue(c.up, f, row.min, row.max, row.step, host, shift);
                    GUILayout.EndHorizontal();
                    GUILayout.BeginHorizontal(GUILayout.Width(380f));
                    changed |= DrawValue(c.down, f, row.min, row.max, row.step, host, shift);
                    GUILayout.EndHorizontal();
                    GUILayout.EndHorizontal();
                    GUILayout.Label(row.help, _small);
                    GUILayout.EndVertical();
                }
            }
            GUILayout.EndScrollView();
            _dragCond.End();
            if (changed) { c.preset = "Custom"; s.MarkLobby(); }
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_blocker != null) Destroy(_blocker);
        }
    }
}
