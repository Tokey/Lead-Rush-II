using System.Collections.Generic;
using LR2.AI;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.World;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LR2.UI
{
    /// <summary>
    /// The text chat: its box, the player's own line (T), squad orders by chat ("flank", "hold", "push", "flag") and the calls of the
    /// capture tower. What the bots write is in TacticalChatSystem.Bots.cs and UI/Chat.
    /// </summary>
    public partial class TacticalChatSystem : MonoBehaviour
    {
        private struct ChatEntry
        {
            public string sender;
            public Color color;
            public string body;
            public float time;
        }

        private struct QueuedMsg
        {
            public float postAt;
            public string sender;
            public Color color;
            public string body;
        }

        private readonly List<ChatEntry> _history = new List<ChatEntry>(8);
        private readonly List<QueuedMsg> _pending = new List<QueuedMsg>(8);
        private readonly List<TMP_Text> _lines = new List<TMP_Text>(5);

        private CanvasGroup _group;
        private CanvasGroup _inputGroup;
        private TMP_Text _inputText;
        private TMP_Text _hintText;
        private SoldierController _playerSoldier;
        private Combatant _playerCombatant;

        private bool _typing;
        private string _draft = "";
        private float _lastActivityAt = -20f;
        private float _nextContestedCall;
        private int _acks;
        private string _lastZoneName;
        private FlagZoneController.ZoneState _lastZoneState = FlagZoneController.ZoneState.Idle;

        private const int MaxVisibleLines = 5;

        public static TacticalChatSystem Mount(Transform hudParent)
        {
            var go = new GameObject("TacticalChatRoom", typeof(RectTransform));
            go.transform.SetParent(hudParent, false);
            var chat = go.AddComponent<TacticalChatSystem>();
            chat.BuildUI((RectTransform)go.transform);
            return chat;
        }

        /// <summary>The live chat feed in this scene (the LLM commanders call their plans here: CallPlan).</summary>
        public static TacticalChatSystem Instance { get; private set; }

        /// <summary>B322: true while the player types a chat line (the order wheel stays shut).</summary>
        public static bool IsTyping => Instance != null && Instance._typing;

        /// <summary>The frame in which Escape closed the line: the same press must not open the pause menu too.</summary>
        public static int ClosedFrame { get; private set; } = -1;

        /// <summary>The end of the match took an open line away: the Enter meant for it comes a moment later and is not for the end screen.</summary>
        public static bool EnterStillComing => Time.unscaledTime < s_lineCutAt + 2.5f;
        private static float s_lineCutAt = -100f;

        private void OnEnable()
        {
            Instance = this;
            GameEvents.Killed += OnKilled;
            GameEvents.MatchStateChanged += OnMatchStateChanged;
            SquadOrders.Called += OnSquadCalled;
            ListenForChat(true);
            if (Keyboard.current != null) Keyboard.current.onTextInput += OnTextInputChar;
        }

        private void OnDisable()
        {
            if (Instance == this) Instance = null;
            GameEvents.Killed -= OnKilled;
            GameEvents.MatchStateChanged -= OnMatchStateChanged;
            SquadOrders.Called -= OnSquadCalled;
            ListenForChat(false);
            if (Keyboard.current != null) Keyboard.current.onTextInput -= OnTextInputChar;
            if (_typing) GiveBackControls();
        }

        private void OnTextInputChar(char ch)
        {
            if (!_typing) return;
            if (ch == '\b')
            {
                if (_draft.Length > 0) _draft = _draft.Substring(0, _draft.Length - 1);
            }
            else if (ch >= 32 && ch != 127 && _draft.Length < 64)
            {
                _draft += ch;
            }
            if (_inputText != null) _inputText.text = "> " + _draft + "_";
        }

        /// <summary>Scripted pictures (LR2UiTour): the input line as it looks while typing; null puts it away.</summary>
        internal void ShowTypingForPicture(string draft)
        {
            _typing = draft != null;
            _draft = draft ?? "";
            _lastActivityAt = Time.unscaledTime;
            if (_inputText != null) _inputText.text = draft != null ? $"> {draft}_" : "";
        }

        /// <summary>Scripted pictures (LR2UiTour): one line in the box, as a player or a commander would have written it.</summary>
        internal void PostForPicture(string sender, Color color, string body) => Post(sender, color, body);

        private void BuildUI(RectTransform rt)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.30f);
            rt.pivot = new Vector2(0f, 0f);
            rt.anchoredPosition = new Vector2(28f, 0f);
            rt.sizeDelta = new Vector2(BoxWidth, 60f);
            var theme = Resources.Load<UITheme>("LR2/UITheme");
            var font = theme != null ? theme.bodyFont : null;

            _group = rt.gameObject.AddComponent<CanvasGroup>();
            _group.alpha = 0f;
            _group.interactable = false;
            _group.blocksRaycasts = false;

            var bg = rt.gameObject.AddComponent<Image>();
            bg.color = new Color(0.012f, 0.016f, 0.022f, 0.86f);

            for (int i = 0; i < MaxVisibleLines; i++)
            {
                var lGo = new GameObject($"Line{i}", typeof(RectTransform));
                lGo.transform.SetParent(rt, false);
                var lrt = (RectTransform)lGo.transform;
                lrt.anchorMin = lrt.anchorMax = new Vector2(0f, 1f);
                lrt.pivot = new Vector2(0f, 1f);
                lrt.anchoredPosition = new Vector2(10f, -8f - i * 24f);
                lrt.sizeDelta = new Vector2(BoxWidth - 24f, 24f);
                var txt = lGo.AddComponent<TextMeshProUGUI>();
                if (font != null) txt.font = font;
                txt.fontSize = 20f;
                txt.color = new Color(1f, 1f, 1f, 0.92f);
                txt.alignment = TextAlignmentOptions.TopLeft;
                txt.textWrappingMode = TextWrappingModes.Normal;
                txt.overflowMode = TextOverflowModes.Truncate;
                txt.richText = true;
                txt.text = "";
                _lines.Add(txt);
            }

            var inGo = new GameObject("InputBar", typeof(RectTransform));
            inGo.transform.SetParent(rt, false);
            var irt = (RectTransform)inGo.transform;
            irt.anchorMin = irt.anchorMax = new Vector2(0f, 0f);
            irt.pivot = new Vector2(0f, 0f);
            irt.anchoredPosition = new Vector2(0f, -36f);
            irt.sizeDelta = new Vector2(BoxWidth, 32f);
            _inputGroup = inGo.AddComponent<CanvasGroup>();
            _inputGroup.alpha = 0f;

            var inBg = inGo.AddComponent<Image>();
            inBg.color = new Color(0.07f, 0.09f, 0.12f, 0.92f);

            var itGo = new GameObject("Text", typeof(RectTransform));
            itGo.transform.SetParent(inGo.transform, false);
            var itRt = (RectTransform)itGo.transform;
            itRt.anchorMin = Vector2.zero;
            itRt.anchorMax = Vector2.one;
            itRt.offsetMin = new Vector2(8f, 0f);
            itRt.offsetMax = new Vector2(-8f, 0f);
            _inputText = itGo.AddComponent<TextMeshProUGUI>();
            if (font != null) _inputText.font = font;
            _inputText.fontSize = 20f;
            _inputText.alignment = TextAlignmentOptions.MidlineLeft;
            _inputText.color = Color.white;

            var hGo = new GameObject("Hint", typeof(RectTransform));
            hGo.transform.SetParent(rt, false);
            var hRt = (RectTransform)hGo.transform;
            hRt.anchorMin = hRt.anchorMax = new Vector2(0f, 0f);
            hRt.pivot = new Vector2(0f, 0f);
            hRt.anchoredPosition = new Vector2(12f, 8f);
            hRt.sizeDelta = new Vector2(BoxWidth - 24f, 24f);
            _hintText = hGo.AddComponent<TextMeshProUGUI>();
            if (font != null) _hintText.font = font;
            _hintText.fontSize = 18f;
            _hintText.color = new Color(1f, 1f, 1f, 0.62f);
            _hintText.text = ""; // no help line under the chat: the pause menu and the settings name the keys
        }

        private const float BoxWidth = 456f, FootHeight = 6f;

        /// <summary>
        /// Runs only when a line was added: each line takes one or two rows of text, the newest stands at the bottom, and the box is just
        /// as high as its lines. Long lines used to be cut at the right edge and the box was as high as five lines when it held one.
        /// </summary>
        private void LayLines()
        {
            const float width = BoxWidth - 24f, oneLine = 25f;
            float total = 0f;
            for (int i = 0; i < _history.Count && i < _lines.Count; i++)
            {
                var t = _lines[i];
                float h = t.GetPreferredValues(t.text, width, 1000f).y > oneLine * 1.4f ? oneLine * 2f : oneLine;
                t.rectTransform.anchoredPosition = new Vector2(12f, -10f - total);
                t.rectTransform.sizeDelta = new Vector2(width, h + 2f);
                total += h + 4f;
            }
            ((RectTransform)transform).sizeDelta = new Vector2(BoxWidth, 10f + total + FootHeight);
        }

        private void OnMatchStateChanged(MatchStateEvent e)
        {
            // a line that is still open would send its Enter to the buttons of the end screen as well
            if (e.current == MatchState.Ended && _typing) { CloseLine(); s_lineCutAt = Time.unscaledTime; }
            if (e.current != MatchState.Playing || TelemetryMatchReplayer.IsPlaying || ReplayStudio.IsActive || TuringTestRunner.IsSessionActive) return;     // no help line in a recording
            bool net = MatchManager.NetRole != MatchManager.NetMatchRole.Off;
            if (net && _netNoteShown) return;
            _netNoteShown = net;
            var mm = MatchManager.Instance;
            // only squad orders travel in a network match: say so, or the player believes the others read along
            Enqueue(0.9f, "COMMS", new Color(0.95f, 0.74f, 0.28f), !net ? "Press [T] to chat."
                : mm != null && mm.IsTeamMode ? "Press [T] for squad orders. Other text stays on this PC."
                : "Chat text stays on this PC in a network match.");
        }

        private void Update()
        {
            if (_playerCombatant == null)
            {
                _playerCombatant = Combatant.FindLocalPlayer();
                _playerSoldier = _playerCombatant != null ? _playerCombatant.GetComponent<SoldierController>() : null;
            }

            float now = Time.unscaledTime;
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                if (now >= _pending[i].postAt)
                {
                    var m = _pending[i];
                    _pending.RemoveAt(i);
                    Post(m.sender, m.color, m.body);
                }
            }

            PollFlagCallouts(now);
            FollowTheMatch();
            ShowAfterTheEnd();
            HandlePlayerChatInput(now);

            float idleAge = now - _lastActivityAt;
            float targetAlpha = _typing ? 1f : idleAge < 7.5f ? 1f : 0f; // gone after some seconds, back with the next line
            if (_history.Count == 0 && !_typing) targetAlpha = 0f;
            if (_group != null) _group.alpha = Mathf.MoveTowards(_group.alpha, targetAlpha, Time.unscaledDeltaTime * 5f);
            if (_inputGroup != null) _inputGroup.alpha = _typing ? 1f : 0f;
            if (_hintText != null) _hintText.enabled = !_typing && _history.Count > 0;
        }

        /// <summary>The HUD fades out when the match is over, and with it went every "gg". The chat stays, except where another view has taken over.</summary>
        private void ShowAfterTheEnd()
        {
            var mm = MatchManager.Instance;
            if (_group != null) _group.ignoreParentGroups = _ended && _engine != null && mm != null && mm.State == MatchState.Ended && BotsMayWrite;
        }

        private void PollFlagCallouts(float now)
        {
            var mm = MatchManager.Instance;
            if (mm == null || mm.State != MatchState.Playing) return;

            var flag = FlagZoneController.Instance;
            if (flag != null)
            {
                if (_lastZoneName != flag.ActiveSectorName)
                {
                    _lastZoneName = flag.ActiveSectorName;
                    Enqueue(0.8f, "TOWER HQ", new Color(0.28f, 0.85f, 1f),
                        $"New tower: {flag.ActiveSectorName}. The inner ring captures 2.25x.");
                }
                else if (_lastZoneState != flag.State && flag.State == FlagZoneController.ZoneState.Contested && now >= _nextContestedCall)
                {
                    _nextContestedCall = now + 15f;
                    Enqueue(0.6f, "SECTOR", new Color(1f, 0.72f, 0.28f),
                        $"{flag.ActiveSectorName} is contested.");
                }
                _lastZoneState = flag.State;
            }
        }

        private GameMenuController _menu;
        private bool _netNoteShown;

        /// <summary>A menu, a question or the network window stands over the match, or the picture is a recording: letters are not for the chat.</summary>
        private bool ChatShut()
        {
            if (_menu == null) _menu = FindAnyObjectByType<GameMenuController>();
            return (_menu != null && _menu.IsPaused) || LR2Confirm.Blocking || LR2.Net.NetConsole.Visible
                || TelemetryMatchReplayer.IsPlaying || ReplayStudio.IsActive;
        }

        private void CloseLine()
        {
            _typing = false;
            _draft = "";
            GiveBackControls();
        }

        private void HandlePlayerChatInput(float now)
        {
            var kb = Keyboard.current;
            if (kb == null || LR2.Game.SideBySideView.Instance != null) return;     // nobody to write to, and the chat is hidden
            if (!_typing && !kb.tKey.wasPressedThisFrame) return;
            if (ChatShut())
            {
                if (_typing) CloseLine();
                return;
            }

            if (!_typing)
            {
                // also while dead: that is when people write
                var mm = MatchManager.Instance;
                if (mm != null && mm.State == MatchState.Ended) return;
                _typing = true;
                _draft = "";
                _lastActivityAt = now;
                if (_playerSoldier != null) _playerSoldier.ControlsEnabled = false;
                if (_inputText != null) _inputText.text = "> _";
                return;
            }

            _lastActivityAt = now;
            if (_playerSoldier != null && _playerSoldier.ControlsEnabled && !LR2RunFlags.IsAutomatedRun) _playerSoldier.ControlsEnabled = false;    // a respawn in the middle of the line
            if (kb.escapeKey.wasPressedThisFrame)
            {
                CloseLine();
                ClosedFrame = Time.frameCount;
                return;
            }

            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
            {
                string msg = _draft.Trim();
                CloseLine();
                if (!string.IsNullOrEmpty(msg)) SubmitPlayerMessage(msg);
                return;
            }
        }

        /// <summary>The soldier listens to the keys again, unless the match itself holds everybody still (countdown, round end).</summary>
        private void GiveBackControls()
        {
            var mm = MatchManager.Instance;
            if (_playerSoldier != null) _playerSoldier.ControlsEnabled = mm == null || mm.State == MatchState.Playing;
        }

        private void SubmitPlayerMessage(string msg)
        {
            string pName = _playerCombatant != null ? _playerCombatant.DisplayName : LR2Settings.PlayerName;
            Post(pName, TeamUtil.FriendlyColor, msg);

            string lower = msg.ToLowerInvariant();
            // B122 (user 11-19 "how can i order by chat? does it work?"): squad orders by chat, no LLM needed. T, type, Enter.
            // B322: the words and the order wheel (V) share one path (SquadOrders), which in a network match runs on the server.
            var call = SquadOrders.FromText(lower);
            var mmChat = MatchManager.Instance;
            if (call != SquadCall.None && _playerCombatant != null && mmChat != null && mmChat.IsTeamMode)
            {
                SquadOrders.Give(_playerCombatant, call);
                return;
            }

            TellBots(msg);
        }

        /// <summary>B322: an order was given (here or on another PC). Team mates read it; the first bot that took it answers.</summary>
        private void OnSquadCalled(Combatant leader, SquadCall call, string ackName)
        {
            if (leader == null) return;
            if (_playerCombatant == null) _playerCombatant = Combatant.FindLocalPlayer();
            if (leader != _playerCombatant && (_playerCombatant == null || TeamUtil.AreHostile(_playerCombatant, leader))) return;
            Post(leader.DisplayName + " [ORDER]", TeamUtil.FriendlyColor, SquadOrders.Label(call));
            var net = LR2.Net.NetSession.Instance;
            bool blind = net != null && net.Lobby != null && net.Lobby.blind;
            if (!string.IsNullOrEmpty(ackName) && !blind) Enqueue(1.1f, ackName + " [TEAM]", TeamUtil.FriendlyColor, SquadOrders.Ack(call, _acks++));
        }

        private Color ColorOf(Combatant c)
        {
            if (c == null) return Color.white;
            return c.IsLocalPlayer ? TeamUtil.FriendlyColor : TeamUtil.ColorFor(_playerCombatant, c);
        }

        private void Enqueue(float delay, string sender, Color color, string body)
        {
            if (_pending.Count > 10) _pending.RemoveAt(0);
            _pending.Add(new QueuedMsg { postAt = Time.unscaledTime + delay, sender = sender, color = color, body = body });
        }

        private void Post(string sender, Color color, string body)
        {
            _history.Add(new ChatEntry { sender = sender, color = color, body = body, time = Time.unscaledTime });
            while (_history.Count > MaxVisibleLines) _history.RemoveAt(0);
            _lastActivityAt = Time.unscaledTime;

            for (int i = 0; i < _lines.Count; i++)
            {
                if (i < _history.Count)
                {
                    var e = _history[i];
                    string hex = ColorUtility.ToHtmlStringRGB(e.color);
                    _lines[i].text = $"<color=#{hex}>{e.sender}</color>  {e.body}";
                }
                else
                {
                    _lines[i].text = "";
                }
            }
            LayLines();
        }
    }
}
