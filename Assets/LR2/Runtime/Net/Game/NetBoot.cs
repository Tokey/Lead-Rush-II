// B320: starts a network game from the command line. Used by scripted tests (two copies of the game on one PC), by the
// client bots the host starts, and by the server without a player.
//
//   -lr2NetHost [map]        host (map: a number from 0, or part of the map's name)
//   -lr2Server               host with no player of its own
//   -lr2NetJoin addr[:port]  join ("search": the first game that the LAN search finds)
//   -lr2NetAsPhone           answer as a phone does, with a phone's one map (a crossplay check on one PC, NetCross)
//   -lr2NetPort n            port to host on (27500)
//   -lr2NetName name         this player's name
//   -lr2NetBot               the AI plays this client's soldier
//   -lr2NetAuto [n]          host: start the match when n players are in (2); client: say "ready" at once
//   -lr2NetProfile name      host: a settings profile ("Modern shooter", "Raw", ...)
//   -lr2NetSet "a=b;c=d"     host: single settings on top of the profile
//   -lr2NetCond a[,b,...]    host: the network condition of the clients, in the order they join ("100ms", "Wi-Fi", "Off")
//   -lr2NetBots n            host: n bots that run on the server
//   -lr2NetMode n            host: 0 duel, 1 free-for-all, 2 team deathmatch
//   -lr2NetTest seconds      play that long, write a report to Logs/LR2_NetTest, quit
//   -lr2NetNext map          with -lr2NetTest, on every PC: after -lr2NetNextAfter seconds (30) back to the lobby and a second match there; the test
//                            seconds count on that map
//   -lr2NetWalls             host of a scripted run: walls, props and lamps break, by the server's word (B329; always so in live play)
//   -lr2NoNetWalls           host: walls stay whole, props and lamps break on each PC by itself, as before B329
//   -lr2NetWallCheck         every 5 s a line about the broken walls in the log of every PC (-lr2NetTest writes them as well)
//   -lr2NetWallShots [n]     host: brings n walls down (4), then breaks props and lamps
//   -lr2NetTrace             client: a line for every correction of its own soldier above 5 cm, with what he did then
//   -lr2NetKnife             the server brings soldiers together, the player of another PC presses F, all logs say who saw the stab
//   -lr2NetLoss n            host: with -lr2NetCond, n percent of the packets lost each way
//   -lr2NetWeapon n          this PC asks for gun n (0 MK18, 1 AK-12, 2 AK-74N, 3 FAL, 4 SVD), scripted runs only
//   -lr2NetAnimBlocks a,b    with -lr2NetAnim: stand, crouch, prone, death, sprint (NetAnimTest.Blocks)
//   -lr2NetAnim folder       two players act in turn in front of each other; rows of every soldier and pictures (B421, NetAnimTest)
//   -lr2TelemetryOut folder  the logs of the matches go to <folder>/Multiplayer and not to Data/Logs/Multiplayer
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;
using LR2.Core;
using LR2.Game;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LR2.Net
{
    public sealed class NetBoot : MonoBehaviour
    {
        private bool _host, _dedicated, _auto, _bot;
        private string _join;
        private float _testSeconds;
        private string _cond;
        private string _shots;
        private bool _fair;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            bool dedicated = LR2RunFlags.HasFlag("-lr2Server");
            bool host = dedicated || LR2RunFlags.HasFlag("-lr2NetHost");
            string join = LR2RunFlags.Text("-lr2NetJoin", null);
            string shots = LR2Edition.Research ? LR2RunFlags.Text("-lr2NetShots", null) : null;
            bool fair = LR2RunFlags.HasFlag("-lr2NetFair");
            NetGame.AssistForAi = LR2Edition.Research && LR2RunFlags.HasFlag("-lr2NetAssistAi");
            string logs = LR2RunFlags.Text("-lr2TelemetryOut", null);
            if (!string.IsNullOrEmpty(logs) && (host || fair || !string.IsNullOrEmpty(join))) LR2.World.ExperimentTelemetryRecorder.CliOutputRoot = logs;
            if (!host && string.IsNullOrEmpty(join) && (fair || !string.IsNullOrEmpty(shots)))
            {
                var sg = new GameObject("[LR2 NetBoot]");
                DontDestroyOnLoad(sg);
                var nb = sg.AddComponent<NetBoot>();
                nb._shots = fair ? null : shots;
                nb._fair = fair;
                nb._testSeconds = LR2RunFlags.Number("-lr2NetTest", 0f);
                return;
            }
            if (!host && string.IsNullOrEmpty(join)) return;
            if (FindAnyObjectByType<NetBoot>() != null) return;
            var go = new GameObject("[LR2 NetBoot]");
            DontDestroyOnLoad(go);
            var b = go.AddComponent<NetBoot>();
            b._host = host; b._dedicated = dedicated; b._join = host ? null : join;
            b._auto = LR2RunFlags.HasFlag("-lr2NetAuto");
            b._bot = LR2RunFlags.HasFlag("-lr2NetBot");
            b._testSeconds = LR2RunFlags.Number("-lr2NetTest", 0f);
            b._cond = LR2RunFlags.Text("-lr2NetCond", null);
        }

        private IEnumerator Start()
        {
            float t0 = Time.realtimeSinceStartup;
            while (SceneManager.GetActiveScene().name != LR2Session.MenuScene && Time.realtimeSinceStartup - t0 < 90f) yield return null;
            yield return new WaitForSecondsRealtime(1.0f);
            var s = NetSession.Ensure();
            if (!string.IsNullOrEmpty(_shots)) { yield return Pictures(s); yield break; }
            if (_fair)
            {
                // -lr2NetFair: what the HOST A FAIR GAME button does, for a scripted check
                if (!s.HostFair((int)LR2RunFlags.Number("-lr2NetPort", NetMsg.DefaultPort))) { Fail("no fair host: " + s.Status); yield break; }
                float f0 = Time.realtimeSinceStartup;
                while (s.FairPending && Time.realtimeSinceStartup - f0 < 90f) yield return null;
                if (s.Role != NetRole.Client) { Fail("the fair host did not come up: " + s.Status); yield break; }
                Debug.Log("[LR2] B320 net: joined the fair host as player " + s.LocalId + ".");
                s.RequestLobby(true, 0, -1, -1);
                int start = (int)LR2RunFlags.Number("-lr2NetAdminStart", 0f);
                if (start > 0) StartCoroutine(AdminStart(s, start));
                if (_testSeconds > 0f) yield return RunTest(s);
                yield break;
            }
            if (_host)
            {
                int port = (int)LR2RunFlags.Number("-lr2NetPort", NetMsg.DefaultPort);
                if (!s.Host(port, _dedicated)) { Fail("could not host: " + s.Status); yield break; }
                var L = s.Lobby;
                // -lr2NetBot on the host: the AI plays the host's own soldier (a check of the host as an active player)
                if (_bot && s.LocalPlayer != null)
                {
                    s.LocalPlayer.pilot = true;
                    // the plain bot of every client bot: test runs of different days stay comparable
                    s.LocalPlayer.archetype = (byte)LR2.AI.BotArchetype.HumanLike; s.LocalPlayer.subtype = 0;
                }
                string map = LR2RunFlags.Text("-lr2NetHost", null);
                if (!string.IsNullOrEmpty(map) && !map.StartsWith("-")) L.mapIndex = MapIndex(map, L.mapIndex);
                string profile = LR2RunFlags.Text("-lr2NetProfile", null);
                if (!string.IsNullOrEmpty(profile))
                {
                    string want = profile.Replace(" ", "");
                    foreach (string n in NetSettings.PresetNames)
                        if (string.Equals(n.Replace(" ", ""), want, StringComparison.OrdinalIgnoreCase)) profile = n;
                    L.settings = NetSettings.Preset(profile); L.preset = profile;
                }
                string set = LR2RunFlags.Text("-lr2NetSet", null);
                if (!string.IsNullOrEmpty(set)) { L.settings.Apply(set); L.preset = "Custom"; }
                L.mode = (byte)Mathf.Clamp((int)LR2RunFlags.Number("-lr2NetMode", L.mode), 0, 2);
                L.scoreLimit = (int)LR2RunFlags.Number("-lr2NetScore", L.scoreLimit);
                L.timeLimitSeconds = LR2RunFlags.Number("-lr2NetTime", L.timeLimitSeconds);
                L.countdownSeconds = LR2RunFlags.Number("-lr2NetCountdown", L.countdownSeconds);
                int bots = (int)LR2RunFlags.Number("-lr2NetBots", 0f);
                for (int i = 0; i < bots; i++) s.AddServerBot();
                if (!string.IsNullOrEmpty(_cond))
                {
                    // one name for everyone, or a list "100ms,Off,Wi-Fi" dealt out in the order the clients join;
                    // "100ms" also finds "100 ms" (a command line splits at spaces)
                    string[] list = _cond.Split(',');
                    for (int i = 0; i < list.Length; i++)
                    {
                        string want = list[i].Replace(" ", "");
                        foreach (string n in NetCondition.PresetNames)
                            if (string.Equals(n.Replace(" ", ""), want, StringComparison.OrdinalIgnoreCase)) list[i] = n;
                    }
                    int joined = 0;
                    s.PlayerJoined += p =>
                    {
                        if (p.peer < 0) return;
                        p.condition = NetCondition.Preset(list[Mathf.Min(joined, list.Length - 1)]);
                        float loss = LR2Edition.Research ? LR2RunFlags.Number("-lr2NetLoss", 0f) : 0f;   // checks: so many percent lost each way on top
                        if (loss > 0f) p.condition.up.lossPercent = p.condition.down.lossPercent = loss;
                        joined++;
                        s.MarkLobby();
                    };
                }
                // -lr2NetStudy rounds[,seconds[,order]]: the Turing test; this PC's player is the proctor, who joins is a playtester
                string study = LR2RunFlags.Text("-lr2NetStudy", null);
                if (LR2Edition.Research && !string.IsNullOrEmpty(study) && !study.StartsWith("-"))
                {
                    string[] parts = study.Split(',');
                    L.turing = true; L.blind = true;
                    if (int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int rounds)) L.rounds = Mathf.Clamp(rounds, 1, 40);
                    if (parts.Length > 1 && float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float secs)) L.roundSeconds = Mathf.Clamp(secs, 10f, 3600f);
                    if (parts.Length > 2)
                    {
                        if (int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int order)) L.order = (byte)Mathf.Clamp(order, 0, 3);
                        else { L.order = (byte)NetStudyOrder.Custom; L.orderText = parts[2]; }
                    }
                    L.breakSeconds = 3f;
                    foreach (var p in L.players)
                        if (p.kind == NetPlayerKind.Human) { p.role = NetRoles.Proctor; NetSession.DefaultPilot(p); }
                }
                s.MarkLobby();
                if (_dedicated && LR2RunFlags.HasFlag("-lr2ServerOwned")) StartCoroutine(QuitWhenEmpty(s));
                // a server without a player waits for its admin to start, unless the run asks for an automatic start
                if (_auto)
                {
                    int need = Mathf.Max(1, (int)LR2RunFlags.Number("-lr2NetAuto", _dedicated ? 1f : 2f));
                    float w0 = Time.realtimeSinceStartup;
                    while (s.Lobby.Humans < need && Time.realtimeSinceStartup - w0 < 180f) yield return null;
                    if (s.Lobby.Humans < need) { Fail("only " + s.Lobby.Humans + " of " + need + " players joined"); yield break; }
                    yield return new WaitForSecondsRealtime(1.5f);
                    s.StartMatch();
                }
            }
            else
            {
                string addr = _join;
                int port = NetMsg.DefaultPort;
                if (addr == "search")
                {
                    s.BrowsePort = (int)LR2RunFlags.Number("-lr2NetPort", 0f);
                    s.StartBrowse();
                    NetServerInfo found = null;
                    float f0 = Time.realtimeSinceStartup;
                    while (found == null && Time.realtimeSinceStartup - f0 < 30f)
                    {
                        foreach (var g in s.Servers)
                            if (g.problem == null && (s.BrowsePort <= 0 || g.port == s.BrowsePort)) found = g;
                        yield return null;
                    }
                    if (found == null) { Fail("the search found no game"); yield break; }
                    Debug.Log("[LR2] B320 net: the search found " + found.name + " on " + found.map + " at " + found.address + ":" + found.port);
                    addr = found.address + ":" + found.port;
                }
                int colon = addr.LastIndexOf(':');
                if (colon > 0 && int.TryParse(addr.Substring(colon + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int p))
                {
                    port = p; addr = addr.Substring(0, colon);
                }
                bool left = false;
                s.Left += _ => left = true;
                if (!s.Join(addr, port, _bot)) { Fail("could not join: " + s.Status); yield break; }
                float w0 = Time.realtimeSinceStartup;
                while (s.Connecting && !left && Time.realtimeSinceStartup - w0 < 30f) yield return null;
                if (left || s.Role != NetRole.Client) { Fail("no connection: " + s.LastLeaveReason + " " + s.Status); yield break; }
                if (_auto || _bot) s.RequestLobby(true, 0, -1, -1);
                if (_bot) StartCoroutine(QuitWhenAlone(s));
                int adminStart = (int)LR2RunFlags.Number("-lr2NetAdminStart", 0f);
                if (adminStart > 0) StartCoroutine(AdminStart(s, adminStart));
            }
            if (_testSeconds > 0f) yield return RunTest(s);
        }

        /// <summary>-lr2NetShots folder: pictures of every page of the multiplayer screen and of the overlay in a match,
        /// so the layout can be checked without a person at the PC.</summary>
        private IEnumerator Pictures(NetSession s)
        {
            Directory.CreateDirectory(_shots);
            IEnumerator Shot(string name)
            {
                yield return new WaitForSecondsRealtime(0.6f);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(_shots, name + ".png"));
                yield return new WaitForSecondsRealtime(0.5f);
            }
            NetConsole.Show(null);
            yield return Shot("1_home");
            int port = (int)LR2RunFlags.Number("-lr2NetPort", NetMsg.DefaultPort);
            if (!s.Host(port)) { Fail("could not host: " + s.Status); yield break; }
            s.Lobby.mapIndex = 3;
            for (int i = 0; i < 3; i++) s.AddServerBot(2 + i, (byte)(1 + (i & 1)));
            var bot = s.Lobby.players[s.Lobby.players.Count - 1];
            bot.condition = NetCondition.Preset("100 ms");
            s.MarkLobby();
            yield return Shot("2_lobby");
            NetConsole.Instance.ShowPage(1);
            yield return Shot("3_network");
            NetConsole.Instance.ShowPage(2);
            yield return Shot("4_conditions");
            if (LR2Edition.Research)
            {
                s.Lobby.turing = true; s.StudyDefaultRoles(); s.Lobby.mode = 0; s.MarkLobby();
                NetConsole.Instance.ShowPage(3);
                yield return Shot("5_turing");
            }
            s.Lobby.turing = false; s.Lobby.mode = 1;
            foreach (var p in s.Lobby.players) p.role = NetRoles.Player;
            s.Lobby.settings.Apply("showNetGraph=true");
            s.Lobby.countdownSeconds = 2f;
            s.MarkLobby();
            NetConsole.Instance.ShowPage(0);
            s.StartMatch();
            float w0 = Time.realtimeSinceStartup;
            while ((MatchManager.Instance == null || MatchManager.Instance.State != MatchState.Playing) && Time.realtimeSinceStartup - w0 < 120f) yield return null;
            yield return new WaitForSecondsRealtime(4f);
            yield return Shot("6_match");
            if (LR2.UI.OrderWheel.Instance != null)
            {
                LR2.UI.OrderWheel.Instance.ShowForPicture(5);
                yield return Shot("6b_order_wheel");
                LR2.UI.OrderWheel.Instance.ShowForPicture(-1);
            }
            var pause = NetCross.Touch ? FindAnyObjectByType<LR2.UI.GameMenuController>() : null;
            if (pause != null)
            {
                pause.PictureScoreboard = true; // the SCORES button: the table and the list of pings
                yield return Shot("6d_scores");
                pause.PictureScoreboard = false;
                pause.Pause(); // on touch the screen is reached from here
                yield return Shot("6c_pause");
            }
            NetConsole.Show(null);
            yield return Shot("7_match_console");
            Application.Quit();
        }

        /// <summary>-lr2NetAdminStart n: for a scripted check of a server without a player. This client waits until the
        /// server has made it the admin and n people are in, changes the lobby the way the screen does, and starts.</summary>
        private static IEnumerator AdminStart(NetSession s, int people)
        {
            float t0 = Time.realtimeSinceStartup;
            while (s != null && s.Role == NetRole.Client && (!s.CanEdit || s.Lobby.Humans < people) && Time.realtimeSinceStartup - t0 < 120f)
                yield return null;
            if (s == null || s.Role != NetRole.Client || !s.CanEdit) { Debug.LogError("[LR2] B320 net boot: this client did not become the admin"); yield break; }
            s.Lobby.mode = (byte)Mathf.Clamp((int)LR2RunFlags.Number("-lr2NetMode", s.Lobby.mode), 0, 2);
            s.Lobby.countdownSeconds = 3f;
            string profile = LR2RunFlags.Text("-lr2NetProfile", null);
            if (!string.IsNullOrEmpty(profile))
                foreach (string n in NetSettings.PresetNames)
                    if (string.Equals(n.Replace(" ", ""), profile.Replace(" ", ""), StringComparison.OrdinalIgnoreCase)) { s.Lobby.settings = NetSettings.Preset(n); s.Lobby.preset = n; }
            s.MarkLobby();
            yield return new WaitForSecondsRealtime(1.0f);
            s.AddServerBot();
            yield return new WaitForSecondsRealtime(1.0f);
            Debug.Log("[LR2] B320 net: the admin client starts the match (mode " + s.Lobby.mode + ", profile " + s.Lobby.preset + ", " + s.Lobby.players.Count + " in the lobby).");
            s.StartMatch();
        }

        /// <summary>A server that a player's game started for a fair match: it closes when the people have left.</summary>
        private static IEnumerator QuitWhenEmpty(NetSession s)
        {
            float t0 = Time.realtimeSinceStartup;
            bool anyone = false;
            float emptySince = -1f;
            while (s != null && s.Role == NetRole.Host)
            {
                int people = 0;
                foreach (var p in s.Lobby.players) if (p.kind == NetPlayerKind.Human) people++;
                if (people > 0) { anyone = true; emptySince = -1f; }
                else if (anyone) { if (emptySince < 0f) emptySince = Time.realtimeSinceStartup; else if (Time.realtimeSinceStartup - emptySince > 4f) break; }
                else if (Time.realtimeSinceStartup - t0 > 120f) break;
                yield return null;
            }
            Debug.Log("[LR2] B320 net: nobody is left; the server closes.");
            Application.Quit();
        }

        /// <summary>A client bot has no reason to live after its host is gone.</summary>
        private static IEnumerator QuitWhenAlone(NetSession s)
        {
            while (s != null && s.Role == NetRole.Client) yield return null;
            Debug.Log("[LR2] B320 net: the host is gone; the bot client closes.");
            Application.Quit();
        }

        private static int MapIndex(string word, int fallback)
        {
            if (int.TryParse(word, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i))
                return Mathf.Clamp(i, 0, LR2Session.MapScenes.Length - 1);
            for (int k = 0; k < LR2Session.MapScenes.Length; k++)
                if (LR2Session.MapScenes[k].IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) return k;
            return fallback;
        }

        private void Fail(string why)
        {
            Debug.LogError("[LR2] B320 net boot: " + why);
            if (_testSeconds > 0f || _bot)
            {
                WriteReport("FAILED: " + why, null);
                Application.Quit(3);
            }
        }

        private int OrdersGiven;

        // ================================================================ the scripted test
        /// <summary>-lr2NetBotWhy: one line per server bot and person: goal, distance, view cone, line of sight, detection.</summary>
        private static void LogBotWhy(NetGame g, float at)
        {
            var ci = CultureInfo.InvariantCulture;
            foreach (var b in g.Ents)
            {
                if (b.c == null || b.player.kind != NetPlayerKind.ServerBot) continue;
                var bot = b.c.GetComponent<LR2.AI.BotController>();
                if (bot == null) { Debug.Log("[LR2] B320 bot why " + at.ToString("F0", ci) + " s " + b.player.name + ": no BotController"); continue; }
                var sb = new StringBuilder();
                sb.Append("[LR2] B320 bot why ").Append(at.ToString("F0", ci)).Append(" s ").Append(b.player.name)
                  .Append(b.c.IsAlive ? "" : " (dead)").Append(" at ").Append(b.c.Position.ToString("F0"))
                  .Append(" goal ").Append(bot.CurrentReason).Append(" enabled ").Append(bot.isActiveAndEnabled)
                  .Append(" brain ").Append(bot.Brain != null ? bot.Brain.GetType().Name : "none");
                foreach (var h in g.Ents)
                {
                    if (h.c == null || h.player.kind == NetPlayerKind.ServerBot) continue;
                    Vector3 eye = b.c.EyePosition, to = h.c.HeadPosition - eye;
                    float ang = Vector3.Angle(b.c.ViewDirection, to);
                    bool los = !Physics.Linecast(eye, h.c.HeadPosition, LR2.Core.LR2Layers.VisionMask, QueryTriggerInteraction.Ignore);
                    float det = -1f; bool vis = false;
                    if (bot.Perception != null)
                        foreach (var r in bot.Perception.Threats)
                            if (r.combatant == h.c) { det = r.detection; vis = r.visible; }
                    sb.Append(" | ").Append(h.player.name).Append(h.c.IsAlive ? "" : " (dead)").Append(" hostile ").Append(b.c.IsHostileTo(h.c))
                      .Append(" dist ").Append(to.magnitude.ToString("F0", ci)).Append(" angle ").Append(ang.ToString("F0", ci))
                      .Append(" los ").Append(los).Append(" detection ").Append(det.ToString("F2", ci)).Append(" visible ").Append(vis);
                }
                Debug.Log(sb.ToString());
            }
        }

        private IEnumerator RunTest(NetSession s)
        {
            string second = LR2Edition.Research ? LR2RunFlags.Text("-lr2NetNext", null) : null;
            if (second != null) yield return FirstMatch(s, second);
            float w0 = Time.realtimeSinceStartup;
            while ((NetGame.Instance == null || MatchManager.Instance == null || MatchManager.Instance.State != MatchState.Playing)
                   && Time.realtimeSinceStartup - w0 < 240f)
            {
                if (s.Role == NetRole.Off) { Fail("the session closed before the match began: " + s.LastLeaveReason); yield break; }
                yield return null;
            }
            if (NetGame.Instance == null || MatchManager.Instance == null || MatchManager.Instance.State != MatchState.Playing)
            {
                Fail("the match did not begin within 240 s");
                yield break;
            }
            // these act for the players or move them about: research only
            if (LR2Edition.Research && LR2RunFlags.HasFlag("-lr2NetKnife")) StartCoroutine(NetKnifeTest.Run());
            string animTest = LR2Edition.Research ? LR2RunFlags.Text("-lr2NetAnim", null) : null;
            if (animTest != null) StartCoroutine(NetAnimTest.Run(animTest));
            float start = Time.realtimeSinceStartup;
            int frames = 0;
            float moved = 0f;
            Vector3 last = Vector3.zero;
            bool haveLast = false;
            float errSum = 0f, errMax = 0f; int errN = 0;
            // -lr2NetOrder n: this PC's soldier gives squad order n (1 rush ... 6 flank left) every 10 s from 6 s on (B322)
            int orderCall = LR2Edition.Research ? (int)LR2RunFlags.Number("-lr2NetOrder", 0f) : 0;
            float nextOrder = 6f;
            // -lr2NetKillShots folder: a picture of each killcam on this PC, 1.2 s into it (B321), at most 6
            string kcShots = LR2Edition.Research ? LR2RunFlags.Text("-lr2NetKillShots", null) : null;
            float kcSince = -1f; int kcTaken = 0; bool kcShot = false;
            // -lr2NetBotWhy: on the server, every 5 s, what each server bot does and whether it can see each person
            bool botWhy = LR2RunFlags.HasFlag("-lr2NetBotWhy");
            float nextWhy = 5f;
            // a scripted Turing test ends when its last round is answered
            while (Time.realtimeSinceStartup - start < _testSeconds
                   && !(s.Lobby.turing && (NetStudyPhase)s.Lobby.phase == NetStudyPhase.Done && Time.realtimeSinceStartup - start > 5f))
            {
                frames++;
                var g = NetGame.Instance;
                if (g == null) break;
                var me = g.LocalEnt;
                if (orderCall > 0 && Time.realtimeSinceStartup - start >= nextOrder && me != null && me.c != null && me.c.IsAlive)
                {
                    nextOrder += 10f;
                    OrdersGiven++;
                    LR2.AI.SquadOrders.Give(me.c, (LR2.AI.SquadCall)Mathf.Clamp(orderCall, 1, 6));
                }
                if (me != null && me.c != null)
                {
                    if (haveLast) moved += Vector3.Distance(last, me.c.Position);
                    last = me.c.Position; haveLast = true;
                }
                if (!g.IsServer) { errSum += g.LastErrorCm; errMax = Mathf.Max(errMax, g.LastErrorCm); errN++; }
                if (botWhy && g.IsServer && Time.realtimeSinceStartup - start >= nextWhy)
                {
                    nextWhy += 5f;
                    LogBotWhy(g, Time.realtimeSinceStartup - start);
                }
                if (!string.IsNullOrEmpty(kcShots) && kcTaken < 6)
                {
                    if (!LR2.World.KillcamDirector.IsPlaying) { kcSince = -1f; kcShot = false; }
                    else if (kcSince < 0f) kcSince = Time.realtimeSinceStartup;
                    else if (!kcShot && Time.realtimeSinceStartup - kcSince >= 1.2f)
                    {
                        kcShot = true; kcTaken++;
                        System.IO.Directory.CreateDirectory(kcShots);
                        ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath(System.IO.Path.Combine(kcShots, "killcam_" + kcTaken + ".png")));
                        Debug.Log("[LR2] B321 killcam picture " + kcTaken);
                    }
                }
                yield return null;
            }
            float secs = Time.realtimeSinceStartup - start;
            var sb = new StringBuilder();
            var game = NetGame.Instance;
            var ci = CultureInfo.InvariantCulture;
            sb.AppendLine("result: " + (game != null ? "OK" : "FAILED: the match ended early"));
            sb.AppendLine("role: " + s.Role + (s.Dedicated ? " (no local player)" : "") + (s.BotClient ? " (bot client)" : ""));
            sb.AppendLine("seconds: " + secs.ToString("F1", ci) + "  frames: " + frames + "  fps: " + (frames / Mathf.Max(0.01f, secs)).ToString("F0", ci));
            sb.AppendLine("settings: " + s.Lobby.preset + "  hash " + s.Lobby.settings.Hash());
            sb.AppendLine("own soldier moved: " + moved.ToString("F1", ci) + " m");
            if (s.Lobby.turing)
            {
                sb.AppendLine("turing test: " + (NetStudyPhase)s.Lobby.phase + ", round " + s.Lobby.round + " of " + s.Lobby.rounds
                              + (s.StudyLogPath != null ? ", results in " + s.StudyLogPath : ""));
                if (!string.IsNullOrEmpty(s.StudySummary)) sb.Append(s.StudySummary);
            }
            if (game != null)
            {
                // written when the match ends; this one is left in the middle, so its name gets "_unfinished" behind it
                sb.AppendLine("log folder: " + (game.LogFolder ?? "none"));
                sb.AppendLine("network walls: " + game.WorldNote);
                if (!game.IsServer) sb.AppendLine("grenades: " + game.GrenadeNote);
                sb.AppendLine("squad orders given here: " + OrdersGiven + "  heard: " + LR2.AI.SquadOrders.Heard + "  bots that took one: " + LR2.AI.SquadOrders.BotsOrdered);
                if (game.IsServer)
                {
                    sb.AppendLine("bullets traced: " + game.ShotsTraced + "  with rewind: " + game.ShotsRewound + "  refused: " + game.ShotsDenied + " (" + game.RefusalText() + ")");
                    sb.AppendLine("bent by magnetism: " + game.ShotsBent + "  knife strikes rewound: " + game.StrikesRewound);
                }
                else
                {
                    sb.AppendLine("round trip ms: " + (s.Rtt.Rtt * 1000.0).ToString("F1", ci) + "  jitter ms: " + game.JitterMs.ToString("F1", ci)
                        + "  snapshots per second: " + game.SnapshotHzMeasured.ToString("F1", ci) + "  loss %: " + game.MeasuredLossPercent.ToString("F1", ci));
                    sb.AppendLine("interpolation delay ms: " + game.InterpDelayMs.ToString("F1", ci));
                    sb.AppendLine("prediction: corrections " + game.Corrections + "  snaps " + game.Snaps + "  mean error cm "
                        + (errN > 0 ? errSum / errN : 0f).ToString("F2", ci) + "  max error cm " + errMax.ToString("F1", ci));
                    sb.AppendLine("hits this PC predicted: " + game.PredictedHits + "  not confirmed: " + game.DeniedHits);
                    sb.AppendLine("own shots bent by magnetism: " + game.ShotsBent + "  sticky aim frames: " + game.StickyFrames);
                }
                foreach (var e in game.Ents)
                {
                    if (e.c == null) continue;
                    var st = e.c.stats;
                    sb.Append("  player " + e.id + " " + e.player.name + " [" + e.player.kind + (e.local ? ", this PC" : "") + "] kills " + st.kills
                        + " deaths " + st.deaths + " shots " + st.shotsFired + " hits " + st.shotsHit + " damage " + st.damageDealt.ToString("F0", ci)
                        + " ping " + e.player.pingMs + " ms");
                    if (e.queue != null)
                        sb.Append("  commands: dropped " + e.queue.DroppedCommands + " starved while alive " + e.idlePlaying.ToString("F2", ci) + " s doubles "
                            + e.queue.Duplicates + " delay " + e.incomingDelayMs.ToString("F0", ci) + " ms");
                    sb.AppendLine();
                }
            }
            WriteReport(sb.ToString(), s);
            yield return new WaitForSecondsRealtime(0.3f);
            if (s.Role == NetRole.Client) s.Leave();
            Application.Quit(game != null ? 0 : 4);
        }

        private static bool Playing => NetGame.Instance != null && MatchManager.Instance != null && MatchManager.Instance.State == MatchState.Playing;

        /// <summary>-lr2NetNext: plays a while, then the host takes everybody back to the lobby and starts a match on another map.</summary>
        private static IEnumerator FirstMatch(NetSession s, string second)
        {
            float w0 = Time.realtimeSinceStartup;
            while (!Playing && s.Role != NetRole.Off && Time.realtimeSinceStartup - w0 < 240f) yield return null;
            Debug.Log("[LR2] B320 net: first match on " + SceneManager.GetActiveScene().name + (Playing ? "" : " did not begin"));
            if (s.Role == NetRole.Host)
            {
                yield return new WaitForSecondsRealtime(LR2RunFlags.Number("-lr2NetNextAfter", 30f));
                Debug.Log("[LR2] B320 net: first match left, walls " + (NetGame.Instance != null ? NetGame.Instance.WorldNote : "no game"));
                s.ReturnToLobby();
                while (s.Loading || SceneManager.GetActiveScene().name != LR2Session.MenuScene) yield return null;
                yield return new WaitForSecondsRealtime(5f);
                s.Lobby.mapIndex = MapIndex(second, s.Lobby.mapIndex);
                // the way back to the lobby gives every person his soldier back; -lr2NetBot wants the AI on the host's again
                if (LR2RunFlags.HasFlag("-lr2NetBot") && s.LocalPlayer != null) s.LocalPlayer.pilot = true;
                s.MarkLobby();
                yield return new WaitForSecondsRealtime(1f);
                Debug.Log("[LR2] B320 net: second match on " + LR2Session.MapScenes[s.Lobby.mapIndex] + ", " + s.Lobby.Humans + " people");
                s.StartMatch();
            }
            else
                while (s.Role == NetRole.Client && SceneManager.GetActiveScene().name != LR2Session.MenuScene) yield return null;
            yield return new WaitForSecondsRealtime(1f);
        }

        private static void WriteReport(string text, NetSession s)
        {
            try
            {
                string dir = Path.Combine(Application.dataPath, "..", "Logs", "LR2_NetTest");
                Directory.CreateDirectory(dir);
                string who = s == null ? "boot" : s.Role == NetRole.Host ? "host" : "client_" + s.LocalId;
                string path = Path.Combine(dir, who + ".txt");
                File.WriteAllText(path, text);
                Debug.Log("[LR2] B320 net test report (" + who + "):\n" + text);
            }
            catch (Exception e) { Debug.LogWarning("[LR2] B320 net test: no report (" + e.Message + ")"); }
        }
    }
}
