using System.Collections.Generic;
using LR2.AI;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.UI.Chat;
using LR2.World;
using UnityEngine;

namespace LR2.UI
{
    /// <summary>
    /// The bots in the chat. This file only tells <see cref="ChatEngine"/> what happens in the match and shows what it writes; who writes,
    /// when and what is decided there. It draws no number from UnityEngine.Random and writes nothing to the match log.
    /// </summary>
    public partial class TacticalChatSystem
    {
        private static ChatMemory s_memory = new ChatMemory();

        private ChatEngine _engine;
        private ChatRules _rules;
        private readonly Dictionary<Combatant, int> _places = new Dictionary<Combatant, int>();
        private readonly List<Combatant> _people = new List<Combatant>(16);
        private readonly List<BotController> _brains = new List<BotController>(16);
        private double _chatNow, _nextPoll, _playingSince = -1;
        private string _lastNote;
        private bool _begun, _ended, _personsTaken;
        private int _seed, _falls, _collapses, _written;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetChatMemory() { s_memory = new ChatMemory(); }

        /// <summary>Scripted runs keep a quiet chat (-lr2Chat turns the bots on there), and so does everything in which a line would tell who is
        /// a bot, or in which the players are recorded ones.</summary>
        private static bool BotsMayWrite
        {
            get
            {
                if (LR2Settings.ChatTone == (int)ChatTone.Off || MatchManager.IsAimLabActive) return false;
                if (LR2RunFlags.IsAutomatedRun && !LR2RunFlags.HasFlag("-lr2Chat")) return false;
                if (MatchManager.NetRole != MatchManager.NetMatchRole.Off) return false;      // lines are not sent: every PC would make up its own
                if (SideBySideView.Instance != null || TelemetryMatchReplayer.IsPlaying || ReplayStudio.IsActive || TuringTestRunner.IsSessionActive) return false;
                return !NetBlind;
            }
        }

        private static bool NetBlind
        {
            get
            {
                var net = LR2.Net.NetSession.Instance;
                return net != null && net.Lobby != null && net.Lobby.blind;
            }
        }

        private void ListenForChat(bool on)
        {
            if (on)
            {
                GameEvents.ShotFired += ChatShot;
                GameEvents.Hit += ChatHit;
                GameEvents.NearMiss += ChatNearMiss;
            }
            else
            {
                GameEvents.ShotFired -= ChatShot;
                GameEvents.Hit -= ChatHit;
                GameEvents.NearMiss -= ChatNearMiss;
            }
        }

        private int Place(Combatant c) => c != null && _places.TryGetValue(c, out int id) ? id : -1;

        private void ChatShot(ShotEvent e) { int id; if (_engine != null && (id = Place(e.shooter)) >= 0) _engine.Busy(_chatNow, id, true); }
        private void ChatNearMiss(NearMissEvent e) { int id; if (_engine != null && (id = Place(e.listener)) >= 0) _engine.Busy(_chatNow, id); }
        private void ChatHit(HitEvent e) { if (_engine != null) _engine.Hit(_chatNow, Place(e.attacker), Place(e.victim)); }

        private void OnKilled(KillEvent e)
        {
            int victim = Place(e.victim);
            if (_engine == null || !_begun || victim < 0) return;
            string gun = e.weaponName ?? "";
            var cause = e.type switch
            {
                DamageType.Bullet => ChatCause.Bullet,
                DamageType.Melee => ChatCause.Knife,
                DamageType.Explosion => gun.StartsWith("Frag", System.StringComparison.OrdinalIgnoreCase) ? ChatCause.Blast : ChatCause.Barrel,
                _ => ChatCause.Other
            };
            var at = e.killer != null ? e.killer.Position : e.victimPosition;
            _engine.Kill(_chatNow, Place(e.killer), victim, cause == ChatCause.Bullet ? gun : "", e.headshot, e.wallbang, cause, e.distance, at.x, at.z);
        }

        /// <summary>The match as the engine sees it, about five times a second.</summary>
        private void FollowTheMatch()
        {
            var mm = MatchManager.Instance;
            if (mm == null) return;
            // a pause stops the clock: nobody types on behind the pause menu
            if (Time.timeScale > 0.01f || mm.State == MatchState.Ended) _chatNow += Mathf.Min(0.25f, Time.unscaledDeltaTime);
            if (_chatNow < _nextPoll) return;
            _nextPoll = _chatNow + 0.2;

            var state = mm.State;
            if (_ended && (state == MatchState.Countdown || state == MatchState.Playing)) DropEngine();       // the next match in the same scene
            if (!BotsMayWrite) { if (_engine != null && !_ended) DropEngine(); return; }
            if (_engine == null)
            {
                if ((state != MatchState.Countdown && state != MatchState.Playing) || mm.Participants.Count == 0) return;
                MakeEngine(mm);
            }
            _rules.tone = (ChatTone)LR2Settings.ChatTone;       // the player may change it in the pause menu
            Newcomers(mm);
            if (state == MatchState.Playing && !_begun)
            {
                _begun = true;
                _playingSince = _chatNow;
                _engine.Begin(_chatNow);
            }
            if (state == MatchState.Playing) Watch();
            if (state == MatchState.Ended && _begun && !_ended)
            {
                _ended = true;
                _engine.End(_chatNow, Place(mm.WinnerCombatant), (int)mm.WinnerTeam, mm.IsDraw);
                Debug.Log(System.FormattableString.Invariant($"[LR2] Chat: seed {_seed}, {_people.Count} players, {_written} lines in {(_chatNow - _playingSince) / 60.0:0.0} min"));
            }
            _engine.Tick(_chatNow);
        }

