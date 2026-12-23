using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace LR2.World
{
    /// <summary>
    /// 12-22 (user: "try to make the overall ui even better"): <c>-lr2UiTour</c> walks through every screen and saves a PNG of
    /// each to &lt;-lr2OutDir&gt;/uitour, then quits: title, lobby, spectate, experiments, settings tabs, multiplayer pages,
    /// a match (HUD, hit, low health, chat, order wheel, scoreboard, map), pause, confirm panel, end screen, loading curtain
    /// and the spectator view. <c>-lr2UiParts menu,net,match,spec,ffa,ctf,duel,range,exp,killcam,botinfo,blind,study</c> picks parts (without it the first four). Give it -lr2Confirm and -lr2AutoFocus to
    /// see the panel and the keyboard focus. Research edition only; inert without the flag.
    /// The multiplayer pages open a socket on this PC only (127.0.0.1), so Windows asks nothing and no other PC sees it.
    /// </summary>
    public sealed class LR2UiTour : MonoBehaviour
    {
        private const string Flag = "-lr2UiTour";
        private string _dir;
        private int _shot;
        private LR2UiTextAudit _audit;
        private bool _keepAlive;

        public static bool Active => LR2Edition.Research && LR2RunFlags.HasFlag(Flag);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (!Active || FindAnyObjectByType<LR2UiTour>() != null) return;
            var go = new GameObject("[LR2 UiTour]");
            DontDestroyOnLoad(go);
            go.AddComponent<LR2UiTour>();
        }

        private void Update()
        {
            if (!_keepAlive) return;
            var me = Combatant.FindLocalPlayer();
            if (me != null && me.Health != null && me.IsAlive) me.Health.Heal(100f);
        }

        private IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex == null) yield break;
            File.WriteAllBytes(Path.Combine(_dir, $"{++_shot:00}_{name}.png"), tex.EncodeToPNG());
            Destroy(tex);
            if (_audit != null) yield return _audit.Measure(name);
            Debug.Log($"[LR2] UiTour: {_shot:00}_{name}");
        }

        private static IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }

        private static IEnumerator Until(Func<bool> done, float give)
        {
            float t = Time.realtimeSinceStartup + give;
            while (!done() && Time.realtimeSinceStartup < t) yield return null;
        }

        private static bool InMenu => FindAnyObjectByType<MainMenuController>() != null && !LR2LoadingIntro.IsCoveringScreen;

        private static void Focus(Component c)
        {
            if (c != null && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(c.gameObject);
        }

        private IEnumerator Start()
        {
            _dir = Path.Combine(LR2RunFlags.Text("-lr2OutDir", "Logs/LR2_Media"), "uitour");
            Directory.CreateDirectory(_dir);
            if (LR2UiTextAudit.Wanted) _audit = new LR2UiTextAudit(_dir);
            string parts = LR2RunFlags.Text("-lr2UiParts", "menu,net,match,spec").ToLowerInvariant();
            if (parts == "study") { yield return Study(); yield break; } // -lr2SbsCheck starts it and quits
            yield return Until(() => InMenu, 60f);
            yield return Wait(2f);
            if (parts.Contains("menu")) yield return Menu();
            if (parts.Contains("net")) yield return Net();
            if (parts.Contains("match")) yield return Match();
            if (parts.Contains("spec")) yield return Spectate();
            if (parts.Contains("ffa")) yield return Mode("ffa", GameModeType.FreeForAll, 11);
            if (parts.Contains("ctf")) yield return Mode("ctf", GameModeType.CaptureTheFlag, 11);
            if (parts.Contains("duel")) yield return Mode("duel", GameModeType.Duel, 1);
            if (parts.Contains("range")) yield return Mode("range", GameModeType.AimLab, 0);
            if (parts.Contains("exp")) yield return Experiment();
            if (parts.Contains("killcam")) yield return Killcam();
            if (parts.Contains("botinfo")) yield return BotInfo();
            if (parts.Contains("blind")) yield return Blind();
            Debug.Log("[LR2] UiTour: done");
            Application.Quit();
        }

        private IEnumerator Menu()
        {
            var menu = FindAnyObjectByType<MainMenuController>();
            if (menu == null) yield break;
            yield return Shot("title");
            Focus(menu.settingsButton);
            yield return Wait(0.5f);
            yield return Shot("title_focus");

            menu.duelButton.onClick.Invoke();
            yield return Wait(1.6f);
            var lobby = FindAnyObjectByType<SkirmishLobby>();
            if (lobby != null)
            {
                yield return Shot("lobby_skirmish");
                foreach (var b in lobby.GetComponentsInChildren<UnityEngine.UI.Button>())
                    if (b.name == "Btn_ADD BOT") { Focus(b); break; }
                yield return Wait(0.4f);
                yield return Shot("lobby_focus");
                lobby.SwitchSection(1);
                yield return Wait(0.6f);
                yield return Shot("lobby_spectate");
                lobby.SwitchSpectateSubMode(true);
                yield return Wait(0.8f);
                yield return Shot("lobby_turing");
                lobby.SwitchSpectateSubMode(false);
                lobby.SwitchSection(2);
                yield return Wait(0.8f);
                yield return Shot("lobby_experiments");
                lobby.SwitchSection(0);
                yield return Wait(0.2f);
                lobby.OnRules?.Invoke();
                yield return Wait(0.8f);
                yield return Shot("mode_rules");
            }
            menu.settingsButton.onClick.Invoke();
            yield return Wait(0.8f);
            yield return Settings(menu.settingsPanel, "settings");
            menu.settingsBackButton.onClick.Invoke();
            yield return Wait(0.6f);
        }

        private IEnumerator Settings(CanvasGroup group, string name)
        {
            var sp = group != null ? group.GetComponentInChildren<SettingsPanel>(true) : null;
            if (sp == null || sp.tabButtons == null) yield break;
            for (int i = 0; i < sp.tabButtons.Length; i++)
            {
                sp.SelectTab(i);
                yield return Wait(0.35f);
                yield return Shot($"{name}_{i}_{sp.tabPanels[i].name.Replace("Tab_", "").ToLowerInvariant()}");
            }
            sp.SelectTab(0);
        }

        private IEnumerator Net()
        {
            LR2.Net.NetConsole.Show();
            yield return Wait(0.8f);
            yield return Shot("net_home");
            var s = LR2.Net.NetSession.Ensure();
            s.StopBrowse();
            if (s.Host(27560))
            {
                s.AddServerBot(1);
                s.AddServerBot(3);
                string[] pages = { "lobby", "network", "conditions", "turing" };
                for (int i = 0; i < pages.Length; i++)
                {
                    LR2.Net.NetConsole.Instance.ShowPage(i);
                    yield return Wait(0.4f);
                    yield return Shot("net_" + pages[i]);
                }
                LR2.Net.NetConsole.Instance.ShowPage(0);
                s.Leave();
            }
            LR2.Net.NetConsole.Instance.Close();
            yield return Wait(0.6f);
        }

        private static void Roster(bool spectate, GameModeType mode, int bots)
        {
            SkirmishSetup.Mode = mode;
            SkirmishSetup.PlayerSpectates = spectate;
            SkirmishSetup.PlayerTeam = spectate ? TeamId.None : TeamId.Alpha;
            SkirmishSetup.BlindMode = false;
            SkirmishSetup.Bots.Clear();
            for (int i = 0; i < bots; i++)
                SkirmishSetup.Bots.Add(new SkirmishBot { team = mode == GameModeType.FreeForAll ? TeamId.None : i % 2 == 0 ? TeamId.Bravo : TeamId.Alpha, difficulty = 1 + i % 3 });
            SkirmishSetup.Active = true;
        }

        private IEnumerator Load(bool spectate, bool curtain, GameModeType mode = GameModeType.TeamDeathmatch, int bots = 7, bool blind = false)
        {
            var lobby = FindAnyObjectByType<SkirmishLobby>(FindObjectsInactive.Include);
            if (lobby == null) yield break;
            LR2Session.SelectedMapIndex = Mathf.RoundToInt(LR2RunFlags.Number("-lr2UiMap", 0f));
            if (spectate) lobby.SwitchSection(1);
            Roster(spectate, mode, bots);
            SkirmishSetup.BlindMode = blind;
            lobby.OnStart?.Invoke(mode);
            if (curtain)
            {
                yield return Wait(0.5f);
                yield return Shot("loading");
            }
            yield return Until(() => MatchManager.Instance != null && !LR2LoadingIntro.IsCoveringScreen, 60f);
        }

        private IEnumerator Match()
        {
            yield return Load(false, true);
            var mm = MatchManager.Instance;
            if (mm == null) { Debug.LogWarning("[LR2] UiTour: no match"); yield break; }
            _keepAlive = true;
            yield return Wait(0.8f);
            yield return Shot("hud_countdown");
            yield return Until(() => mm.State == MatchState.Playing, 20f);
            yield return Wait(5f);
            yield return Shot("hud_rest");

            var me = Combatant.FindLocalPlayer();
            Combatant foe = null;
            foreach (var c in mm.Participants) if (c != null && me != null && c != me && c.Team != me.Team) { foe = c; break; }
            var chat = TacticalChatSystem.Instance;
            if (chat != null)
            {
                chat.PostForPicture("Harker", TeamUtil.FriendlyColor, "Two at the crane, moving left.");
                chat.PostForPicture("Command", new Color(1f, 0.71f, 0.28f), "Alpha, hold the warehouse until the second team is in place.");
                chat.PostForPicture("Vesna", TeamUtil.FriendlyColor, "Copy, covering you.");
                yield return Wait(0.5f);
                yield return Shot("hud_chat");
                chat.ShowTypingForPicture("push left when i throw");
                yield return Wait(0.2f);
                yield return Shot("hud_chat_typing");
                chat.ShowTypingForPicture(null);
            }
            if (me != null && foe != null)
            {
                _keepAlive = false;
                me.Health.Heal(100f);
                // a kill line in the feed and a message, as a fight has them
                for (int i = 0; i < 2; i++)
                {
                    var hit = new DamageInfo
                    {
                        amount = i == 0 ? 60f : 55f, type = DamageType.Bullet, zone = HitZone.Generic, attacker = foe, weaponName = "AK-12",
                        point = me.transform.position + Vector3.up, direction = me.transform.right, normal = -me.transform.right
                    };
                    me.Health.ApplyDamage(ref hit);
                }
                foreach (var c in mm.Participants)
                {
                    if (c == null || c == me || c == foe || !c.IsAlive || c.Team == me.Team) continue;
                    var kill = new DamageInfo { amount = 500f, type = DamageType.Bullet, zone = HitZone.Head, attacker = me, weaponName = "AK-12", point = c.transform.position + Vector3.up * 1.7f, direction = me.transform.forward, normal = -me.transform.forward };
                    c.Health.ApplyDamage(ref kill);
                    break;
                }
                yield return Wait(0.12f);
                yield return Shot("hud_hit_lowhealth");
                yield return Wait(0.7f);
                yield return Shot("hud_kill_popup");
                _keepAlive = true;
            }
            if (OrderWheel.Instance != null)
            {
                OrderWheel.Instance.ShowForPicture(1);
                yield return Wait(0.3f);
                yield return Shot("order_wheel");
                OrderWheel.Instance.ShowForPicture(-1);
            }
            var gm = FindAnyObjectByType<GameMenuController>();
            if (gm != null)
            {
                gm.PictureScoreboard = true;
                yield return Wait(0.3f);
                yield return Shot("scoreboard");
                gm.PictureScoreboard = false;
            }
            var hud = FindAnyObjectByType<HUDController>();
            if (hud != null)
            {
                hud.QaShowFullMap(true);
                yield return Wait(0.4f);
                yield return Shot("full_map");
                hud.QaShowFullMap(false);
            }
            if (gm != null)
            {
                yield return Wait(0.3f);
                gm.Pause();
                yield return Wait(0.5f);
                yield return Shot("pause");
                LR2Confirm.Ask("LEAVE MATCH", "The match in progress is lost.", "MAIN MENU", gm.menuButton, () => { });
                yield return Wait(0.3f);
                yield return Shot("confirm");
                LR2Confirm.Cancel();
                yield return null;
                gm.settingsButton.onClick.Invoke();
                yield return Wait(0.3f);
                yield return Shot("pause_settings");
                gm.settingsBackButton.onClick.Invoke();
                gm.Resume();
            }
            _keepAlive = false;
            if (me != null && me.IsAlive && foe != null)
            {
                var end = new DamageInfo { amount = 500f, type = DamageType.Bullet, zone = HitZone.Head, attacker = foe, weaponName = "AK-12", point = me.transform.position + Vector3.up * 1.6f, direction = me.transform.forward, normal = -me.transform.forward };
                me.Health.ApplyDamage(ref end);
                yield return Wait(1.0f);
                yield return Shot("hud_dead");
            }
            mm.EndMatch();
            yield return Until(() => gm == null || (gm.endPanel != null && gm.endPanel.alpha > 0.9f), 25f);
            yield return Wait(1.4f);
            foreach (var g in FindObjectsByType<UnityEngine.UI.Graphic>(FindObjectsInactive.Exclude))
            {
                var c = g.rectTransform.TransformPoint(g.rectTransform.rect.center);
                if (g.color.a > 0.05f && g.canvasRenderer.GetAlpha() > 0.05f && Mathf.Abs(c.x - Screen.width * 0.5f) < 8f && Mathf.Abs(c.y - Screen.height * 0.5f) < 8f)
                    Debug.Log($"[LR2] UiTour: middle {g.transform.root.name} {g.transform.parent.name}/{g.name} {g.rectTransform.rect.size} {g.color}");
            }
            yield return Shot("end_screen");
            mm.QuitToMenu();
            yield return Until(() => MatchManager.Instance == null && InMenu, 40f);
            yield return Wait(1f);
        }

        /// <summary>Names of 24 letters and scores of three digits: the longest a line has to hold.</summary>
        private static MatchSettings s_limitOf;
        private static int s_limit;
        private static void Longest(MatchManager mm)
        {
            int n = 0;
            if (mm.Settings != null) { s_limitOf = mm.Settings; s_limit = s_limitOf.scoreLimit; s_limitOf.scoreLimit = 900; } // or the match ends at once
            foreach (var c in mm.Participants)
            {
                if (c == null) continue;
                c.DisplayName = "Wolfgang_Marmaduke_" + (10000 + ++n).ToString("00000");
                c.stats.kills = 100 + n * 7;
                c.stats.deaths = 188 - n;
                c.stats.assists = 100 + n;
            }
            mm.NetSetTeamScore(TeamId.Alpha, 188);
            mm.NetSetTeamScore(TeamId.Bravo, 176);
        }

        private IEnumerator Leave(MatchManager mm)
        {
            _keepAlive = false;
            if (s_limitOf != null) { s_limitOf.scoreLimit = s_limit; s_limitOf = null; }
            mm.QuitToMenu();
            yield return Until(() => MatchManager.Instance == null && InMenu, 40f);
            yield return Wait(0.6f);
        }

        private IEnumerator Mode(string name, GameModeType mode, int bots)
        {
            yield return Load(false, false, mode, bots);
            var mm = MatchManager.Instance;
            if (mm == null) yield break;
            _keepAlive = true;
            yield return Until(() => mm.State == MatchState.Playing, 20f);
            yield return Wait(4f);
            yield return Shot(name + "_hud");
            Longest(mm);
            yield return Wait(1f);
            yield return Shot(name + "_hud_longest");
            var gm = FindAnyObjectByType<GameMenuController>();
            if (gm != null)
            {
                gm.PictureScoreboard = true;
                yield return Wait(0.4f);
                yield return Shot(name + "_scores_longest");
                gm.PictureScoreboard = false;
            }
            var hud = FindAnyObjectByType<HUDController>();
            if (hud != null && mode == GameModeType.CaptureTheFlag)
            {
                hud.QaShowFullMap(true);
                yield return Wait(0.4f);
                yield return Shot(name + "_full_map");
                hud.QaShowFullMap(false);
            }
            mm.EndMatch();
            yield return Until(() => gm == null || (gm.endPanel != null && gm.endPanel.alpha > 0.9f), 25f);
            yield return Wait(1.2f);
            yield return Shot(name + "_end_longest");
            yield return Leave(mm);
        }

        /// <summary>The replay of your own death, with a long killer name, and what is on the screen until the respawn.</summary>
        private IEnumerator Killcam()
        {
            yield return Load(false, false);
            var mm = MatchManager.Instance;
            if (mm == null) yield break;
            _keepAlive = true;
            yield return Until(() => mm.State == MatchState.Playing, 20f);
            yield return Wait(7f);
            Longest(mm);
            yield return Wait(0.5f);
            _keepAlive = false;
            var me = Combatant.FindLocalPlayer();
            Combatant foe = null;
            foreach (var c in mm.Participants) if (c != null && me != null && c.Team != me.Team && c.IsAlive) { foe = c; break; }
            if (me != null && foe != null)
            {
                var end = new DamageInfo { amount = 500f, type = DamageType.Bullet, zone = HitZone.Head, attacker = foe, weaponName = "AK-12", point = me.transform.position + Vector3.up * 1.6f, direction = me.transform.forward, normal = -me.transform.forward };
                me.Health.ApplyDamage(ref end);
                yield return Wait(0.7f);
                yield return Shot("death");
                yield return Until(() => KillcamDirector.IsPlaying, 6f);
                yield return Wait(0.8f);
                yield return Shot("killcam");
                yield return Until(() => me == null || me.IsAlive, 20f);
                yield return Wait(0.6f);
                yield return Shot("respawn");
            }
            yield return Leave(mm);
        }

        /// <summary>F3: what a bot thinks, one bot and all of them.</summary>
        private IEnumerator BotInfo()
        {
            yield return Load(true, false);
            var mm = MatchManager.Instance;
            if (mm == null) yield break;
            yield return Until(() => mm.State == MatchState.Playing, 20f);
            yield return Wait(4f);
            for (int i = 1; i <= 2; i++)
            {
                AIBotDebugHUD.SetModeForAudit(i);
                yield return Wait(0.8f);
                yield return Shot(i == 1 ? "bot_info" : "bot_info_all");
            }
            AIBotDebugHUD.SetModeForAudit(-1);
            yield return Leave(mm);
        }

        /// <summary>A blind experiment of two matches: the view during the first, its scores, and the end with the question.</summary>
        private IEnumerator Experiment()
        {
            var lobby = FindAnyObjectByType<SkirmishLobby>(FindObjectsInactive.Include);
            if (lobby == null || lobby.OnStartExperiment == null) yield break;
            var cfg = new ExperimentSessionConfig { sessionName = "UI TOUR", blindCondition = true };
            for (int m = 0; m < 2; m++)
            {
                var spec = ExperimentSessionRunner.MakeMatch("MATCH 0" + (m + 1), false, GameModeType.TeamDeathmatch, 0, 900, 300f, LR2.AI.LLM.LlmIntegrationMode.Off);
                spec.bots.Clear();
                for (int i = 0; i < 11; i++) spec.bots.Add(new ExperimentBotSlot { team = i % 2 == 0 ? TeamId.Bravo : TeamId.Alpha, difficulty = 1 });
                cfg.matches.Add(spec);
            }
            lobby.OnStartExperiment(cfg);
            yield return Until(() => MatchManager.Instance != null && !LR2LoadingIntro.IsCoveringScreen, 60f);
            var mm = MatchManager.Instance;
            if (mm == null) yield break;
            _keepAlive = true;
            yield return Until(() => mm.State == MatchState.Playing, 20f);
            yield return Wait(3f);
            yield return Shot("exp_hud");
            Longest(mm);
            var gm = FindAnyObjectByType<GameMenuController>();
            if (gm != null)
            {
                gm.PictureScoreboard = true;
                yield return Wait(0.4f);
                yield return Shot("exp_scores");
                gm.PictureScoreboard = false;
            }
            mm.EndMatch();
            yield return Wait(0.3f);
            yield return Shot("exp_saving");
            yield return Until(() => gm == null || (gm.endPanel != null && gm.endPanel.alpha > 0.9f), 25f);
            yield return Wait(0.8f);
            yield return Shot("exp_end");
            ExperimentSessionRunner.AbortSession();
            yield return Until(() => MatchManager.Instance == null && InMenu, 15f);
            if (MatchManager.Instance != null) yield return Leave(MatchManager.Instance);
            _keepAlive = false;
        }

        private IEnumerator Blind()
        {
            yield return Load(true, false, GameModeType.TeamDeathmatch, 11, true);
            var mm = MatchManager.Instance;
            if (mm == null) yield break;
            yield return Until(() => mm.State == MatchState.Playing, 20f);
            yield return Wait(4f);
            yield return Shot("blind_watch");
            mm.EndMatch();
            var gm = FindAnyObjectByType<GameMenuController>();
            yield return Until(() => gm == null || (gm.endPanel != null && gm.endPanel.alpha > 0.9f), 25f);
            yield return Wait(1f);
            yield return Shot("blind_end");
            SkirmishSetup.BlindMode = false;
            yield return Leave(mm);
        }

        /// <summary>The side by side study, driven by -lr2SbsCheck on its own: a picture every 2 s.</summary>
        private IEnumerator Study()
        {
            yield return Until(() => SideBySideView.Instance != null, 60f);
            for (int i = 0; i < 12; i++)
            {
                yield return Wait(2f);
                yield return Shot("study_" + i);
            }
        }

        private IEnumerator Spectate()
        {
            yield return Load(true, false);
            var mm = MatchManager.Instance;
            if (mm == null) yield break;
            yield return Until(() => mm.State == MatchState.Playing, 20f);
            yield return Wait(5f);
            yield return Shot("spectate");
            mm.EndMatch();
            var gm = FindAnyObjectByType<GameMenuController>();
            yield return Until(() => gm == null || (gm.endPanel != null && gm.endPanel.alpha > 0.9f), 25f);
            yield return Wait(1f);
            yield return Shot("end_screen_spectate");
            yield return Leave(mm);
        }
    }
}
