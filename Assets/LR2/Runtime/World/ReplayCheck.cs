using System;
using System.Collections;
using System.IO;
using LR2.Characters;
using LR2.Game;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// B212 check: <c>-lr2ReplayCheck &lt;logs folder&gt;</c> opens WATCH MATCH on a logged match straight from the main menu (the
    /// first match there that has a pose log), then alternates eye and chase view, captures a screenshot and logs which replay
    /// path drew the bodies every 3 s, and quits. <c>-lr2ReplayNoPoses</c> replays the same match the old way (re-simulated)
    /// for a side-by-side comparison. Output: &lt;-lr2OutDir&gt;/replaycheck.
    /// <c>-lr2ReplayWorld</c> looks at what broke in that match instead (<see cref="WorldShots"/>); with it <c>-lr2Breach -lr2Look
    /// -lr2WeaponFxV2</c>, so that the map has the old damage, the lamps and the dust of live play. A scripted run was played without the
    /// old damage: its log also needs <c>-lr2NoCoverWear</c>.
    /// </summary>
    public class ReplayCheck : MonoBehaviour
    {
        private static bool _started;
        private TuringLogMatchInfo _info;
        private string _out;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _started = false;

        private static string Arg(string flag)
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++)
                if (string.Equals(a[i], flag, StringComparison.OrdinalIgnoreCase)) return a[i + 1];
            return null;
        }

        public static bool NoPoseReplay => Array.IndexOf(Environment.GetCommandLineArgs(), "-lr2ReplayNoPoses") >= 0;

        /// <summary>Called by the main menu once it can launch matches. True when a check run was started.</summary>
        public static bool TryStartFromMenu(Func<TuringLogMatchInfo, bool> startViewer)
        {
            string dir = Arg("-lr2ReplayCheck");
            if (!LR2.Core.LR2Edition.Research || string.IsNullOrEmpty(dir) || _started || startViewer == null) return false;
            _started = true;
            var logs = TuringTestRunner.ScanAvailableLogs(dir, true);
            // the scan looks into the game's own folders as well; the check is about the one it was given
            string under = Path.GetFullPath(dir).TrimEnd('\\', '/');
            logs.RemoveAll(l => !Path.GetFullPath(l.matchDir).StartsWith(under, StringComparison.OrdinalIgnoreCase));
            TuringLogMatchInfo pick = null;
            foreach (var l in logs)
                if (PoseReplayDriver.PosePathFor(l.ticksCsvPath) != null) { pick = l; break; }
            if (pick == null && logs.Count > 0) pick = logs[0];
            if (pick == null) pick = BotOnlyMatch(dir);   // AI vs AI benches have no human, so WATCH MATCH does not list them
            var go = new GameObject("[LR2 ReplayCheck]");
            DontDestroyOnLoad(go);
            var rc = go.AddComponent<ReplayCheck>();
            rc._info = pick;
            string outDir = Arg("-lr2OutDir") ?? "Logs/LR2_Media";
            rc._out = Path.Combine(outDir, "replaycheck");
            Directory.CreateDirectory(rc._out);
            if (pick == null) { rc.Note($"no logged match under {dir}"); Application.Quit(2); return true; }
            rc.Note($"replaying {pick.ticksCsvPath} (pose log: {PoseReplayDriver.PosePathFor(pick.ticksCsvPath) ?? "none"}, " +
                    $"{(NoPoseReplay ? "pose replay OFF" : "pose replay on")})");
            if (!startViewer(pick)) { rc.Note("viewer did not start: " + ReplayStudio.LastError); Application.Quit(3); }
            return true;
        }

        /// <summary>A bots-only match folder (no human row in Summary) as a viewer entry that follows the first soldier.</summary>
        internal static TuringLogMatchInfo MatchOf(string dir) => BotOnlyMatch(dir);

        private static TuringLogMatchInfo BotOnlyMatch(string dir)
        {
            try
            {
                foreach (var meta in Directory.GetFiles(dir, "Meta_*.json", SearchOption.AllDirectories))
                {
                    string d = Path.GetDirectoryName(meta);
                    var ticks = Directory.GetFiles(d, "Ticks_*.csv");
                    var sums = Directory.GetFiles(d, "Summary_*.csv");
                    if (ticks.Length == 0 || sums.Length == 0) continue;
                    var ev = Directory.GetFiles(d, "Events_*.csv");
                    string json = File.ReadAllText(meta);
                    string scene = JsonField(json, "scene") ?? "LR2_Saltworks", mode = JsonField(json, "mode") ?? "FreeForAll";
                    float dur = 60f;
                    float.TryParse(JsonField(json, "durationSeconds"), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out dur);
                    int rows = 0;
                    foreach (var line in File.ReadAllLines(sums[0])) if (!string.IsNullOrWhiteSpace(line)) rows++;
                    return new TuringLogMatchInfo
                    {
                        matchDir = d, sessionLabel = "replaycheck", matchLabel = Path.GetFileName(d), sceneName = scene, modeName = mode,
                        durationSeconds = dur > 1f ? dur : 60f, humanActorId = 1, humanDisplayName = "bot 1", participantCount = Mathf.Max(1, rows - 1),
                        ticksCsvPath = ticks[0], summaryCsvPath = sums[0], eventsCsvPath = ev.Length > 0 ? ev[0] : "", metaJsonPath = meta
                    };
                }
            }
            catch (Exception ex) { Debug.LogWarning("[LR2] REPLAYCHECK bots-only scan: " + ex.Message); }
            return null;
        }

        private static string JsonField(string json, string key)
        {
            var m = System.Text.RegularExpressions.Regex.Match(json, "\"" + key + "\"\\s*:\\s*(\"([^\"]*)\"|([-0-9.eE+]+))");
            return !m.Success ? null : m.Groups[2].Success && m.Groups[2].Length > 0 ? m.Groups[2].Value : m.Groups[3].Value;
        }

        private IEnumerator Start()
        {
            float give = Time.realtimeSinceStartup + 90f;
            while (Time.realtimeSinceStartup < give && (TelemetryMatchReplayer.Instance == null || TelemetryMatchReplayer.Instance.MatchTime < 2f
                                                        || !TelemetryMatchReplayer.Instance.WorldSet))
                yield return null;
            var rep = TelemetryMatchReplayer.Instance;
            if (rep == null) { Note("replay never started"); Application.Quit(4); yield break; }
            Note("world: " + rep.WorldNote);
            LR2RtTest.Begin();
            StartCoroutine(Tally());
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-lr2ReplayWorld") >= 0)
            {
                yield return WorldShots(rep);
                Note("replaycheck done");
                Application.Quit(0);
                yield break;
            }
            if (Arg("-lr2ReplayAt") != null)
            {
                yield return MomentShots(rep, Arg("-lr2ReplayAt"));
                Note("replaycheck done");
                Application.Quit(0);
                yield break;
            }
            for (int i = 0; i < 8; i++)
            {
                var spec = SpectatorCamera.Instance;
                int view = i % 2 == 0 ? (int)SpectatorCamera.ViewMode.Eye : (int)SpectatorCamera.ViewMode.Chase;
                if (spec != null) spec.SetViewTransient(view);
                yield return new WaitForSecondsRealtime(0.6f);
                var drv = PoseReplayDriver.Instance;
                string tag = rep.UsingPoseLog ? "pose" : "resim";
                Note($"t={rep.MatchTime:F2} view={(view == 1 ? "eye" : "chase")} path={(rep.UsingPoseLog ? "POSE LOG" : "RE-SIM")} " +
                     $"bound={(drv != null ? drv.BoundActors : 0)} posed={(drv != null ? drv.ActorsPosedThisFrame : 0)} recoil looping={Looping()} fps={1f / Mathf.Max(1e-4f, Time.smoothDeltaTime):F0}");
                yield return new WaitForEndOfFrame();
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                if (tex != null)   // null in -batchmode: no window, no picture, the notes still count
                {
                    File.WriteAllBytes(Path.Combine(_out, $"{tag}_{i:00}_{(view == 1 ? "eye" : "chase")}.png"), tex.EncodeToPNG());
                    Destroy(tex);
                }
                yield return new WaitForSecondsRealtime(2.4f);
            }
            Note("world: " + rep.WorldNote);
            TallyNote();
            Note("replaycheck done");
            Application.Quit(0);
        }

        private int _frames, _loopFrames, _loopMost, _rounds, _quietRows, _quietLooping;
        private float _quietTurn, _quietLoopTurn, _quietKick, _quietKickMost;
        private int _quietAll;
        private readonly System.Collections.Generic.Dictionary<SoldierController, (float shot, Vector3 aim, bool quiet, LR2.Weapons.LR2Firearm gun)> _seen = new();

        /// <summary>
        /// Every frame: how many recoils go round, and for soldiers whose last round is over 1.5 s old how far the muzzle turns from
        /// one frame to the next, seen from their own line of aim.
        /// </summary>
        private IEnumerator Tally()
        {
            var end = new WaitForEndOfFrame();
            while (true)
            {
                yield return end;
                int looping = Looping();
                _frames++;
                if (looping > 0) _loopFrames++;
                _loopMost = Mathf.Max(_loopMost, looping);
                foreach (var sc in FindObjectsByType<SoldierController>())
                {
                    var gun = sc.ActiveFirearm;
                    if (gun == null || gun.Muzzle == null || sc.IsDead || sc.AimDirection.sqrMagnitude < 0.5f) { _seen.Remove(sc); continue; }
                    Vector3 aim = Quaternion.Inverse(Quaternion.LookRotation(sc.AimDirection)) * gun.Muzzle.forward;
                    bool had = _seen.TryGetValue(sc, out var was) && was.gun == gun;
                    if (had && gun.TriggerShotAt > was.shot) _rounds++;
                    bool quiet = gun.TriggerShotAt > 0f && Time.time - gun.TriggerShotAt > 1.5f && !gun.IsReloading;
                    if (quiet && had && was.quiet)
                    {
                        float turn = Vector3.Angle(was.aim, aim);
                        if (RecoilGoesRound(sc.RecoilAnimation)) { _quietLooping++; _quietLoopTurn += turn; }
                        else { _quietRows++; _quietTurn += turn; }
                    }
                    if (quiet && sc.RecoilAnimation != null)
                    {
                        float kick = Quaternion.Angle(Quaternion.identity, sc.RecoilAnimation.OutRot);
                        _quietAll++; _quietKick += kick; _quietKickMost = Mathf.Max(_quietKickMost, kick);
                    }
                    _seen[sc] = (gun.TriggerShotAt, aim, quiet, gun);
                }
            }
        }

        private void TallyNote() =>
            Note($"tally: frames {_frames}, with a recoil going round {_loopFrames}, most at once {_loopMost}, rounds shown {_rounds}; " +
                 $"1.5 s after the last round: {_quietLooping} soldier-frames still going round (muzzle {_quietLoopTurn / Mathf.Max(1, _quietLooping):F3} deg a frame), " +
                 $"{_quietRows} not ({_quietTurn / Mathf.Max(1, _quietRows):F3} deg a frame); their recoil turns the gun {_quietKick / Mathf.Max(1, _quietAll):F2} deg " +
                 $"on average, {_quietKickMost:F1} at most");

        /// <summary>
        /// <c>-lr2ReplayAt time,x,y,z[;time,x,y,z...]</c>: a camera of its own beside each place, one picture every 1/20 s of match
        /// time from 0.15 s before to 0.6 s after (the game's clock is held to the pictures).
        /// </summary>
        private IEnumerator MomentShots(TelemetryMatchReplayer rep, string moments)
        {
            var cam = new GameObject("[LR2 ReplayCheck Camera]").AddComponent<Camera>();
            cam.depth = 100f;
            cam.fieldOfView = 40f;
            int n = 0;
            foreach (var moment in moments.Split(';'))
            {
                var p = Array.ConvertAll(moment.Split(','), v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture));
                n++;
                Vector3 chest = new Vector3(p[1], p[2] + 1.2f, p[3]), from = chest + new Vector3(3f, 0.2f, 0f);
                float free = 0f;
                for (int k = 0; k < 12; k++)
                {
                    Vector3 way = Quaternion.Euler(0f, k * 30f, 0f) * Vector3.forward;
                    float far = Physics.Raycast(chest + way * 0.6f, way, out var wall, 3f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? wall.distance + 0.3f : 3.3f;
                    if (far > free) { free = far; from = chest + way * far + Vector3.up * 0.2f; }
                }
                cam.transform.position = from;
                cam.transform.LookAt(chest);
                rep.SeekTo(Mathf.Max(0f, p[0] - 1.5f));
                while (rep != null && rep.MatchTime < p[0] - 0.15f && !rep.Finished) yield return null;
                Time.captureDeltaTime = 0.05f;
                for (int i = 0; i < 16; i++)
                {
                    yield return Picture($"moment_{n}_{i:00}");
                    Note($"moment {n} picture {i:00} t={rep.MatchTime:F2} path={(rep.UsingPoseLog ? "POSE LOG" : "RE-SIM")}");
                    yield return null;
                }
                Time.captureDeltaTime = 0f;
            }
            Destroy(cam.gameObject);
        }

        /// <summary>
        /// The biggest wall falls of the match, a drum, a lamp and a dumpster, each seen by a camera of its own: before it, as it breaks,
        /// 1.2 s later, the same place after a jump to 3 s later (broken at once, nothing in the air) and after a jump back (whole again).
        /// </summary>
        private IEnumerator WorldShots(TelemetryMatchReplayer rep)
        {
            var cam = new GameObject("[LR2 ReplayCheck Camera]").AddComponent<Camera>();
            cam.depth = 100f;
            cam.fieldOfView = 60f;
            int n = 0;
            foreach (var (t, pos, what) in rep.WorldMoments(4))
            {
                n++;
                // from where it can be seen best: of twelve places round it the one with the longest free view
                Vector3 from = pos + new Vector3(4f, 1f, 0f);
                float free = 0f;
                for (int k = 0; k < 12; k++)
                {
                    Vector3 way = Quaternion.Euler(0f, k * 30f, 0f) * Vector3.forward;
                    Vector3 near = pos + way * 0.7f;
                    float far = Physics.Raycast(near, way, out var wall, 5.5f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? wall.distance - 0.3f : 5.5f;
                    if (far > free) { free = far; from = near + way * far + Vector3.up * 0.4f; }
                }
                cam.transform.position = from;
                cam.transform.LookAt(pos);
                rep.SeekTo(Mathf.Max(0f, t - 0.7f));
                yield return new WaitForSecondsRealtime(0.35f);
                yield return Picture($"world_{n}_1_before");
                while (rep != null && rep.MatchTime < t + 0.12f && !rep.Finished) yield return null;
                yield return Picture($"world_{n}_2_breaks");
                while (rep != null && rep.MatchTime < t + 1.2f && !rep.Finished) yield return null;
                yield return Picture($"world_{n}_3_after");
                rep.SeekTo(t + 3f);
                yield return new WaitForSecondsRealtime(0.25f);
                yield return Picture($"world_{n}_4_jumped_past");
                rep.SeekTo(Mathf.Max(0f, t - 0.7f));
                yield return new WaitForSecondsRealtime(0.25f);
                yield return Picture($"world_{n}_5_jumped_back");
                Note($"world {n}: {what} at t={t:F2}, place {pos}, seen from {from}, fps={1f / Mathf.Max(1e-4f, Time.smoothDeltaTime):F0}");
            }
            Note($"{n} places; world: {rep.WorldNote}");
            Destroy(cam.gameObject);
        }

        private IEnumerator Picture(string file)
        {
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex == null) yield break;
            File.WriteAllBytes(Path.Combine(_out, file + ".png"), tex.EncodeToPNG());
            Destroy(tex);
        }

        /// <summary>How many soldiers have a recoil that is still going round (see NetGame.StopKicks).</summary>
        private static int Looping()
        {
            int n = 0;
            foreach (var r in FindObjectsByType<KINEMATION.ProceduralRecoilAnimationSystem.Runtime.RecoilAnimation>())
                if (RecoilGoesRound(r)) n++;
            return n;
        }

        private static readonly System.Reflection.FieldInfo LoopField = typeof(KINEMATION.ProceduralRecoilAnimationSystem.Runtime.RecoilAnimation)
            .GetField("_isLooping", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        private static bool RecoilGoesRound(KINEMATION.ProceduralRecoilAnimationSystem.Runtime.RecoilAnimation r) =>
            r != null && LoopField != null && (bool)LoopField.GetValue(r);

        private void Note(string s)
        {
            Debug.Log("[LR2] REPLAYCHECK " + s);
            try { File.AppendAllText(Path.Combine(_out, "replaycheck_log.txt"), $"{DateTime.Now:HH:mm:ss} {s}\n"); } catch { }
        }
    }
}
