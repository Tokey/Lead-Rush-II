using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using LR2.Audio;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using LR2.Weapons;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LR2.World
{
    /// <summary>
    /// 12-22 (owner: "make sure, Turing side by side runs flawlessly with new data"): plays a piece of every pair of a sitting in the real
    /// side by side view, and compares what is drawn with the log.
    /// <c>-lr2SbsCheck &lt;folder&gt; [-lr2SbsPairs 1-4] [-lr2SbsSeconds 15] [-lr2SbsStart 42] [-lr2SbsShots 0.3,1] [-lr2OutDir &lt;folder&gt;]</c>: the folder of a sitting, or one with several. The first
    /// round of pairs has every match once, each with another of its bots; the numbers after it are the other bots. Without
    /// -lr2SbsPairs: the first round (12 matches take about 4 minutes). -lr2SbsStart: every piece begins at this time of its log.
    /// -lr2SbsShots: further pictures, so many seconds into the clip (below 2).
    /// It is not one of the scripted runs of <see cref="LR2RunFlags"/>: curtain, light, weather and effects are those of the owner's
    /// play. It is silent, keyboard and mouse do nothing, and its made-up answers go to the output folder.
    /// Output: &lt;-lr2OutDir&gt;/sbscheck: sbscheck_*.csv (a line for each pair), sbscheck_*.txt, two pictures of each pair.
    /// Exit code: 0 all is well, 1 a pair has a fault, 2 no pairs, 3 it did not start, 5 out of time, 6 a fault of the check itself.
    /// </summary>
    [DefaultExecutionOrder(20000)]
    public sealed class SideBySideCheck : MonoBehaviour
    {
        private const string Flag = "-lr2SbsCheck";
        // ---- what counts as well
        private const float MaxLoad = 25f;                    // s, from the click to the first moving picture
        private const float MaxStartFrame = 50f, MaxFrame = 100f;    // ms: in the first two seconds, and after
        private const int MaxLongFrames = 3;                  // frames over 50 ms in a piece of 5 to 7 s
        private const float MinFps = 30f;
        private const float MaxDrift = 4f;                    // ms between the halves; a sample of the pose log is 16.7 ms
        private const float MaxViewDegrees = 0.5f, MaxEyeCm = 1f, MaxFov = 0.2f, MaxMuzzleMm = 10f;
        private const float MaxPlaceCm = 30f, MeanPlaceCm = 6f;      // Ticks and pose log are not sampled in the same frame
        private const float MaxWrongSeconds = 1.6f;           // a change of the gun takes this long
        private static readonly float ClipSeconds = Mathf.Clamp(LR2RunFlags.Number("-lr2SbsSeconds", 15f), 15f, 600f);

        private static SideBySideCheck s_run;
        private static bool s_over;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_run = null; s_over = false; SideBySideView.Scripted = false; ReplayStudio.ExportTo = null; }

#if !UNITY_EDITOR
        /// <summary>The run goes on when another window has the focus, from the boot screen on.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void KeepAlive() { if (LR2RunFlags.HasFlag(Flag)) Application.runInBackground = true; }
#endif

        private Func<SideBySideConfig, List<SideBySidePair>, bool> _start;
        private int _menus;                                   // how often the main menu has come up
        private string _out, _tag;
        private readonly List<string> _faults = new List<string>();     // of the whole run
        private readonly List<Row> _rows = new List<Row>();
        private float _deadline = float.MaxValue;
        private bool _stuck, _noPicture;
        private readonly byte[][] _picture = new byte[2][];   // the two pictures of a pair, used again
        private int _pictures;

        /// <summary>Called by the main menu each time it comes up.</summary>
        public static void TryStartFromMenu(Func<SideBySideConfig, List<SideBySidePair>, bool> start)
        {
            string dir = LR2RunFlags.Text(Flag, "");
            if (!LR2Edition.Research || dir.Length == 0 || start == null || s_over) return;
            if (s_run == null)
            {
                var go = new GameObject("[LR2 SideBySideCheck]");
                DontDestroyOnLoad(go);
                s_run = go.AddComponent<SideBySideCheck>();
                s_run.Begin(dir);
            }
            s_run._start = start;
            s_run._menus++;
        }

        // ---------------------------------------------------------------------------------------------------------------- one pair

        private sealed class Row
        {
            public int number;
            public SideBySidePair pair;
            public string scene = "study";                    // what the piece was chosen for
            public float at = -1f;                            // log time of that
            public string action = "";
            public float load, startLongest, longest, fps, low, jumpMs;
            public int over50, frames;
            public readonly List<float> ms = new List<float>(1024);
            public float driftSum, driftMax;
            public int driftFrames, lost;
            public readonly Seen[] seen = { new Seen(), new Seen() };
            public string gave = "", world = "", worldNote = "", shown = "";
            public int errors, warnings;
            public float managedMb, processMb;
            public string drawn = "";                         // ray tracing, the memory of the graphics card, the parts of a frame
            public double cpuMain, cpuRender, gpu;            // ms, added up
            public int timed;
            public readonly List<string> faults = new List<string>();
        }

        /// <summary>The errors of one half.</summary>
        private sealed class Seen
        {
            public int placeFar; public string placeNote = "";
            public float placeSum, placeMax, viewMax, eyeMax, fovMax, muzzleMax;
            public int places, views, muzzles, arms, waited;                        // arms: how often a gun was in his hands when the muzzle was asked for; waited: frames in which he was dead and there was nothing to compare
            public float gunWrong, sightWrong, muffleWrong, lifeWrong;      // longest time in a row, s
            public float gunSince = -1f, sightSince = -1f, muffleSince = -1f, lifeSince = -1f;
        }

        // ---------------------------------------------------------------------------------------------------------------- the run

        private void Begin(string dir)
        {
            SideBySideView.Scripted = true;
            _out = Path.Combine(LR2RunFlags.Text("-lr2OutDir", "Logs/LR2_Media"), "sbscheck");
            Directory.CreateDirectory(_out);
            ReplayStudio.ExportTo = Path.Combine(_out, "answers");
            string part = LR2RunFlags.Text("-lr2SbsPairs", "");
            _tag = part.Length > 0 ? part.Replace(',', '_') : "all";
            try { File.Delete(Path.Combine(_out, $"sbscheck_{_tag}.txt")); } catch (Exception) { }
            if (Keyboard.current != null) InputSystem.DisableDevice(Keyboard.current);
            if (Mouse.current != null) InputSystem.DisableDevice(Mouse.current);
            Application.logMessageReceived += OnLog;
            StartCoroutine(Guarded(Run(dir, part)));
        }

        private void OnDestroy() => Application.logMessageReceived -= OnLog;

        /// <summary>A fault in the check ends the game with a code instead of leaving it open; Unity would drop the coroutine and wait for ever.</summary>
        private IEnumerator Guarded(IEnumerator body)
        {
            var calls = new Stack<IEnumerator>();
            calls.Push(body);
            while (calls.Count > 0)
            {
                bool more;
                try { more = calls.Peek().MoveNext(); }
                catch (Exception e)
                {
                    Fault("the check itself: " + e);
                    End(6);
                    yield break;
                }
                if (!more) { calls.Pop(); continue; }
                object wait = calls.Peek().Current;
                if (wait is IEnumerator inner && !(wait is CustomYieldInstruction)) calls.Push(inner);
                else yield return wait;
            }
        }

        private IEnumerator Run(string dir, string part)
        {
            yield return Until(() => !LR2LoadingIntro.IsCoveringScreen, 300f, "the main menu does not come up");
            yield return new WaitForSecondsRealtime(1f);
            Note($"{DateTime.Now:yyyy-MM-dd HH:mm} v{Application.version}, {Screen.width}x{Screen.height}, {SystemInfo.graphicsDeviceName}, {SystemInfo.processorType}");
            var cfg = Config();
            var all = ReplayStudio.PairsUnder(dir, cfg);
            if (all.Count == 0) { Fault("no recorded person with bots under " + dir); End(2); yield break; }
            Listed(all, dir);
            var pairs = Part(all, part);
            if (pairs.Count == 0) { Fault($"no pairs {part}, there are {all.Count}"); End(2); yield break; }
            _deadline = Time.realtimeSinceStartup + 120f + 60f * pairs.Count;

            string ownDir = Path.Combine(TuringTestRunner.TuringLogsRoot, "SideBySide");
            int ownBefore = Files(ownDir);
            string picks = Picks();
            var numbers = new List<int>();
            for (int i = 0; i < pairs.Count; i++)
            {
                var r = new Row { number = all.IndexOf(pairs[i]) + 1, pair = pairs[i] };
                numbers.Add(r.number);
                ChooseWindow(r);
                _rows.Add(r);
            }
            for (int i = 0; i < pairs.Count; i++) pairs[i].index = i;
            float asked = Time.realtimeSinceStartup;
            if (!_start(cfg, pairs)) { Fault("the view did not start: " + ReplayStudio.LastError); End(3); yield break; }
            for (int i = 0; i < pairs.Count && !_stuck; i++)
            {
                yield return One(_rows[i], asked);
                asked = _askedAt;
                Judge(_rows[i]);
            }
            if (!_stuck) yield return Results(pairs.Count);
            if (!_stuck) yield return Leave(null);
            if (!_stuck && numbers[0] == 1) yield return LeaveInTheMiddle(pairs);
            if (Files(ownDir) != ownBefore) Fault("answers of the check are among those of the owner: " + ownDir);
            if (!_stuck && Picks() != picks) Fault($"the owner's picks were {picks}, now {Picks()}");
            Memory();
            Table();
            bool well = _faults.Count == 0 && _rows.TrueForAll(r => r.faults.Count == 0);
            Note(well ? "ALL IS WELL" : "FAULTS: " + string.Join(" | ", _faults) + (_rows.Exists(r => r.faults.Count > 0) ? " | see the pairs" : ""));
            End(well ? 0 : 1);
        }

        private static SideBySideConfig Config() => new SideBySideConfig { pairSeconds = ClipSeconds, moments = TuringMomentMode.Gunfight };

        /// <summary>The matches as the page lists them, and what a study with the usual settings would take.</summary>
        private void Listed(List<SideBySidePair> all, string dir)
        {
            var seen = new HashSet<string>();
            foreach (var p in all)
            {
                var g = p.segments[0];
                if (seen.Add(g.matchDir))
                    Note($"pair {all.IndexOf(p) + 1}: match {g.sessionLabel}/{g.matchLabel}: {g.sceneName}, {g.modeName}, log version {g.schema}, person {g.humanId} with {LR2Session.PrimaryWeaponNames[g.weaponIndex]} + {LR2Session.ScopeNames[g.scopeIndex]}, " +
                         $"bots {p.botArchetype} x{all.FindAll(o => o.segments[0].matchDir == g.matchDir).Count}, pose log {(PoseReplayDriver.PosePathFor(g.ticksCsvPath) != null ? "yes" : "no")}");
            }
            int folders = 0;
            foreach (var meta in Directory.GetFiles(dir, "Meta_*.json", SearchOption.AllDirectories))
                if (!Path.GetDirectoryName(meta).EndsWith("_unfinished", StringComparison.OrdinalIgnoreCase)) folders++;
            Note($"{seen.Count} of {folders} match folders listed, {all.Count} pairs");
            foreach (string sitting in new[] { "", all[0].segments[0].sessionLabel })
            {
                var plan = ReplayStudio.Plan(new SideBySideConfig { sessionFilter = sitting, customLogsDir = dir });
                var kinds = new Dictionary<string, int>();
                foreach (var p in plan) { kinds.TryGetValue(p.botArchetype, out int n); kinds[p.botArchetype] = n + 1; }
                var text = new List<string>();
                foreach (var k in kinds) text.Add($"{k.Key} {k.Value}");
                Note($"a study of 18 from {(sitting.Length > 0 ? sitting : "all sittings")}: {plan.Count} showcases ({string.Join(", ", text)})");
            }
        }

        /// <summary>"1-4", "3" or "1,5,9"; nothing: the first round, every match once.</summary>
        private static List<SideBySidePair> Part(List<SideBySidePair> all, string part)
        {
            var some = new List<SideBySidePair>();
            if (part.Length == 0)
            {
                var seen = new HashSet<string>();
                foreach (var p in all) if (seen.Add(p.segments[0].matchDir)) some.Add(p);
                return some;
            }
            foreach (string piece in part.Split(','))
            {
                var ends = piece.Split('-');
                if (!int.TryParse(ends[0], out int from) || !int.TryParse(ends[ends.Length - 1], out int to)) continue;
                for (int i = Mathf.Max(1, from); i <= Mathf.Min(to, all.Count); i++) if (!some.Contains(all[i - 1])) some.Add(all[i - 1]);
            }
            return some;
        }

        /// <summary>What the piece shows: a gunfight as the study picks it, a death and the way back, the end of the match, or something
        /// that breaks. The choice goes by the kind of row only.</summary>
        private void ChooseWindow(Row r)
        {
            var g = r.pair.segments[0];
            float from = LR2RunFlags.Number("-lr2SbsStart", -1f);
            if (from >= 0f) { r.scene = "at"; g.startT = from; return; }
            int kind = (r.number - 1) % 4;
            if (kind == 0 || !File.Exists(g.eventsCsvPath)) return;
            float end = 0f, death = -1f, world = -1f;
            int rank = 0;
            using (var sr = new StreamReader(g.eventsCsvPath))
            {
                var h = (sr.ReadLine() ?? "").Split(',');
                int cT = Array.IndexOf(h, "match_time"), cType = Array.IndexOf(h, "event_type"), cTo = Array.IndexOf(h, "target_id");
                if (cT < 0 || cType < 0 || cTo < 0) return;
                for (string line; (line = sr.ReadLine()) != null;)
                {
                    var c = line.Split(',');
                    if (c.Length <= Mathf.Max(cTo, cType) || !float.TryParse(c[cT], NumberStyles.Float, CultureInfo.InvariantCulture, out float t)) continue;
                    end = Mathf.Max(end, t);
                    if (t < 45f) continue;
                    if (c[cType] == "KILL" && death < 0f && (c[cTo] == g.humanId.ToString() || c[cTo] == g.botId.ToString())) death = t;
                    int now = c[cType] == "WALL_COLLAPSE" ? 4 : c[cType] == "GRENADE_EXPLODE" ? 3 : c[cType] == "LIGHTNING" ? 2 : c[cType] == "PROP_BREAK" ? 1 : 0;
                    if (now > rank) { rank = now; world = t; }
                }
            }
            if (kind == 1 && death > 0f && death < end - ClipSeconds) { r.scene = "death"; r.at = death; g.startT = death - 3.5f; }
            else if (kind == 2 && end > 40f) { r.scene = "end"; r.at = end - 1.5f; g.startT = Mathf.Max(0f, end - 14f); }
            else if (kind == 3 && world > 0f && world < end - ClipSeconds)
            {
                r.scene = rank == 4 ? "wall" : rank == 3 ? "grenade" : rank == 2 ? "lightning" : "prop";
                r.at = world;
                g.startT = world - 3.5f;
            }
        }

        // ---------------------------------------------------------------------------------------------------------------- playing a pair

        private TelemetryMatchReplayer _rep;
        private SideBySideView _view;
        private Row _now;
        private readonly Half[] _half = new Half[2];
        private Task<Half[]> _reading;
        private bool _timing;
        private readonly FrameTiming[] _timing1 = new FrameTiming[1];
        private float _startsAt;                              // when the clip began to run
        private int _leaveOut;                                // frames up to this number say nothing about the speed (a picture, a jump)
        private float _askedAt;

        private IEnumerator One(Row r, float asked)
        {
            var before = _rep;
            _now = r;
            var rep = (TelemetryMatchReplayer)null;
            yield return Until(() => (rep = TelemetryMatchReplayer.Instance) != null && rep != before && SideBySideView.Instance != null, 90f, "it does not load");
            if (_stuck) yield break;
            _rep = rep;
            _view = SideBySideView.Instance;
            if (!rep.IsLoadedCleanly || rep.PairLeft == null || rep.PairRight == null) { r.faults.Add("the two soldiers are not there"); _stuck = true; yield break; }
            // the log once more, past the replay: behind the curtain, on another thread
            var spec = rep.Spec;
            var reader = PoseReplayDriver.Instance != null ? PoseReplayDriver.Instance.Reader : null;
            float from = rep.LogTimeAt(0f), to = rep.LogTimeAt(rep.ClipDuration);
            _reading = Task.Run(() => new[] { new Half(spec.ticksCsvPath, reader, spec.pairLeftActorId, from, to), new Half(spec.ticksCsvPath, reader, spec.pairRightActorId, from, to) });
            yield return Until(() => _reading.IsCompleted, 30f, "the log cannot be read");
            if (_stuck) yield break;
            var both = _reading.Result;
            both[0].Watch(rep.PairLeft, () => _view != null ? _view.LeftCamera : null);
            both[1].Watch(rep.PairRight, () => SideBySideView.RightCamera);
            (_half[0], _half[1]) = (both[0], both[1]);
            yield return Until(() => !rep.Holding && rep.ClipElapsed > 0f, 40f, "the clip does not begin");
            if (_stuck) yield break;
            _startsAt = Time.realtimeSinceStartup;
            r.load = _startsAt - asked;
            _leaveOut = Time.frameCount;                      // the frame before was behind the curtain
            _timing = true;

            foreach (string s in LR2RunFlags.Text("-lr2SbsShots", "").Split(','))
            {
                if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float when)) continue;
                yield return Until(() => rep.ClipElapsed >= when, 20f, "the clip stands still");
                yield return Picture(r, "t" + s);
            }
            // a plain piece, through the moment it was chosen for
            yield return Until(() => rep.ClipElapsed > 2.2f || ReplayStudio.LoopPass > 0, 20f, "the clip stands still");
            yield return Picture(r, "a");
            int pass = ReplayStudio.LoopPass;
            float until = r.scene == "death" ? 7f : r.scene == "end" ? 999f : 5f;      // the end of the match: until the clip begins again
            float at = r.at > 0f ? Mathf.Max(3f, r.at + 0.25f - from) : 4.5f;
            yield return Until(() => rep.ClipElapsed > at || ReplayStudio.LoopPass > pass, 20f, "the clip stands still");
            yield return Picture(r, "b");
            r.worldNote = rep.WorldNote;
            yield return Until(() => rep.ClipElapsed > until || ReplayStudio.LoopPass > pass, 20f, "the clip stands still");
            _timing = false;
            r.drawn = Drawn(r);
            r.gave = GivenAway(r);
            Times(r);
            if (_stuck) yield break;
            if (r.scene == "death" && rep.CutsPassed == 0) r.faults.Add("the wait after the death was not left out");
            if (r.scene == "end" && !_view.VerdictOpen) r.faults.Add("the question did not come up at the end of the match");
            yield return World(r, "");
            if (_stuck) yield break;

            // what a judge can do: every pair one of it, the next one another
            switch ((r.number + (r.number - 1) / 4) % 4)
            {
                case 0: r.action = "pause, speed, ears, chase"; yield return PauseAndSpeed(r); break;
                case 1: r.action = "jump, end, loop"; yield return Loop(r); break;
                case 2: r.action = "decide early, answer after each"; yield return Early(r); break;
                default: r.action = "restart, out of time"; yield return Restart(r); break;
            }
            if (_stuck) yield break;
            yield return World(r, "after \"" + r.action + "\": ");
            yield return Rate(r);
        }

        /// <summary>Walls, props, lamps and weather against the log. What has just begun to fall may take a second.</summary>
        private IEnumerator World(Row r, string when)
        {
            if (r.world.Length > 0 || _rep == null || _rep.WorldWrong().Length == 0) yield break;
            yield return new WaitForSecondsRealtime(1f);
            string wrong = _rep != null ? _rep.WorldWrong() : "";
            if (wrong.Length > 0) r.world = when + wrong;
        }

        private IEnumerator PauseAndSpeed(Row r)
        {
            var menu = FindAnyObjectByType<GameMenuController>();
            if (menu == null) { r.faults.Add("no pause menu"); yield break; }
            menu.Pause();
            yield return null;
            yield return null;
            float at = _rep.ClipElapsed;
            yield return new WaitForSecondsRealtime(0.5f);
            if (_rep.ClipElapsed != at) r.faults.Add("the clip runs in the pause menu");
            menu.resumeButton.onClick.Invoke();
            yield return null;
            yield return null;
            var cfg = ReplayStudio.Config;
            foreach (float speed in new[] { 2f, 0.5f })
            {
                cfg.playbackSpeed = speed;
                yield return null;
                yield return null;
                float e0 = _rep.ClipElapsed, t0 = Time.unscaledTime;
                yield return new WaitForSecondsRealtime(0.8f);
                float ran = (_rep.ClipElapsed - e0) / Mathf.Max(0.01f, Time.unscaledTime - t0);
                if (ran > 0f && Mathf.Abs(ran - speed) > 0.12f * speed) r.faults.Add(FormattableString.Invariant($"at {speed}x it runs {ran:0.00}x"));      // (below 0 the clip has begun again)
            }
            cfg.playbackSpeed = 1f;
            foreach (bool right in new[] { true, false })
            {
                _view.Hear(right);
                yield return null;
                yield return null;
                var ear = right ? SideBySideView.RightCamera : _view.LeftCamera;
                float off = ear != null ? Vector3.Distance(LR2Audio.ListenerPosition, ear.transform.position) : 99f;
                if (off > 0.6f) r.faults.Add(FormattableString.Invariant($"the {(right ? "right" : "left")} half is heard from {off:0.0} m away"));
            }
            cfg.view = SbsView.Chase;
            yield return new WaitForSecondsRealtime(0.5f);
            cfg.view = SbsView.Eye;
            yield return null;
        }

        private IEnumerator Loop(Row r)
        {
            int pass = ReplayStudio.LoopPass;
            yield return Jump(r, _rep.LogTimeAt(_rep.ClipDuration * 0.5f));
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Jump(r, _rep.LogTimeAt(_rep.ClipDuration - 0.8f));
            yield return Until(() => ReplayStudio.LoopPass > pass, 8f, "the clip does not begin again");
            if (_stuck) yield break;
            yield return new WaitForSecondsRealtime(1.2f);
            if (_rep.ClipElapsed > 3f) r.faults.Add(FormattableString.Invariant($"the loop began at {_rep.ClipElapsed:0.0} s"));
            if (!_view.VerdictOpen) r.faults.Add("the question did not come up at the end of the clip");
        }

        /// <summary>The clock is set, and the time of that frame: world, soldiers and poses of another moment.</summary>
        private IEnumerator Jump(Row r, float to)
        {
            _rep.SeekTo(to);
            yield return null;
            r.jumpMs = Mathf.Max(r.jumpMs, Time.unscaledDeltaTime * 1000f);
        }

        private IEnumerator Early(Row r)
        {
            ReplayStudio.Config.reveal = SbsReveal.AfterEach;
            if (_view.VerdictOpen) yield break;               // the end of the clip was before it
            _view.DecideNow();
            yield return null;
            yield return null;
            float at = _rep.ClipElapsed;
            yield return new WaitForSecondsRealtime(0.5f);
            if (_rep.ClipElapsed != at) r.faults.Add("the clip runs on behind the decision");
        }

        private IEnumerator Restart(Row r)
        {
            var menu = FindAnyObjectByType<GameMenuController>();
            if (menu == null) { r.faults.Add("no pause menu"); yield break; }
            menu.Pause();
            yield return new WaitForSecondsRealtime(0.3f);
            float start = _rep.ClipStartT;
            menu.restartButton.onClick.Invoke();
            yield return null;
            yield return null;
            if (_rep == null || TelemetryMatchReplayer.Instance != _rep) { r.faults.Add("RESTART loaded the map again"); _stuck = true; yield break; }
            if (_rep.ClipElapsed > 1f || _rep.ClipStartT != start) r.faults.Add("RESTART did not go back to the beginning");
            yield return new WaitForSecondsRealtime(0.8f);
            if (_rep.ClipElapsed < 0.3f) r.faults.Add("the clip stands still after RESTART");
        }

        /// <summary>The answer: right, wrong, or none in time, so that the results can be compared with what was given.</summary>
        private IEnumerator Rate(Row r)
        {
            _half[0] = _half[1] = null;                       // from here on the next map may be loading
            GC.Collect();
            r.managedMb = GC.GetTotalMemory(false) / 1048576f;
            r.processMb = ProcessMb();
            var cfg = ReplayStudio.Config;
            int done = ReplayStudio.Results.Count;
            _answers.Add((r.pair.humanOnLeft, Pick(r), 1 + r.number % 5));
            if (!_view.VerdictOpen) _view.DecideNow();
            yield return null;
            if (Pick(r) < 0) cfg.decisionSeconds = 0.6f;       // it is out of time soon, without a pick
            else
            {
                _view.Choose(Pick(r), 1 + r.number % 5);
                yield return null;
                _askedAt = Time.realtimeSinceStartup;
                _view.PressEnter();
                if (cfg.reveal == SbsReveal.AfterEach)
                {
                    if (!_view.AnswerShown) r.faults.Add("the answer is not shown");
                    yield return new WaitForSecondsRealtime(0.5f);
                    _askedAt = Time.realtimeSinceStartup;
                    _view.PressEnter();
                }
            }
            yield return Until(() => ReplayStudio.Results.Count > done, 5f, "the answer is not taken");
            if (Pick(r) < 0) _askedAt = Time.realtimeSinceStartup;
            cfg.decisionSeconds = 0f;
            cfg.reveal = SbsReveal.AtEnd;
        }

        private static string Drawn(Row r)
        {
            string s = "ray tracing " + (LR2RayTracingController.DxrActive ? "on" : "off") + $", window {Screen.width}x{Screen.height}";
            if (r.timed > 0) s += FormattableString.Invariant($", a frame: main thread {r.cpuMain / r.timed:0.0} ms, render thread {r.cpuRender / r.timed:0.0} ms, graphics card {r.gpu / r.timed:0.0} ms");
            if (LR2PresentNative.Ready && LR2PresentNative.LR2P_VideoMemory(out double budget, out double used, out double elsewhere) != 0)
                s += FormattableString.Invariant($", graphics memory {used:0} of {budget:0} MB granted, {elsewhere:0} MB of it in main memory");
            return s;
        }

        private static float ProcessMb()
        {
            try { using (var me = System.Diagnostics.Process.GetCurrentProcess()) return me.PrivateMemorySize64 / 1048576f; }
            catch (Exception) { return 0f; }
        }

        private readonly List<(bool humanLeft, int pick, int sure)> _answers = new List<(bool, int, int)>();
        private static int Pick(Row r) => r.action.StartsWith("restart", StringComparison.Ordinal) ? -1 : (r.number % 3 == 0) == r.pair.humanOnLeft ? 1 : 0;

        // ---------------------------------------------------------------------------------------------------------------- the end

        /// <summary>The page with the answers, and the file: every answer as it was given.</summary>
        private IEnumerator Results(int pairs)
        {
            yield return new WaitForSecondsRealtime(0.4f);
            if (!ReplayStudio.RevealReady) { Fault("the answers do not come after the last pair"); _stuck = true; yield break; }
            yield return Shot($"answers_{_tag}");
            var res = ReplayStudio.Results;
            if (res.Count != pairs) Fault($"{res.Count} results of {pairs} pairs");
            for (int i = 0; i < res.Count && i < _answers.Count; i++)
            {
                var (left, pick, sure) = _answers[i];
                var x = res[i];
                bool right = pick >= 0 && (pick == 0) == left;
                if (x.humanOnLeft != left || x.answered != pick >= 0 || pick >= 0 && (x.pickedLeft != (pick == 0) || x.confidence1to5 != sure) || x.correct != right)
                    Fault($"the result of pair {i + 1} is not the answer that was given");
                if (!x.fromPoseLog && HasPoses(_rows[i])) Fault($"pair {_rows[i].number} was not played from its pose log");
            }
            string path = ReplayStudio.ExportedCsvPath;
            int lines = File.Exists(path) ? File.ReadAllLines(path).Length : 0;
            if (lines != pairs + 1) Fault($"the file of the answers has {lines} lines: {path}");
        }

        /// <summary>Back to the main menu, from the page with the answers or by the pause menu, and nothing of the study is left.</summary>
        private IEnumerator Leave(GameMenuController menu)
        {
            int menus = _menus;
            if (menu != null)
            {
                menu.Pause();
                yield return new WaitForSecondsRealtime(0.3f);
                menu.menuButton.onClick.Invoke();
            }
            else ReplayStudio.ExitToMenu();                    // what BACK TO MENU does
            yield return Until(() => _menus > menus && !LR2LoadingIntro.IsCoveringScreen, 60f, "the main menu does not come back");
            if (_stuck) yield break;
            if (ReplayStudio.IsActive || ReplayStudio.Pairs.Count > 0) Fault("the study is still on in the main menu");
            if (SkirmishSetup.PlayerSpectates || SkirmishSetup.BlindMode) Fault("the main menu still has the players of the study");
            if (Time.timeScale < 0.05f || AudioListener.pause) Fault(FormattableString.Invariant($"the main menu stands still (time runs at {Time.timeScale:0.##}, sound {(AudioListener.pause ? "paused" : "on")}, {Time.timeSinceLevelLoad:0.0} s after the load)"));
            if (SoldierController.NetGrenadesFromServer || WeatherSystem.StrikesFromLog || WeatherSystem.s_darkAt >= 0f || WeatherSystem.s_rainAt.HasValue) Fault("the world of the replay is still set");
        }

        /// <summary>A second study in the same run: a showcase that goes on in another match (of another log version, when this part has one)
        /// with one answer, then the pause menu in the middle of the next pair. The one answer is kept.</summary>
        private IEnumerator LeaveInTheMiddle(List<SideBySidePair> pairs)
        {
            SideBySidePair a = pairs[0], b = pairs.Find(p => p.segments[0].schema != a.segments[0].schema) ?? pairs[pairs.Count - 1];
            SideBySidePair Showcase(int index, SideBySidePair like, params SideBySidePair[] of)
            {
                var p = new SideBySidePair { index = index, botArchetype = like.botArchetype, humanOnLeft = like.humanOnLeft, moment = like.moment, seconds = 5f * of.Length };
                foreach (var o in of) p.segments.Add(FiveSeconds(o.segments[0]));
                return p;
            }
            var two = new List<SideBySidePair> { Showcase(0, a, a, b), Showcase(1, b, b) };
            float asked = Time.realtimeSinceStartup;
            var r = new Row { number = _rows[0].number, pair = two[0], action = "leaving" };
            _now = r;
            _timing = false;
            string old = ReplayStudio.ExportedCsvPath;         // of the first study; every answer is written at once
            if (!_start(Config(), two)) { Fault("a second study does not start"); yield break; }
            for (int clip = 0; clip < 3; clip++)              // the two matches of the first showcase, then the next showcase
            {
                var before = _rep;
                yield return Until(() => Runs(before), 90f, clip == 1 ? "a showcase does not go on in its second match" : "the second study does not load");
                if (_stuck) yield break;
                _rep = TelemetryMatchReplayer.Instance;
                _view = SideBySideView.Instance;
                if (!_rep.IsLoadedCleanly || _rep.PairLeft == null || _rep.PairRight == null) Fault($"second study, clip {clip + 1}: the two soldiers are not there");
                if (ReplayStudio.PairIndex != clip / 2 || ReplayStudio.SegmentIndex != clip % 2) Fault($"second study, clip {clip + 1}: it is at pair {ReplayStudio.PairIndex + 1}, match {ReplayStudio.SegmentIndex + 1}");
                yield return new WaitForSecondsRealtime(1f);
                if (clip != 1) continue;                      // the first match is played to its end, the last clip is left
                _view.DecideNow();
                yield return null;
                _view.Choose(0, 5);
                _view.PressEnter();
            }
            Note($"second study: a showcase of two matches (log versions {a.segments[0].schema} and {b.segments[0].schema}) and the next one in {Time.realtimeSinceStartup - asked:0.0} s");
            _half[0] = _half[1] = null;
            yield return Leave(FindAnyObjectByType<GameMenuController>());
            string path = ReplayStudio.ExportedCsvPath;
            var lines = path != old && File.Exists(path) ? File.ReadAllLines(path) : new string[0];
            if (lines.Length != 2) Fault("the one answer before leaving was not kept");
            else if (!lines[1].Contains(TuringTestRunner.ShortMatchDir(b.segments[0].matchDir))) Fault("the answer does not name both matches of its showcase");
            if (r.errors > 0 || r.faults.Count > 0) Fault("leaving: " + string.Join("; ", r.faults));
        }

        /// <summary>Another clip than this one is there and runs.</summary>
        private static bool Runs(TelemetryMatchReplayer before)
        {
            var rep = TelemetryMatchReplayer.Instance;
            return rep != null && rep != before && !rep.Holding && rep.ClipElapsed > 0f;
        }

        private static SideBySideSegment FiveSeconds(SideBySideSegment g) => new SideBySideSegment
        {
            matchDir = g.matchDir, sessionLabel = g.sessionLabel, matchLabel = g.matchLabel, sceneName = g.sceneName, modeName = g.modeName,
            ticksCsvPath = g.ticksCsvPath, eventsCsvPath = g.eventsCsvPath, summaryCsvPath = g.summaryCsvPath, metaJsonPath = g.metaJsonPath,
            humanId = g.humanId, botId = g.botId, botName = g.botName, seconds = 5f, startT = g.startT, weaponIndex = g.weaponIndex, scopeIndex = g.scopeIndex,
            participantCount = g.participantCount, schema = g.schema, build = g.build
        };

        private void End(int code)
        {
            s_over = true;
            Note("exit " + code);
            Application.Quit(code);
        }

        // ---------------------------------------------------------------------------------------------------------------- measuring

        private void Update()
        {
            if (s_over || Time.realtimeSinceStartup < _deadline) return;
            Fault("out of time");
            Table();
            End(5);
        }

        /// <summary>After everything that moves the soldiers and the two cameras (SideBySideView is 10100).</summary>
        private void LateUpdate()
        {
            var r = _now;
            if (r == null || _rep == null || _rep.Holding || _half[0] == null || _half[1] == null) return;
            if (_timing && Time.frameCount > _leaveOut)
            {
                float ms = Time.unscaledDeltaTime * 1000f;
                r.ms.Add(ms);
                if (Time.realtimeSinceStartup - _startsAt < 2f) r.startLongest = Mathf.Max(r.startLongest, ms);
                r.longest = Mathf.Max(r.longest, ms);
                if (ms > 50f) r.over50++;
                // whether the processor or the graphics card holds the frame (0 where the build gives no timings); not in the first
                // two seconds, where the longest frame is judged
                bool settled = Time.realtimeSinceStartup - _startsAt >= 2f;
                if (settled) FrameTimingManager.CaptureFrameTimings();
                if (settled && FrameTimingManager.GetLatestTimings(1, _timing1) > 0 && _timing1[0].gpuFrameTime > 0.0)
                {
                    r.cpuMain += _timing1[0].cpuMainThreadFrameTime;
                    r.cpuRender += _timing1[0].cpuRenderThreadFrameTime;
                    r.gpu += _timing1[0].gpuFrameTime;
                    r.timed++;
                }
            }
            if (ReplayStudio.Config.view != SbsView.Eye) return;
            float t = _rep.MatchTime;
            bool a = _half[0].Compare(t, r.seen[0], out float lagA, out bool lostA), b = _half[1].Compare(t, r.seen[1], out float lagB, out bool lostB);
            if (lostA || lostB) r.lost++;
            if (!a || !b) return;
            float drift = Mathf.Abs(lagA - lagB) * 1000f;
            r.driftSum += drift;
            r.driftMax = Mathf.Max(r.driftMax, drift);
            r.driftFrames++;
        }

        private static void Times(Row r)
        {
            r.frames = r.ms.Count;
            if (r.frames == 0) return;
            float sum = 0f;
            foreach (float ms in r.ms) sum += ms;
            r.fps = 1000f * r.frames / sum;
            r.ms.Sort();
            r.low = 1000f / Mathf.Max(0.1f, r.ms[Mathf.Clamp(Mathf.CeilToInt(r.frames * 0.99f) - 1, 0, r.frames - 1)]);
        }

        /// <summary>One half: its soldier and camera, and the log of that soldier read a second time.</summary>
        private sealed class Half
        {
            private struct Tick { public float t; public Vector3 pos; public bool alive, muffled; public string gun, sight; }

            private readonly List<Tick> _ticks = new List<Tick>(2048);
            private readonly List<(PoseLogReader.Chunk c, uint[] d)> _poses = new List<(PoseLogReader.Chunk, uint[])>();
            private readonly List<(float t, int part, int row)> _samples = new List<(float, int, int)>(2048);
            private readonly PoseLogReader.ActorLog _log;
            private readonly bool _knowsMuzzle;
            private int _tick, _sample;
            private Combatant _soldier;
            private SoldierController _sc;
            private Func<Camera> _camera;
            // the way from the soldier to the muzzle of the gun in his hands, as numbers in the table of the log
            private Transform _muzzle;
            private int _muzzleSegment = -1;
            private int[] _way;
            private Transform[] _steps;

            /// <summary>Runs on another thread: files and numbers only.</summary>
            public Half(string ticksCsv, PoseLogReader reader, int actor, float from, float to)
            {
                using (var row = new TicksWindow(ticksCsv, from - 0.5f))
                {
                    int id = row.Column("participant_id"), alive = row.Column("alive"), x = row.Column("pos_x"), y = row.Column("pos_y"), z = row.Column("pos_z"),
                        gun = row.Column("weapon"), sight = row.Column("optic"), muffled = row.Column("is_suppressed");
                    _knowsMuzzle = muffled >= 0;
                    string lastGun = null, lastSight = null;
                    while (row.Next() && row.Time < to + 1f)
                    {
                        if (!row.TryWhole(id, out int who) || who != actor) continue;
                        lastGun = row.Text(gun, lastGun);
                        lastSight = row.Text(sight, lastSight);
                        _ticks.Add(new Tick { t = row.Time, alive = row.Yes(alive), pos = new Vector3(row.Number(x), row.Number(y), row.Number(z)), gun = lastGun ?? "", sight = lastSight ?? "", muffled = row.Yes(muffled) });
                    }
                }
                if (reader == null || !reader.Actors.TryGetValue(actor, out _log)) return;
                foreach (var c in _log.chunks)
                {
                    if (c.t1 < from - 0.5f || c.t0 > to + 1f || c.bad) continue;
                    var d = reader.Copy(c);
                    for (int f = 0; f < c.frames; f++) _samples.Add((LR2PoseFormat.U2F(d[f * c.words]), _poses.Count, f * c.words));
                    _poses.Add((c, d));
                }
            }

            public void Watch(Combatant soldier, Func<Camera> camera)
            {
                _soldier = soldier;
                _sc = soldier.GetComponent<SoldierController>();
                _camera = camera;
            }

            private static float F(uint[] d, int i) => LR2PoseFormat.U2F(d[i]);
            private static Vector3 V(uint[] d, int i) => new Vector3(F(d, i), F(d, i + 1), F(d, i + 2));
            private static Quaternion Q(uint[] d, int i) => new Quaternion(F(d, i), F(d, i + 1), F(d, i + 2), F(d, i + 3));

            /// <summary>This frame against the log. True when <paramref name="lag"/> could be measured: the time of the log at which the eye was
            /// exactly there, against the clock of the clip. <paramref name="lost"/>: the eye is nowhere the log has it.</summary>
            public bool Compare(float t, Seen e, out float lag, out bool lost)
            {
                lag = 0f;
                lost = false;
                if (_soldier == null || _sc == null || _ticks.Count < 2) return false;
                while (_tick + 1 < _ticks.Count && _ticks[_tick + 1].t <= t) _tick++;
                while (_tick > 0 && _ticks[_tick].t > t) _tick--;
                var a = _ticks[_tick];
                var b = _ticks[Mathf.Min(_tick + 1, _ticks.Count - 1)];
                Wrong(a.alive == _sc.IsDead, ref e.lifeSince, ref e.lifeWrong);
                if (!a.alive || !b.alive || _sc.IsDead) { e.waited++; e.gunSince = e.sightSince = e.muffleSince = -1f; return false; }

                var gun = _sc.ActiveItem;
                Wrong(a.gun.Length > 0 && (gun == null || gun.name != a.gun), ref e.gunSince, ref e.gunWrong);
                if (gun is LR2Firearm arm && gun.name == a.gun)
                {
                    string sight = arm.ActiveScope != null ? arm.ActiveScope.name : "Iron";
                    Wrong(a.sight.Length > 0 && sight != a.sight, ref e.sightSince, ref e.sightWrong);
                    Wrong(_knowsMuzzle && arm.IsSuppressed != a.muffled, ref e.muffleSince, ref e.muffleWrong);
                }
                // for a tick or two after a respawn the log still has the place where he waited for it
                bool justBack = false;
                for (int k = _tick; k > 0 && a.t - _ticks[k].t < 0.2f; k--) if (!_ticks[k].alive) { justBack = true; break; }
                if (!justBack && (b.pos - a.pos).sqrMagnitude < 1f)
                {
                    var want = Vector3.Lerp(a.pos, b.pos, Mathf.InverseLerp(a.t, b.t, t));
                    float off = Vector3.Distance(_sc.transform.position, want) * 100f;
                    e.placeSum += off;
                    e.places++;
                    if (off > MaxPlaceCm)
                    {
                        if (e.placeFar++ == 0)
                            e.placeNote = FormattableString.Invariant($" (first at {t:0.00} s, tick {a.t:0.00}, is at {_sc.transform.position:0.0}, should be at {want:0.0}, clip {TelemetryMatchReplayer.Instance.ClipElapsed:0.00} s, loop {ReplayStudio.LoopPass}, time runs at {Time.timeScale:0.##}, eye {_camera()?.transform.position:0.0})");
                    }
                    e.placeMax = Mathf.Max(e.placeMax, off);
                }

                var cam = _camera();
                if (cam == null || _samples.Count < 2) return false;
                while (_sample + 1 < _samples.Count && _samples[_sample + 1].t <= t) _sample++;
                while (_sample > 0 && _samples[_sample].t > t) _sample--;
                if (!Eye(_sample, out var p0, out var q0, out float f0) || _sample + 1 >= _samples.Count || !Eye(_sample + 1, out var p1, out var q1, out float f1)) return false;
                float ta = _samples[_sample].t, tb = _samples[_sample + 1].t;
                if (t < ta || tb - ta > 0.4f) return false;
                float u = Mathf.InverseLerp(ta, tb, t);
                var eye = cam.transform;
                e.views++;
                e.eyeMax = Mathf.Max(e.eyeMax, Vector3.Distance(eye.position, Vector3.Lerp(p0, p1, u)) * 100f);
                e.viewMax = Mathf.Max(e.viewMax, Apart(eye.rotation, Quaternion.Slerp(q0, q1, u)));
                if (f0 > 1f && f1 > 1f) e.fovMax = Mathf.Max(e.fovMax, Mathf.Abs(cam.fieldOfView - Mathf.Lerp(f0, f1, u)));
                if ((Time.frameCount & 7) == 0) Muzzle(gun as LR2Firearm, u, e);
                return WhenWasIt(eye.position, eye.rotation, t, out lag, out lost);
            }

            /// <summary>Quaternion.Angle says 0 below a twentieth of a degree.</summary>
            private static float Apart(Quaternion a, Quaternion b) =>
                Mathf.Max(Vector3.Distance(a * Vector3.forward, b * Vector3.forward), Vector3.Distance(a * Vector3.up, b * Vector3.up)) * Mathf.Rad2Deg;

            private static void Wrong(bool now, ref float since, ref float longest)
            {
                if (!now) { since = -1f; return; }
                if (since < 0f) since = Time.time;
                longest = Mathf.Max(longest, Time.time - since);
            }

            private bool Eye(int sample, out Vector3 p, out Quaternion q, out float fov)
            {
                var (_, part, row) = _samples[sample];
                var d = _poses[part].d;
                uint flags = d[row + 16];
                p = V(d, row + 8);
                q = Q(d, row + 11);
                fov = F(d, row + 15);
                return (flags & LR2PoseFormat.FlagCamera) != 0 && (flags & LR2PoseFormat.FlagAlive) != 0;
            }

            /// <summary>The nearest point of the recorded way of the eye, a fifth of a second to both sides. Place and direction count, so a
            /// soldier who stands and turns has a time as well; one who does not move has none.</summary>
            private bool WhenWasIt(Vector3 p, Quaternion q, float t, out float lag, out bool lost)
            {
                lag = 0f;
                lost = false;
                const float Turn = 0.5f;       // m: a half metre in front of the eye
                Vector3 fwd = q * Vector3.forward * Turn, up = q * Vector3.up * Turn;
                float best = float.MaxValue, least = float.MaxValue, way = 0f;
                int i = _sample;
                while (i > 0 && _samples[i].t > t - 0.2f) i--;
                for (; i + 1 < _samples.Count && _samples[i].t < t + 0.2f; i++)
                {
                    if (_samples[i + 1].t - _samples[i].t > 0.1f || !Eye(i, out var pa, out var qa, out _) || !Eye(i + 1, out var pb, out var qb, out _)) continue;
                    Vector3 v0 = pb - pa, fa = qa * Vector3.forward * Turn, ua = qa * Vector3.up * Turn, v1 = qb * Vector3.forward * Turn - fa, v2 = qb * Vector3.up * Turn - ua;
                    Vector3 w0 = p - pa, w1 = fwd - fa, w2 = up - ua;
                    float vv = v0.sqrMagnitude + v1.sqrMagnitude + v2.sqrMagnitude;
                    way += Mathf.Sqrt(vv);
                    float u = vv > 1e-12f ? Mathf.Clamp01((Vector3.Dot(w0, v0) + Vector3.Dot(w1, v1) + Vector3.Dot(w2, v2)) / vv) : Mathf.InverseLerp(_samples[i].t, _samples[i + 1].t, t);
                    float off = (w0 - v0 * u).sqrMagnitude + (w1 - v1 * u).sqrMagnitude + (w2 - v2 * u).sqrMagnitude, late = Mathf.Lerp(_samples[i].t, _samples[i + 1].t, u) - t;
                    best = Mathf.Min(best, off);
                    float cost = off + 0.0004f * late * late;      // a view that stood still, or came back to the same place, was there more than once: the nearest time counts
                    if (cost >= least) continue;
                    least = cost;
                    lag = late;
                }
                lost = best > 0.05f * 0.05f && best < float.MaxValue;      // (between two samples of a fast turn the straight way is up to 2 cm off)
                return !lost && way > 0.04f && best < float.MaxValue;
            }

            /// <summary>The muzzle of the gun in his hands: the recorded places and turns of every part from the soldier to it, one on the other.</summary>
            private void Muzzle(LR2Firearm gun, float u, Seen e)
            {
                if (gun == null) return;
                e.arms++;
                var (_, partA, rowA) = _samples[_sample];
                var (_, partB, rowB) = _samples[_sample + 1];
                var ca = _poses[partA].c;
                if (_poses[partB].c.segment != ca.segment || !_log.tables.TryGetValue(ca.segment, out var table)) return;
                if (_muzzle != gun.Muzzle || _muzzleSegment != ca.segment)
                {
                    _muzzle = gun.Muzzle;
                    _muzzleSegment = ca.segment;
                    _way = null;
                    int at = Array.IndexOf(table.paths, LR2PoseFormat.PathOf(_sc.transform, _muzzle));
                    var way = new List<int>();
                    var steps = new List<Transform>();
                    for (var tf = _muzzle; at > 0 && tf != null && tf != _sc.transform; tf = tf.parent) { way.Add(at); steps.Add(tf); at = table.parentIdx[at]; }
                    if (at == 0 && way.Count > 0) { way.Reverse(); steps.Reverse(); _way = way.ToArray(); _steps = steps.ToArray(); }
                }
                if (_way == null) return;
                uint[] a = _poses[partA].d, b = _poses[partB].d;
                Vector3 p = Vector3.Lerp(V(a, rowA + 1), V(b, rowB + 1), u), scale = _sc.transform.lossyScale;
                Quaternion q = Quaternion.Slerp(Q(a, rowA + 4), Q(b, rowB + 4), u);
                for (int i = 0; i < _way.Length; i++)
                {
                    int off = LR2PoseFormat.HeadWords + (_way[i] - 1) * 7;
                    p += q * Vector3.Scale(scale, Vector3.LerpUnclamped(V(a, rowA + off), V(b, rowB + off), u));
                    q *= Quaternion.Slerp(Q(a, rowA + off + 3), Q(b, rowB + off + 3), u);
                    scale = Vector3.Scale(scale, _steps[i].localScale);
                }
                e.muzzles++;
                e.muzzleMax = Mathf.Max(e.muzzleMax, Vector3.Distance(p, _muzzle.position) * 1000f);
            }
        }

        // ---------------------------------------------------------------------------------------------------------------- what gives the person away

        /// <summary>The names (A is 1 and B is 2, whoever it is), and every text and picture of the game's own screens that can be seen now:
        /// side by side there is no text but that of the view itself.</summary>
        private static string GivenAway(Row r)
        {
            var found = new List<string>();
            Combatant left = TelemetryMatchReplayer.Instance.PairLeft, right = TelemetryMatchReplayer.Instance.PairRight;
            if (left != null && left.DisplayName != "Subject_1") found.Add("the left one is called " + left.DisplayName);
            if (right != null && right.DisplayName != "Subject_2") found.Add("the right one is called " + right.DisplayName);
            var seen = new List<string>();
            foreach (var g in FindObjectsByType<UnityEngine.UI.Graphic>())
            {
                if (!g.isActiveAndEnabled || g.canvas == null || g.canvas.rootCanvas.name == SideBySideView.CanvasName || g.canvas.renderMode == RenderMode.WorldSpace || g.color.a < 0.02f || g.canvasRenderer.GetInheritedAlpha() < 0.02f || g.canvasRenderer.cull) continue;
                string text = g is TMPro.TMP_Text t ? t.text : "";
                if (g is TMPro.TMP_Text && string.IsNullOrWhiteSpace(text)) continue;
                string what = g.canvas.rootCanvas.name + "/" + g.name + (text.Length > 0 ? "=" + text : "");
                if (text.Length > 0 && found.Count < 6) found.Add("text " + what);
                if (seen.Count < 12 && !seen.Contains(what)) seen.Add(what);
            }
            r.shown = string.Join(", ", seen);
            return string.Join(", ", found);
        }

        // ---------------------------------------------------------------------------------------------------------------- the verdict on a pair

        private void Judge(Row r)
        {
            void Not(bool bad, string what) { if (bad) r.faults.Add(what); }
            string N(float v, string f = "0.0") => v.ToString(f, CultureInfo.InvariantCulture);
            Not(r.load > MaxLoad, $"load {N(r.load)} s");
            Not(r.startLongest > MaxStartFrame, $"a frame of {N(r.startLongest)} ms at the start");
            Not(r.longest > MaxFrame, $"a frame of {N(r.longest)} ms");
            Not(r.over50 > MaxLongFrames, $"{r.over50} frames over 50 ms");
            Not(r.jumpMs > MaxFrame, $"a jump takes {N(r.jumpMs)} ms");
            Not(r.frames == 0 || r.fps < MinFps, $"{N(r.fps)} frames a second");
            Not(r.driftMax > MaxDrift, $"the halves are {N(r.driftMax)} ms apart");
            Not(r.lost > 0, $"an eye is where the log does not have it, {r.lost} frames");
            Not(r.errors > 0, $"{r.errors} errors");
            Not(r.world.Length > 0, "world: " + r.world);
            Not(r.gave.Length > 0, "gives him away: " + r.gave);
            bool poses = HasPoses(r);
            for (int i = 0; i < 2; i++)
            {
                var s = r.seen[i];
                string side = i == 0 ? "left " : "right ";
                Not(s.places == 0 && s.waited < 20 || s.places > 0 && poses && (s.views == 0 || s.arms > 4 && s.muzzles == 0), $"{side}was not compared: {s.places} places, {s.views} views, {s.muzzles} muzzles");
                Not(s.placeMax > MaxPlaceCm || s.places > 0 && s.placeSum / s.places > MeanPlaceCm, $"{side}place {N(s.placeSum / Mathf.Max(1, s.places))} cm, up to {N(s.placeMax)}{(s.placeFar > 0 ? $", {s.placeFar} frames of {s.places} over the limit" : "")}{s.placeNote}");
                Not(s.viewMax > MaxViewDegrees, $"{side}view {N(s.viewMax, "0.00")} degrees off");
                Not(s.eyeMax > MaxEyeCm, $"{side}eye {N(s.eyeMax)} cm off");
                Not(s.fovMax > MaxFov, $"{side}zoom {N(s.fovMax)} degrees off");
                Not(s.muzzleMax > MaxMuzzleMm, $"{side}muzzle {N(s.muzzleMax)} mm off");
                Not(s.gunWrong > MaxWrongSeconds, $"{side}wrong gun for {N(s.gunWrong)} s");
                Not(s.sightWrong > MaxWrongSeconds, $"{side}wrong sight for {N(s.sightWrong)} s");
                Not(s.muffleWrong > MaxWrongSeconds, $"{side}wrong muzzle for {N(s.muffleWrong)} s");
                Not(s.lifeWrong > 0.25f, $"{side}dead or alive wrong for {N(s.lifeWrong)} s");
            }
            var g = r.pair.segments[0];
            Note($"pair {r.number} {g.matchLabel} {g.sceneName.Replace("LR2_", "")} bot {g.botId} {r.pair.botArchetype}, person {(r.pair.humanOnLeft ? "left" : "right")}, {r.scene} from {N(g.startT)} s: load {N(r.load)} s, " +
                 $"{N(r.fps, "0")} fps (1 % low {N(r.low, "0")}), longest {N(r.longest)} ms (start {N(r.startLongest)}), over 50 ms {r.over50}, drift {N(r.driftFrames > 0 ? r.driftSum / r.driftFrames : 0f, "0.00")} ms up to {N(r.driftMax, "0.00")} in {r.driftFrames} frames, " +
                 $"place {N(Mathf.Max(r.seen[0].placeMax, r.seen[1].placeMax))} cm, view {N(Mathf.Max(r.seen[0].viewMax, r.seen[1].viewMax), "0.000")} deg, muzzle {N(Mathf.Max(r.seen[0].muzzleMax, r.seen[1].muzzleMax))} mm, \"{r.action}\"{(r.jumpMs > 0f ? $" (jump {N(r.jumpMs)} ms)" : "")}, " +
                 $"managed {N(r.managedMb, "0")} MB, process {N(r.processMb, "0")} MB | {(r.faults.Count == 0 ? "WELL" : "FAULT: " + string.Join("; ", r.faults))}");
            Note($"   drawn: {r.drawn}");
            Note($"   world: {r.worldNote}; on the screen: {(r.shown.Length > 0 ? r.shown : "nothing but the view's own lines")}");
        }

        private static bool HasPoses(Row r) => PoseReplayDriver.PosePathFor(r.pair.segments[0].ticksCsvPath) != null;

        /// <summary>The same map twice must not need more and more: what the program itself holds after a clean-up, first and last time.</summary>
        private void Memory()
        {
            foreach (var last in _rows)
            {
                var first = _rows.Find(r => r.pair.segments[0].sceneName == last.pair.segments[0].sceneName);
                if (first == last || first.managedMb <= 0f || last.managedMb <= 0f || _rows.Exists(r => r.number > last.number && r.pair.segments[0].sceneName == last.pair.segments[0].sceneName)) continue;
                float more = last.managedMb - first.managedMb;
                Note(FormattableString.Invariant($"{last.pair.segments[0].sceneName}: pair {first.number} -> {last.number}: managed {more:+0;-0} MB, process {last.processMb - first.processMb:+0;-0} MB"));
                if (more > 250f) Fault(FormattableString.Invariant($"memory grows: {more:0} MB more in pair {last.number} than in pair {first.number} on the same map"));
            }
        }

        private void Table()
        {
            var sb = new StringBuilder("pair,match,map,schema,bot,bot_id,person_left,window,clip_start_s,load_s,fps,fps_low1,longest_ms,start_longest_ms,over_50ms,frames,jump_ms,drift_mean_ms,drift_max_ms,drift_frames,lost_frames," +
                                       "place_mean_cm_L,place_mean_cm_R,place_max_cm_L,place_max_cm_R,view_deg_L,view_deg_R,eye_cm_L,eye_cm_R,zoom_deg_L,zoom_deg_R,muzzle_mm_L,muzzle_mm_R,gun_wrong_s,sight_wrong_s,muffler_wrong_s,life_wrong_s," +
                                       "errors,warnings,managed_mb,process_mb,action,world,result\n");
            string N(float v, string f = "0.00") => v.ToString(f, CultureInfo.InvariantCulture);
            string Text(string s) => "\"" + s.Replace('"', '\'') + "\"";
            foreach (var r in _rows)
            {
                var g = r.pair.segments[0];
                Seen a = r.seen[0], b = r.seen[1];
                sb.AppendLine(string.Join(",", r.number.ToString(), g.sessionLabel + "/" + g.matchLabel, g.sceneName, g.schema.ToString(), r.pair.botArchetype, g.botId.ToString(), r.pair.humanOnLeft ? "1" : "0", r.scene, N(g.startT),
                    N(r.load), N(r.fps), N(r.low), N(r.longest), N(r.startLongest), r.over50.ToString(), r.frames.ToString(), N(r.jumpMs), N(r.driftFrames > 0 ? r.driftSum / r.driftFrames : 0f, "0.000"), N(r.driftMax, "0.000"), r.driftFrames.ToString(), r.lost.ToString(),
                    N(a.placeSum / Mathf.Max(1, a.places)), N(b.placeSum / Mathf.Max(1, b.places)), N(a.placeMax), N(b.placeMax), N(a.viewMax, "0.0000"), N(b.viewMax, "0.0000"), N(a.eyeMax, "0.0000"), N(b.eyeMax, "0.0000"),
                    N(a.fovMax), N(b.fovMax), N(a.muzzleMax), N(b.muzzleMax), N(Mathf.Max(a.gunWrong, b.gunWrong)), N(Mathf.Max(a.sightWrong, b.sightWrong)), N(Mathf.Max(a.muffleWrong, b.muffleWrong)), N(Mathf.Max(a.lifeWrong, b.lifeWrong)),
                    r.errors.ToString(), r.warnings.ToString(), N(r.managedMb, "0"), N(r.processMb, "0"), Text(r.action), Text(r.world.Length > 0 ? r.world : "as logged"),
                    Text(r.load <= 0f ? "NOT PLAYED" : r.faults.Count == 0 ? "WELL" : string.Join("; ", r.faults))));
            }
            try { File.WriteAllText(Path.Combine(_out, $"sbscheck_{_tag}.csv"), sb.ToString()); } catch (Exception e) { Debug.LogWarning("[LR2] SBSCHECK " + e.Message); }
        }

        // ---------------------------------------------------------------------------------------------------------------- helpers

        private void OnLog(string text, string stack, LogType type)
        {
            var r = _now;
            if (type == LogType.Log || text.StartsWith("[LR2] SBSCHECK", StringComparison.Ordinal)) return;
            if (type == LogType.Warning) { if (r != null) r.warnings++; if (text.StartsWith("[LR2 Replay]", StringComparison.Ordinal)) Note("   warning: " + text); return; }
            string line = text.Replace('\n', ' ');
            if (r == null) _faults.Add(line);
            else if (++r.errors <= 3) r.faults.Add(line.Length > 240 ? line.Substring(0, 240) : line);
            if (r == null || r.errors <= 3) Note($"   {type}: {line} {(stack ?? "").Replace('\n', ' ')}");
        }

        private IEnumerator Until(Func<bool> done, float seconds, string what)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!done())
            {
                if (Time.realtimeSinceStartup > end)
                {
                    _stuck = true;
                    if (_now != null) _now.faults.Add(what);
                    Fault(what);
                    yield break;
                }
                yield return null;
            }
        }

        private IEnumerator Picture(Row r, string which)
        {
            yield return Shot($"pair_{r.number:00}_{r.pair.segments[0].sceneName.Replace("LR2_", "")}_{r.pair.botArchetype}_{r.scene}_{which}");
        }

        /// <summary>The whole window as it is. It is packed and written on another thread; the frame after it does not count.</summary>
        private IEnumerator Shot(string file)
        {
            yield return new WaitForEndOfFrame();
            _leaveOut = Time.frameCount + 2;
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex == null)
            {
                if (!_noPicture) Note("no pictures: the display gets HDR (add -lr2Hdr 0), or there is no window");
                _noPicture = true;
                yield break;
            }
            var pixels = tex.GetRawTextureData<byte>();
            int no = _pictures++ & 1;
            if (_picture[no] == null || _picture[no].Length != pixels.Length) _picture[no] = new byte[pixels.Length];
            var raw = _picture[no];
            pixels.CopyTo(raw);
            var format = tex.graphicsFormat;
            uint w = (uint)tex.width, h = (uint)tex.height;
            Destroy(tex);
            string path = Path.Combine(_out, file + ".png");
            _ = Task.Run(() => { try { File.WriteAllBytes(path, ImageConversion.EncodeArrayToPNG(raw, format, w, h)); } catch (Exception e) { Debug.LogWarning("[LR2] SBSCHECK picture " + e.Message); } });
        }

        private static int Files(string dir) => Directory.Exists(dir) ? Directory.GetFiles(dir).Length : 0;
        private static string Picks() => $"map {LR2Session.SelectedMapIndex}, gun {LR2Session.SelectedPrimaryWeapon}, sight {LR2Session.SelectedPrimaryScope}, muzzle {LR2Session.SelectedMuzzle}";

        private void Fault(string what)
        {
            _faults.Add(what);
            Note("FAULT: " + what);
        }

        private void Note(string s)
        {
            Debug.Log("[LR2] SBSCHECK " + s);
            try { File.AppendAllText(Path.Combine(_out, $"sbscheck_{_tag}.txt"), $"{DateTime.Now:HH:mm:ss} {s}\n"); } catch (Exception) { }
        }
    }
}
