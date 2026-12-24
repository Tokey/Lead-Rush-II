using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using LR2.AI;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World
{
    /// <summary>
    /// 12-24: <c>-lr2ExpRun &lt;queue.json&gt; [-lr2ExpSeconds 20] [-lr2ExpFrom 1] [-lr2ExpCount 12]</c> plays a queue of the EXPERIMENTS tab
    /// by itself, to know that it is right before a person spends an hour on it. Every match runs in the world and with the settings of a
    /// person's game (the flag is not an automation flag), a bot steers the player's soldier, and what the match really runs with is
    /// compared with the queue: map, mode, clock, limit, respawn, gun, sight, muzzle, opponents, big event, dust, ray tracing. One line
    /// per match, PASS or FAIL, and the game closes. Seconds 0: the match runs to its own end.
    /// The queue in the tab is not touched; the logs go into the Data folder of the copy that runs.
    /// </summary>
    internal sealed class LR2ExpRun : MonoBehaviour
    {
        private const string Flag = "-lr2ExpRun";
        public static bool Asked => LR2Edition.Research && LR2RunFlags.HasFlag(Flag);

        private static bool s_begun;
        private int _failed, _matches, _errors;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_begun = false;

        /// <summary>Called by the main menu once it can start sessions.</summary>
        public static void TryStartFromMenu(Action<ExperimentSessionConfig> start)
        {
            if (!Asked || s_begun || start == null) return;
            s_begun = true;
            Application.runInBackground = true;
            var go = new GameObject("[LR2 ExpRun]");
            DontDestroyOnLoad(go);
            var run = go.AddComponent<LR2ExpRun>();
            run.StartCoroutine(run.Run(start));
        }

        private void OnEnable() => Application.logMessageReceived += OnLog;
        private void OnDisable() => Application.logMessageReceived -= OnLog;

        private void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error) _errors++;
        }

        private IEnumerator Run(Action<ExperimentSessionConfig> start)
        {
            ExperimentSessionConfig cfg = null;
            string path = LR2RunFlags.Text(Flag, "");
            try { cfg = JsonUtility.FromJson<ExperimentSessionConfig>(File.ReadAllText(path)); }
            catch (Exception e) { Debug.LogError($"[LR2] ExpRun: {path} cannot be read: {e.Message}"); }
            int from = Mathf.Max(0, (int)LR2RunFlags.Number("-lr2ExpFrom", 1f) - 1), count = Mathf.Max(1, (int)LR2RunFlags.Number("-lr2ExpCount", 999f));
            if (cfg?.matches != null) cfg.matches = cfg.matches.GetRange(Mathf.Min(from, cfg.matches.Count), Mathf.Clamp(cfg.matches.Count - from, 0, count));
            if (cfg?.matches == null || cfg.matches.Count == 0) { Debug.Log("[LR2] ExpRun: FAIL no matches"); Application.Quit(1); yield break; }

            float seconds = LR2RunFlags.Number("-lr2ExpSeconds", 20f);
            yield return new WaitForSecondsRealtime(2f);
            Debug.Log($"[LR2] ExpRun: \"{cfg.sessionName}\", {cfg.matches.Count} matches, plain world {cfg.plainWorld}, blind {cfg.blindCondition}, shuffled {cfg.randomizeOrder}");
            start(cfg);
            for (int i = 0; i < cfg.matches.Count; i++)
            {
                MatchManager mm = null;
                float until = Time.realtimeSinceStartup + 120f;
                while (Time.realtimeSinceStartup < until && ((mm = MatchManager.Instance) == null || mm.State != MatchState.Playing || ExperimentSessionRunner.CurrentQueueIndex != i)) yield return null;
                if (mm == null || mm.State != MatchState.Playing) { Fail($"match {i + 1} did not begin within 120 s"); break; }
                yield return new WaitForSecondsRealtime(2f);
                Check(i, ExperimentSessionRunner.CurrentMatchSpec, mm);
                Pilot();
                int frames = Time.frameCount;
                float began = Time.realtimeSinceStartup, slowest = 0f;
                float limit = seconds > 0f ? seconds : (mm.Settings != null ? mm.Settings.timeLimitSeconds : 600f) + 30f;
                while (mm != null && mm.State == MatchState.Playing && Time.realtimeSinceStartup - began < limit) { slowest = Mathf.Max(slowest, Time.unscaledDeltaTime); yield return null; }
                float ran = Time.realtimeSinceStartup - began;
                string score = "";
                foreach (var c in Combatant.All) if (c != null) score += $" {c.DisplayName} {c.stats.kills}:{c.stats.deaths}";
                Debug.Log(FormattableString.Invariant($"[LR2] ExpRun: match {i + 1} ran {ran:0} s at {(Time.frameCount - frames) / Mathf.Max(0.01f, ran):0} frames a second, slowest frame {slowest * 1000f:0} ms;{score}"));
                if (mm != null && mm.State == MatchState.Playing) mm.EndMatch();
                yield return new WaitForSecondsRealtime(1f);
                until = Time.realtimeSinceStartup + 60f;
                while (Time.realtimeSinceStartup < until && !ExperimentTelemetryRecorder.IsIdleOrSaveComplete) yield return null;
                yield return new WaitForSecondsRealtime(1f);
                ExperimentSessionRunner.AdvanceToNextMatch();
                yield return null;
            }
            yield return new WaitForSecondsRealtime(3f);
            Debug.Log($"[LR2] ExpRun: {(_failed == 0 && _matches == cfg.matches.Count ? "PASS" : "FAIL")}, {_matches} of {cfg.matches.Count} matches as in the queue, {_failed} faults, {_errors} errors in the log; {ExperimentSessionRunner.JustCompletedSummary}");
            Application.Quit(_failed == 0 ? 0 : 1);
        }

        private void Fail(string what)
        {
            _failed++;
            Debug.Log("[LR2] ExpRun: FAIL " + what);
        }

        private void Check(int i, ExperimentMatchSpec want, MatchManager mm)
        {
            var wrong = new List<string>();
            void Same(string what, object is_, object should) { if (!Equals(is_, should)) wrong.Add($"{what} {is_} instead of {should}"); }
            var s = mm.Settings;
            Same("map", UnityEngine.SceneManagement.SceneManager.GetActiveScene().name, LR2Session.MapScenes[want.mapIndex]);
            Same("mode", s.mode, want.mode);
            Same("clock", s.timeLimitSeconds, want.timeLimitSeconds);
            Same("limit", s.scoreLimit, want.scoreLimit);
            Same("respawn", s.respawnDelay, want.respawnDelay);
            Same("gun", LR2Session.SelectedPrimaryWeapon, want.playerWeapon);
            Same("sight", LR2Session.SelectedPrimaryScope, want.playerScope);
            if (want.playerMuzzle >= 0) Same("muzzle", LR2Session.SelectedMuzzle, want.playerMuzzle);
            var me = mm.LocalPlayer;
            var gun = me != null && me.TryGetComponent(out SoldierController soldier) ? soldier.ActiveFirearm : null;
            string held = gun != null ? gun.DisplayName : "nothing";
            var bots = new List<string>();
            foreach (var c in Combatant.All)
                if (c != null && c != me && c.TryGetComponent(out BotController b)) bots.Add($"{b.Archetype} {b.HumanSubtype} {b.TierIndex}{(b.IsAdaptiveMode ? " adaptive" : "")}");
            var asked = new List<string>();
            foreach (var b in want.bots) asked.Add($"{b.ResolvedArchetype} {b.humanSubtype} {b.difficulty}");
            bots.Sort(StringComparer.Ordinal);
            asked.Sort(StringComparer.Ordinal);
            Same("opponents", string.Join(", ", bots), string.Join(", ", asked));
            bool plain = ExperimentSessionRunner.ActiveConfig.plainWorld;
            if (plain)
            {
                Same("big event", LR2Levolution.Enabled || LR2Levolution.Stacks.Count > 0, false);
                Same("dust", LR2DustSim.Enabled || LR2DustSim.Instance != null, false);
                Same("ray tracing", LR2RayTracingController.DxrActive, false);
            }
            _matches++;
            Debug.Log($"[LR2] ExpRun: {(wrong.Count == 0 ? "PASS" : "FAIL")} match {i + 1} {want.label}: {UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}, {s.mode}, {s.timeLimitSeconds:0} s, {s.scoreLimit} kills, respawn {s.respawnDelay:0.0} s, " +
                      $"{held}, {LR2Session.ScopeNames[LR2Session.SelectedPrimaryScope]}, {LR2Session.MuzzleNames[LR2Session.SelectedMuzzle]}; against {string.Join(", ", bots)}; big event {LR2Levolution.Enabled}, dust {LR2DustSim.Enabled}, ray tracing {LR2RayTracingController.DxrActive}" +
                      (wrong.Count == 0 ? "" : "; WRONG: " + string.Join("; ", wrong)));
            if (wrong.Count > 0) _failed++;
        }

        /// <summary>A bot steers the player's soldier, as in the playtest robot, so that the match has shots, hits and deaths to log.</summary>
        private static void Pilot()
        {
            var me = MatchManager.Instance != null ? MatchManager.Instance.LocalPlayer : null;
            if (me == null) return;
            var go = me.gameObject;
            if (go.TryGetComponent(out PlayerInputSource keys)) keys.enabled = false;
            if (!go.TryGetComponent(out NavMeshAgent _))
            {
                var agent = go.AddComponent<NavMeshAgent>();
                agent.radius = 0.35f;
                agent.height = 1.8f;
                agent.speed = 5f;
                agent.acceleration = 40f;
                agent.angularSpeed = 720f;
            }
            if (!go.TryGetComponent(out BotController bot)) bot = go.AddComponent<BotController>();
            bot.enabled = true;
        }
    }
}
