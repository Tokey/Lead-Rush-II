using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace LR2.World
{
    /// <summary>
    /// <c>-lr2MapTrip Jungle,Foundry,Desert,Jungle [-lr2MapTripSeconds 20]</c> (Research): from the menu into a match on each map and back to
    /// the menu, by the menu's own way and behind the loading curtain, as a person would. Pictures of the picker, the curtain and the match
    /// (<c>-lr2OutDir</c>); lines <c>[LR2] MAP TRIP</c> with the times, the sounds that play, and after every return what the map left behind:
    /// <see cref="LR2MemoryCensus"/> of the menu, and every picture, material and mesh that the first menu did not have. Not an automation
    /// flag: weather and effects are those of live play. The saved choice of the map is given back.
    /// </summary>
    internal sealed class LR2MapTrip : MonoBehaviour
    {
        private static LR2MapTrip s_trip;

        private Action _start;
        private MainMenuController _menu;
        private Action _lobby;
        private int _saved, _errors;
        private float _loaded, _longest;
        private readonly HashSet<Object> _first = new HashSet<Object>();

        /// <summary>Called by every new main menu: <paramref name="start"/> plays a match with the lobby's bots, <paramref name="lobby"/> opens the lobby.</summary>
        internal static void TryStartFromMenu(MainMenuController menu, Action start, Action lobby)
        {
            if (!LR2Edition.Research || !LR2RunFlags.HasFlag("-lr2MapTrip")) return;
            bool first = s_trip == null;
            if (first)
            {
                var go = new GameObject("[LR2 MapTrip]");
                DontDestroyOnLoad(go);
                s_trip = go.AddComponent<LR2MapTrip>();
                s_trip._saved = LR2Session.SelectedMapIndex;
#if !UNITY_EDITOR
                Application.runInBackground = true;
#endif
            }
            s_trip._menu = menu; s_trip._start = start; s_trip._lobby = lobby;
            if (first) s_trip.StartCoroutine(s_trip.Run());
        }

        /// <summary>-lr2MapTripWatch: only bots play. Else the player has a soldier, steered by a bot, and the HUD of a person.</summary>
        internal static bool Watches => LR2RunFlags.HasFlag("-lr2MapTripWatch");

        private void Update() => _longest = Mathf.Max(_longest, Time.unscaledDeltaTime);
        private void OnEnable() { Application.logMessageReceived += OnLog; SceneManager.sceneLoaded += OnLoaded; }
        private void OnDisable() { Application.logMessageReceived -= OnLog; SceneManager.sceneLoaded -= OnLoaded; }
        private void OnLog(string message, string stack, LogType type) { if (type == LogType.Exception || type == LogType.Error) _errors++; }
        private void OnLoaded(Scene scene, LoadSceneMode mode) => _loaded = Time.realtimeSinceStartup;
        private void OnApplicationQuit() => LR2Session.SelectedMapIndex = _saved;

        private static void Say(string text) => Debug.Log("[LR2] MAP TRIP " + text);

        private static IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            string dir = LR2RunFlags.Text("-lr2OutDir", "Logs");
            Directory.CreateDirectory(dir);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
            yield return null;
        }

        private static IEnumerator Until(Func<bool> done, float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!done() && Time.realtimeSinceStartup < end) yield return null;
        }

        private IEnumerator Run()
        {
            float seconds = LR2RunFlags.Number("-lr2MapTripSeconds", 20f);
            yield return InMenu("menu 0", true);
            int n = 0;
            foreach (string word in LR2RunFlags.Text("-lr2MapTrip", "Jungle").Split(','))
            {
                n++;
                int map = Array.FindIndex(LR2Session.MapScenes, s => s.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0);
                if (!LR2Session.IsMapAvailable(map)) { Say($"{n} {word}: not in this build"); continue; }
                string scene = LR2Session.MapScenes[map];

                // the picker, as the lobby shows it: one step onto the map from the one before it
                for (int i = 0; i < 20 && LR2Session.StepMap(LR2Session.SelectedMapIndex, 1, true) != map; i++) LR2Session.SelectedMapIndex = LR2Session.StepMap(LR2Session.SelectedMapIndex, 1, true);
                LR2Session.SelectedMapIndex = LR2Session.StepMap(LR2Session.SelectedMapIndex, 1, true);
                Say($"{n} {word}: picker reaches it {LR2Session.SelectedMapIndex == map}, {LR2Session.AvailableMapCount} maps, picture {(Resources.Load<Sprite>(LR2Session.PreviewResourcePath(map)) != null ? "there" : "MISSING")}");
                _menu.SelectMap(map);
                _lobby();
                yield return new WaitForSecondsRealtime(1.5f);
                yield return Shot($"{n}_{word}_picker");

                float asked = Time.realtimeSinceStartup;
                _loaded = 0f;
                _longest = 0f;
                _start();
                yield return Until(() => LR2LoadingIntro.IsCoveringScreen, 5f);
                float shown = 0f;
                bool mid = false, late = false;
                float end = asked + 120f;
                while ((_loaded <= 0f || LR2LoadingIntro.IsCoveringScreen) && Time.realtimeSinceStartup < end)
                {
                    if (!mid && Time.realtimeSinceStartup - asked > 0.5f) { mid = true; yield return Shot($"{n}_{word}_curtain"); }
                    if (!late && _loaded > 0f) { late = true; yield return Shot($"{n}_{word}_curtain2"); }
                    if (shown == 0f && LR2LoadingIntro.Instance != null && !LR2LoadingIntro.IsOpaque) shown = Time.realtimeSinceStartup;
                    yield return null;
                }
                Say(FormattableString.Invariant($"{n} {word}: scene read after {_loaded - asked:0.0} s, curtain opens after {shown - asked:0.0} s, longest single frame {_longest:0.0} s"));
                LR2Session.SelectedMapIndex = _saved;
                yield return Until(() => MatchManager.Instance != null && MatchManager.Instance.State == MatchState.Playing, 60f);
                var mm = MatchManager.Instance;
                if (SceneManager.GetActiveScene().name != scene || mm == null || mm.State != MatchState.Playing) { Say($"{n} {word}: FAIL no match, scene {SceneManager.GetActiveScene().name}"); break; }
                if (!Watches) LR2ExpRun.Pilot();
                yield return new WaitForSecondsRealtime(seconds * 0.5f);
                yield return Shot($"{n}_{word}_match");
                Sounds(n + " " + word);
                yield return new WaitForSecondsRealtime(seconds * 0.5f);
                int shots = 0, kills = 0;
                foreach (var c in Combatant.All) if (c != null) { shots += c.stats.shotsFired; kills += c.stats.kills; }
                Say($"{n} {word}: {Combatant.All.Count} soldiers, {shots} shots, {kills} kills, clock {mm.ElapsedPlayingSeconds:0} s");
                mm.QuitToMenu();
                yield return InMenu("menu " + n + " after " + word, false);
            }
            Say($"done, {_errors} errors in the log");
            LR2Session.SelectedMapIndex = _saved;
            Application.Quit(_errors == 0 ? 0 : 1);
        }

        private IEnumerator InMenu(string label, bool first)
        {
            yield return null;
            yield return Until(() => SceneManager.GetActiveScene().name == LR2Session.MenuScene && !LR2LoadingIntro.IsCoveringScreen, 90f);
            yield return new WaitForSecondsRealtime(4f);
            if (!first) yield return Shot(label.Replace(' ', '_'));
            Sounds(label);
            LR2MemoryCensus.Take(LR2Session.MenuScene, label);
            var now = new List<Object>();
            foreach (var o in Resources.FindObjectsOfTypeAll<Object>())
                if (o is Mesh || o is Material || o is Texture || o is AudioClip || o is GameObject) now.Add(o);
            if (first) { foreach (var o in now) _first.Add(o); yield break; }
            var sb = new StringBuilder();
            foreach (var kind in now.Where(o => !_first.Contains(o)).GroupBy(o => o.GetType().Name).OrderByDescending(k => k.Count()))
            {
                long bytes = kind.Sum(o => o is GameObject ? 0L : UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(o));
                sb.Append(FormattableString.Invariant($"\n    {kind.Key} {kind.Count()}, {bytes / 1048576f:0.0} MB:"));
                foreach (var name in kind.GroupBy(o => Plain(o.name)).OrderByDescending(g => g.Count()).Take(14)) sb.Append($" {name.Key} x{name.Count()},");
            }
            Say(label + ": there, and not in the first menu:" + sb);
        }

        private static string Plain(string name) => new string((name ?? "").Where(c => !char.IsDigit(c)).ToArray());

        private static void Sounds(string label)
        {
            var playing = FindObjectsByType<AudioSource>().Where(a => a.isPlaying && a.clip != null && a.volume > 0.001f)
                .GroupBy(a => a.clip.name).Select(g => g.Count() > 1 ? g.Key + " x" + g.Count() : g.Key);
            Say(label + ": sounds " + string.Join(", ", playing));
        }
    }
}
