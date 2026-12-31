// B320: latency exposure on the HUD of a network match: ping, connection bars, a lag icon, other players' pings (with
// the scoreboard key), a network graph, the server's copy of the own soldier, and a mark on players shown by guesswork.
// Each part has its own switch in the network settings.
using System.Globalization;
using LR2.Game;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LR2.Net
{
    public sealed class NetHud : MonoBehaviour
    {
        public static NetHud Instance { get; private set; }

        private const int History = 160;
        private readonly float[] _histError = new float[History];
        private readonly float[] _histGap = new float[History];
        private readonly float[] _histPing = new float[History];
        private int _head;
        private bool _ready;
        private GUIStyle _text, _small, _big;
        private Texture2D _white;

        public static NetHud Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("[LR2 NetHud]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<NetHud>();
            return Instance;
        }

        private void Update()
        {
            var g = NetGame.Instance;
            if (g == null || g.Session == null) return;
            _head = (_head + 1) % History;
            _histError[_head] = g.IsServer ? 0f : g.LastErrorCm;
            _histGap[_head] = g.IsServer ? 0f : Mathf.Clamp((float)(NetTime.Now - g.LastSnapshotArrival) * 1000f, 0f, 500f);
            _histPing[_head] = (float)(g.Session.Rtt.Rtt * 1000.0);
        }

        private void Styles()
        {
            if (_ready) return;
            _ready = true;
            _white = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            _white.SetPixel(0, 0, Color.white); _white.Apply();
            var theme = Resources.Load<LR2.UI.UITheme>("LR2/UITheme");
            Font font = theme != null && theme.bodyFont != null ? theme.bodyFont.sourceFontFile : null;
            _text = new GUIStyle { font = font, fontSize = 22, alignment = TextAnchor.MiddleRight, normal = { textColor = Color.white } };
            _small = new GUIStyle { font = font, fontSize = 22, alignment = TextAnchor.UpperLeft, normal = { textColor = new Color(1f, 1f, 1f, 0.9f) } };
            _big = new GUIStyle { font = font, fontSize = 30, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(1f, 0.45f, 0.3f) } };
        }

        private void Box(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, _white);
            GUI.color = old;
        }

        private void Shadowed(Rect r, string s, GUIStyle st, Color c)
        {
            var old = st.normal.textColor;
            // a dark rim on all sides: one shadow at the lower right left the other edges open on a bright sky
            st.normal.textColor = new Color(0f, 0f, 0f, 0.95f);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 0.25f;
                GUI.Label(new Rect(r.x + Mathf.Cos(a) * 1.8f, r.y + Mathf.Sin(a) * 1.8f, r.width, r.height), s, st);
            }
            st.normal.textColor = c;
            GUI.Label(r, s, st);
            st.normal.textColor = old;
        }

        private void OnGUI()
        {
            var g = NetGame.Instance;
            var mm = MatchManager.Instance;
            if (g == null || mm == null || g.Session == null || MatchManager.NetRole == MatchManager.NetMatchRole.Off) return;
            if (NetConsole.Visible || Event.current.type != EventType.Repaint) return;
            var s = g.Session;
            var st = g.S;
            bool host = g.IsServer;
            bool paused = !host && s.Lobby.hostPaused;
            if (s.Lobby.blind && !host && !paused) return; // a blind session shows nothing that tells the conditions apart
            Styles();
            float k = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(k, k, 1f));
            float W = Screen.width / k;
            var ci = CultureInfo.InvariantCulture;
            double now = NetTime.Now;

            // else the other players only see a world that stands still
            if (paused)
            {
                Shadowed(new Rect(W * 0.5f - 300f, 260f, 600f, 40f), NetCross.HostPausedText, _big, new Color(1f, 0.8f, 0.3f));
                if (s.Lobby.blind) { GUI.matrix = Matrix4x4.identity; return; }
            }

            float ping = host ? 0f : (float)(s.Rtt.Rtt * 1000.0);
            Color pc = ping <= st.pingGreenMs ? new Color(0.45f, 1f, 0.5f) : ping <= st.pingRedMs ? new Color(1f, 0.85f, 0.3f) : new Color(1f, 0.4f, 0.32f);
            float x = W - 250f, y = 150f;
            if (st.showPing)
            {
                Shadowed(new Rect(x, y, 170f, 26f), host ? "HOST" : "PING  " + ping.ToString("0", ci) + " ms", _text, host ? Color.white : pc);
            }
            if (st.showBars && !host)
            {
                int bars = ping <= st.pingGreenMs ? 4 : ping <= (st.pingGreenMs + st.pingRedMs) * 0.5f ? 3 : ping <= st.pingRedMs ? 2 : 1;
                if (g.MeasuredLossPercent > 5f) bars = Mathf.Max(1, bars - 1);
                for (int i = 0; i < 4; i++)
                {
                    float h = 7f + i * 5f;
                    Box(new Rect(x + 180f + i * 9f, y + 24f - h, 6f, h), i < bars ? pc : new Color(1f, 1f, 1f, 0.22f));
                }
            }
            if (!host && g.MeasuredLossPercent > 0.5f && st.showPing)
                Shadowed(new Rect(x, y + 26f, 170f, 22f), "LOSS  " + g.MeasuredLossPercent.ToString("0.#", ci) + " %", _text, new Color(1f, 0.6f, 0.3f));
            if (st.showLagIcon && !host)
            {
                bool stalled = now - g.LastSnapshotArrival > 0.35 && g.LastSnapshotArrival > 0.0;
                if (stalled || g.OwnStarved)
                {
                    // three broken bars and a word: the usual "connection trouble" sign
                    float bx = W * 0.5f - 60f, by = 210f;
                    bool blink = ((int)(now * 3.0) & 1) == 0;
                    for (int i = 0; i < 3; i++) Box(new Rect(bx + i * 14f, by + 22f - (10f + i * 8f), 9f, 10f + i * 8f), blink ? new Color(1f, 0.35f, 0.25f) : new Color(1f, 0.35f, 0.25f, 0.4f));
                    Shadowed(new Rect(bx + 50f, by, 220f, 26f), stalled ? "NO SIGNAL FROM THE SERVER" : "YOUR COMMANDS ARRIVE LATE", _small, new Color(1f, 0.5f, 0.4f));
                }
            }
            var kb = Keyboard.current;
            // a phone has no Tab key: its SCORES button opens the list with the score table
            if (st.showOthersPing && (kb != null && kb.tabKey.isPressed || NetCross.Touch && LR2.UI.GameMenuController.ScoreboardShown))
            {
                float yy = y + 60f;
                foreach (var p in s.Lobby.players)
                {
                    if (p.kind == NetPlayerKind.ServerBot) continue;
                    Shadowed(new Rect(x - 110f, yy, 320f, 22f), p.name + (p.phone && !s.Lobby.blind ? "   PHONE   " : "   ") + (p.isHost ? "host" : p.pingMs + " ms"), _text, Color.white);
                    yy += 24f;
                }
            }
            if (!host && now - g.LastDeniedAt < 0.7)
                Shadowed(new Rect(W * 0.5f - 200f, 610f, 400f, 40f), "NOT CONFIRMED", _big, new Color(1f, 0.45f, 0.3f));

            var cam = Camera.main;
            if (cam != null && !host)
            {
                if (st.showServerGhost && g.HasServerGhost && g.LocalEnt != null && g.LocalEnt.c != null)
                    Marker(cam, g.ServerGhostPosition + Vector3.up * 0.9f, k, "SERVER", new Color(0.4f, 0.9f, 1f));
                if (st.showUncertainty)
                    foreach (var e in g.Ents)
                        if (!e.local && e.extrapolating && e.c != null && e.c.IsAlive)
                            Marker(cam, e.c.Position + Vector3.up * 1.95f, k, "?", new Color(1f, 0.8f, 0.3f));
            }

            if (st.showNetGraph) Graph(g, s, host, W, ci);
            GUI.matrix = Matrix4x4.identity;
        }

        private void Marker(Camera cam, Vector3 world, float k, string word, Color c)
        {
            Vector3 sp = cam.WorldToScreenPoint(world);
            if (sp.z <= 0.2f) return;
            float sx = sp.x / k, sy = (Screen.height - sp.y) / k;
            Box(new Rect(sx - 5f, sy - 5f, 10f, 10f), c);
            Shadowed(new Rect(sx + 9f, sy - 12f, 120f, 22f), word, _small, c);
        }

        private void Graph(NetGame g, NetSession s, bool host, float W, CultureInfo ci)
        {
            var r = new Rect(24f, 300f, 430f, host ? 190f : 330f);
            Box(r, new Color(0f, 0f, 0f, 0.55f));
            float x = r.x + 10f, y = r.y + 8f;
            void Line(string t) { GUI.Label(new Rect(x, y, r.width - 20f, 20f), t, _small); y += 20f; }
            Line("NETWORK   " + s.Lobby.preset + "   settings " + g.S.Hash().ToString("X8"));
            Line("sent " + (s.BytesOut / 1024) + " kB in " + s.PacketsOut + "   received " + (s.BytesIn / 1024) + " kB in " + s.PacketsIn);
            if (host)
            {
                Line("bullets traced " + g.ShotsTraced + "   with rewind " + g.ShotsRewound + "   last rewind " + g.LastRewindMs.ToString("0", ci) + " ms");
                foreach (var e in g.Ents)
                {
                    if (e.queue == null) continue;
                    Line(e.player.name + ": lag " + e.lagMs.ToString("0", ci) + "  delay in " + e.incomingDelayMs.ToString("0", ci) + " out "
                        + e.outgoingDelayMs.ToString("0", ci) + "  queued " + (e.queue.QueuedSeconds * 1000.0).ToString("0", ci) + " ms  dropped " + e.queue.DroppedCommands
                        + (e.interacting ? "  INTERACTING" : ""));
                }
                return;
            }
            Line("round trip " + (s.Rtt.Rtt * 1000.0).ToString("0.0", ci) + " ms   jitter " + g.JitterMs.ToString("0.0", ci) + " ms   loss "
                + g.MeasuredLossPercent.ToString("0.#", ci) + " %");
            Line("snapshots " + g.SnapshotHzMeasured.ToString("0", ci) + " per s   shown " + g.InterpDelayMs.ToString("0", ci) + " ms late"
                + (g.ViewExtrapolated ? "   GUESSING AHEAD" : ""));
            Line("own soldier: error " + g.LastErrorCm.ToString("0.0", ci) + " cm   corrections " + g.Corrections + "   snaps " + g.Snaps);
            Line("delay added by the server " + g.OwnDelayMs.ToString("0", ci) + " ms" + (g.OwnInteracting ? "   INTERACTING" : "")
                + (g.OwnStarved ? "   COMMANDS LATE" : ""));
            Line("hits this PC saw " + g.PredictedHits + "   not confirmed " + g.DeniedHits);
            y += 6f;
            Plot(new Rect(x, y, r.width - 20f, 52f), _histPing, 300f, new Color(0.5f, 1f, 0.55f), "round trip, 0 to 300 ms"); y += 62f;
            Plot(new Rect(x, y, r.width - 20f, 52f), _histGap, 200f, new Color(0.5f, 0.8f, 1f), "time since the last snapshot, 0 to 200 ms"); y += 62f;
            Plot(new Rect(x, y, r.width - 20f, 52f), _histError, 50f, new Color(1f, 0.75f, 0.35f), "own soldier's error, 0 to 50 cm");
        }

        private void Plot(Rect r, float[] data, float max, Color c, string caption)
        {
            Box(r, new Color(1f, 1f, 1f, 0.06f));
            float w = r.width / History;
            for (int i = 0; i < History; i++)
            {
                float v = Mathf.Clamp01(data[(_head + 1 + i) % History] / max);
                if (v <= 0.001f) continue;
                Box(new Rect(r.x + i * w, r.yMax - v * r.height, Mathf.Max(1f, w), v * r.height), c);
            }
            GUI.Label(new Rect(r.x + 4f, r.y + 1f, r.width, 18f), caption, _small);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