        private void MakeEngine(MatchManager mm)
        {
            var s = mm.Settings;
            _seed = LR2.AI.LLM.MindRandom.Combine(System.Environment.TickCount, s_memory.match + 1);
            _rules = new ChatRules
            {
                tone = (ChatTone)LR2Settings.ChatTone,
                teams = mm.IsTeamMode,
                killScore = s == null || s.mode != GameModeType.CaptureTheFlag,
                scoreLimit = mm.ScoreLimit,
                timeLimit = s != null ? s.timeLimitSeconds : mm.TimeRemaining,
                respawnSeconds = s != null ? s.respawnDelay : 3f,
                countdown = Mathf.Max(0.5f, mm.State == MatchState.Countdown ? mm.CountdownRemaining : 0.5f),
                map = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name
            };
            _engine = new ChatEngine(_seed, _rules, s_memory);
            _engine.Sent = ShowBotLine;
            _written = 0;
            _falls = LR2Levolution.Falls;
            _collapses = CellWall.Collapses;
            Newcomers(mm);
            if (mm.State == MatchState.Countdown) _engine.Lobby(_chatNow);
        }

        private void DropEngine()
        {
            _engine = null;
            _places.Clear();
            _people.Clear();
            _brains.Clear();
            _begun = _ended = _personsTaken = false;
        }

        private void Newcomers(MatchManager mm)
        {
            var list = mm.Participants;
            for (int i = 0; i < list.Count; i++)
            {
                var c = list[i];
                if (c == null || _places.ContainsKey(c) || c.GetComponent<SoldierController>() == null) continue;
                bool person = c.IsLocalPlayer || c.IsRemoteHuman || !c.IsBot;
                _places[c] = _engine.Add(c.DisplayName, (int)c.Team, person);
                _people.Add(c);
                _brains.Add(person ? null : c.GetComponent<BotController>());
            }
        }

        private void Watch()
        {
            for (int id = 0; id < _people.Count; id++)
            {
                var c = _people[id];
                if (c == null) { _engine.Leave(id); continue; }
                if (!c.IsAlive) continue;
                _engine.Respawn(_chatNow, id);
                var b = _brains[id];
                if (b != null && b.Blackboard != null && b.Blackboard.targetVisible) _engine.Busy(_chatNow, id);
            }
            // an LLM bot is somebody already; in a blind match nobody may be able to read that from the chat
            if (!_personsTaken && _chatNow - _playingSince > 1.0)
            {
                _personsTaken = true;
                if (!SkirmishSetup.BlindMode && !ExperimentSessionRunner.IsSessionActive)
                    for (int id = 0; id < _brains.Count; id++)
                    {
                        var person = _brains[id] != null ? _brains[id].Person : null;
                        if (person != null) _engine.PersonOf(id)?.Take(person.calm, person.courage, person.company);
                    }
            }
            if (LR2Levolution.Falls > _falls)
            {
                _falls = LR2Levolution.Falls;
                _engine.BigFall(_chatNow);
            }
            for (int now = CellWall.Collapses; _collapses < now; _collapses++) _engine.WallFell();
            var sky = WeatherSystem.Instance;
            _engine.Weather(sky != null && sky.EffectiveRain > 0.25f, sky != null && WeatherSystem.Night > 0.6f);
        }

        private void ShowBotLine(ChatOut line)
        {
            var c = _people[line.from];
            if (c == null) return;
            _written++;
            if (line.team && (_playerCombatant == null || TeamUtil.AreHostile(_playerCombatant, c))) return;        // the other team's own chat
            Post(c.DisplayName + (line.team ? " [TEAM]" : ""), ColorOf(c), line.text);
        }

        /// <summary>The LLM commander has a new plan and gave these orders. Team mates of the player read a call of two or three words, typed by a
        /// bot; nobody else sees anything, and nothing shows where it would tell who is an LLM bot. The plan itself is in the commander's log.</summary>
        public void CallPlan(TeamId team, Combatant speaker, string plan, ChatCall.Order order)
        {
            if (_engine == null || !_begun || _ended || !BotsMayWrite || SkirmishSetup.BlindMode) return;
            if (_playerCombatant == null || TeamUtil.AreHostile(_playerCombatant.Team, team)) return;
            int id = Place(speaker);
            if (speaker != null && id < 0) return;
            _engine.Call(_chatNow, (int)team, id, plan, order);
        }

        /// <summary>A note about the setup of the game ("no LLM key"), once, and not where it would tell who is an LLM bot.</summary>
        public void PostNote(string text)
        {
            if (_lastNote == text || SkirmishSetup.BlindMode || NetBlind || SideBySideView.Instance != null || TuringTestRunner.IsSessionActive) return;
            _lastNote = text;
            Enqueue(0f, "COMMS", new Color(0.95f, 0.74f, 0.28f), text);
        }

        /// <summary>The player wrote something that is no order.</summary>
        private void TellBots(string msg)
        {
            int id = Place(_playerCombatant);
            if (_engine != null && id >= 0) _engine.PersonSaid(_chatNow, id, msg, false);
        }
    }
}
