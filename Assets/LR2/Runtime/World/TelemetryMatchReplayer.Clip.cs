using System;
using System.Collections.Generic;
using LR2.Game;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// Which seconds of a logged match a clip shows. Every rule here is the same for a person and for a bot: a clip must not tell by
    /// its gaps, its length or its place in the match who is in it.
    /// </summary>
    public partial class TelemetryMatchReplayer
    {
        /// <summary>
        /// How long a Turing clip shows the watched soldier dead, whoever he is; then it goes on with his respawn. A person waits for
        /// the killcam and his dying view (4.2 s as a rule, up to 7.2 s) and a bot 2 s, so in a clip that follows the log the one who
        /// lies longer is the person. Live trials respawn after the same time.
        /// </summary>
        public const float DeadViewSeconds = 1.5f;
        /// <summary>Side by side both soldiers share one clock, and the soldier on the other side would tell by the distance he jumps how
        /// long the wait was. So there the clip goes on this long after the death, whoever died: longer than anybody waits.</summary>
        private const float PairBackSeconds = 8f;
        /// <summary>A soldier who has just respawned stands there with his gun still coming up from below (half a second in the pose log,
        /// for a person and for a bot alike), so a half of the screen has no gun and no arms. A clip that leaves out a death goes on a
        /// second after the respawn or later (FindDeadTimes); side by side a clip does not begin between a death and that second either.</summary>
        private const float FreshSeconds = 1f;

        private struct SubjEvent { public float t; public int kind, actor, target; }   // kind: 0 shot, 1 hit, 2 kill, 3 grenade

        private struct ClipWindow
        {
            public float start, end;     // log time
            public float len;            // seconds of the clip that the log can fill
            public bool fresh;           // side by side: it begins while a watched soldier is dead or has only just respawned
            public float dead;           // seconds of the clip that show a watched soldier dead, added up over the soldiers
            public int taken;            // hits on the watched soldiers
            public float both, either;   // how well it fits the asked moment: the worse of the soldiers, and their mean
            public int busy, fights;     // own actions of the watched soldiers, and everything by them or on them
        }

        private readonly Dictionary<int, List<Vector2>> _dead = new Dictionary<int, List<Vector2>>();   // per watched soldier: killed at, back at
        private readonly List<Vector3> _gaps = new List<Vector3>();   // a watched soldier dies at, a clip goes on at, he is back at
        private readonly List<Vector2> _cuts = new List<Vector2>();   // log times this clip leaves out: from, to

        // clips this session has shown already
        private static readonly List<(string dir, int id, float from, float to)> s_shown = new List<(string, int, float, float)>();
        /// <summary>A new session may show every part of a match again.</summary>
        public static void ForgetShownClips() => s_shown.Clear();

        /// <summary>The kind of moment the clip shows, and whether a window of that kind was found (false: the closest one).</summary>
        public TuringMoment ChosenMoment { get; private set; } = TuringMoment.Busiest;
        public bool MomentFits { get; private set; } = true;

        // ---- the clock of a clip ------------------------------------------------------------------------------------------------

        /// <summary>The time in the log that the clip shows now.</summary>
        public float MatchTime => LogTime(_clipElapsed);
        /// <summary>How often the clip has left out a dead time so far.</summary>
        public int CutsPassed { get; private set; }

        /// <summary>The clip has not begun. Until 12-22 its clock ran behind the loading curtain: the first second or more of every
        /// showcase was never seen, and the map set itself up while the clip played.</summary>
        public bool Holding { get; private set; }
        private float _heldFrom = -1f;
        private const float LongestHold = 15f;

        /// <summary>A clip waits behind the loading curtain and its match clock stands still.</summary>
        public static bool IsHolding => Instance != null && Instance.Holding;

        /// <summary>A live trial plays behind its curtain, with its shots in the ear and its clock running. So a blind trial waits only
        /// when all trials of the session are recordings: next to live ones it would be known by its silence and its full clock.</summary>
        private bool WaitsForCurtain => _spec.sideBySide || !_spec.fullMatchViewer && TuringTestRunner.SessionAllReplay;

        /// <summary>The soldiers stand in the first picture of the clip, in silence, until the curtain opens on the finished map. The
        /// viewer of a whole match and scripted runs (no curtain) go on at once.</summary>
        private void Hold()
        {
            if (!Holding) return;
            if (_heldFrom < 0f) _heldFrom = Time.unscaledTime;
            Holding = (!WorldSet || LR2.UI.LR2LoadingIntro.IsOpaque) && Time.unscaledTime - _heldFrom < LongestHold;
            LR2.Audio.LR2Audio.MenuQuiet = Holding;
        }

        private float LogTime(float elapsed)
        {
            float t = _clipStartT + elapsed;
            for (int i = 0; i < _cuts.Count && t >= _cuts[i].x; i++) t += _cuts[i].y - _cuts[i].x;
            return t;
        }

        /// <summary>For the check: the time of the log so many seconds into the clip.</summary>
        internal float LogTimeAt(float elapsed) => LogTime(elapsed);

        private float ElapsedAt(float logTime) => Mathf.Clamp(Shown(_clipStartT, logTime), 0f, _clipDuration);

        /// <summary>Seconds that a clip from <paramref name="start"/> on (its cuts are in _cuts) shows until this log time.</summary>
        private float Shown(float start, float logTime)
        {
            float e = logTime - start;
            for (int i = 0; i < _cuts.Count && logTime > _cuts[i].x; i++) e -= Mathf.Min(logTime, _cuts[i].y) - _cuts[i].x;
            return e;
        }

        private bool LeftOut(float logTime)
        {
            foreach (var c in _cuts) if (logTime > c.x && logTime < c.y) return true;
            return false;
        }

        private bool CrossesCut(float before, float now)
        {
            // the start of the cut, not its end: rounding can put the clock a hair before the end
            foreach (var c in _cuts) if (before < c.x && now >= c.x) return true;
            return false;
        }

        /// <summary>The dead time that a clip from <paramref name="start"/> on leaves out (into _cuts), and the log time it ends at.</summary>
        private float CutFrom(float start)
        {
            _cuts.Clear();
            float t = start, left = _clipDuration;
            for (int i = 0; i < _gaps.Count; i++)
            {
                var d = _gaps[i];
                float from = Mathf.Max(d.x, t) + DeadViewSeconds, to = d.y;
                if (d.z <= from) continue;     // alive again by then, in view or before the clip begins: there is nothing to leave out
                if (from - t >= left) break;
                // the next death came before the clip goes on, or just after it: later still
                while (i + 1 < _gaps.Count && _gaps[i + 1].x <= to + 0.5f) to = Mathf.Max(to, _gaps[++i].y);
                if (to - from < 0.05f) continue;
                _cuts.Add(new Vector2(from, to));
                left -= from - t;
                t = to;
            }
            return t + left;
        }

        /// <summary>A match too short for the clip and the time it leaves out: the clip ends with the match.</summary>
        private void EndWithTheMatch(ref float end)
        {
            if (_logEndT <= _logStartT || end <= _logEndT) return;
            _clipDuration = Mathf.Max(1f, ElapsedAt(_logEndT));
            _cuts.RemoveAll(c => c.y > _logEndT);
            end = _logEndT;
        }

        // ---- the choice of the window -------------------------------------------------------------------------------------------

        private static List<int> WatchedIds(TuringTrialSpec spec, int focal)
        {
            var ids = new List<int>();
            if (spec.sideBySide)
            {
                if (spec.pairLeftActorId > 0) ids.Add(spec.pairLeftActorId);
                if (spec.pairRightActorId > 0) ids.Add(spec.pairRightActorId);
            }
            else if (focal > 0) ids.Add(focal);
            return ids;
        }

        /// <summary>From when to when the watched soldiers lay dead (a log without RESPAWN rows: 8 s, longer than anybody waits), and
        /// where a clip goes on after it.</summary>
        private void FindDeadTimes(TuringTrialSpec spec, List<int> ids)
        {
            _dead.Clear();
            _gaps.Clear();
            foreach (int id in ids) _dead[id] = new List<Vector2>();
            bool says = _events.Exists(e => e.type == "RESPAWN");
            foreach (var e in _events)
            {
                if (e.type == "KILL")
                {
                    if (_dead.TryGetValue(e.targetId, out var d) && (d.Count == 0 || d[d.Count - 1].y <= e.t))
                        d.Add(new Vector2(e.t, says ? float.MaxValue : e.t + 8f));
                }
                else if (e.type == "RESPAWN" && _dead.TryGetValue(e.actorId, out var d) && d.Count > 0 && d[d.Count - 1].y > e.t)
                    d[d.Count - 1] = new Vector2(d[d.Count - 1].x, e.t);
            }
            if (spec.fullMatchViewer) return;   // the viewer shows the match as it was
            foreach (var lives in _dead.Values)
                foreach (var d in lives)
                    _gaps.Add(new Vector3(d.x, spec.sideBySide && d.y < float.MaxValue ? Mathf.Max(d.x + PairBackSeconds, d.y + 1f) : d.y, d.y));
            _gaps.Sort((a, b) => a.x.CompareTo(b.x));
        }

        /// <summary>
        /// 12-11 (user: "pick meaningful moments, and moments that are similar for both bot and the player: gunfight, intense
        /// moments, slow moments"). Every start, half a second apart, is judged from the logged events: GUNFIGHT = a fight that
        /// starts a few seconds in; INTENSE = the most combat; CALM = no shots, no damage, alive throughout; BUSIEST = the most own
        /// actions. Side by side a window must fit both soldiers (the lower of the two scores) when bothSameMoment, else either.
        /// 12-22: windows in which a watched soldier lies dead or dies come last, and of equally good ones those in which he is hit
        /// least come first (the hit push of a person is a third of a bot's, and it is in the pose log). A random one of the good
        /// windows is taken, and none that this session has shown before while there are others.
        /// </summary>
        private void FindClipWindow(TuringTrialSpec spec)
        {
            ChosenMoment = TuringMoment.Busiest;
            MomentFits = true;
            float minT = Mathf.Max(0f, _logStartT), maxT = _logEndT > minT + 5f ? _logEndT : spec.durationSeconds;
            var ids = WatchedIds(spec, FocalActorId);
            FindDeadTimes(spec, ids);
            _clipStartT = minT;
            float lastStart = Mathf.Max(minT, maxT - _clipDuration);
            if (ids.Count == 0 || lastStart <= minT + 0.5f || spec.clipStartMode == TuringClipStartMode.Beginning) return;

            var ev = new List<SubjEvent>();
            foreach (var e in _events)
            {
                int k = e.type == "SHOT" ? 0 : e.type == "HIT" ? 1 : e.type == "KILL" ? 2 : e.type == "GRENADE_THROW" ? 3 : -1;
                if (k >= 0 && (ids.Contains(e.actorId) || ((k == 1 || k == 2) && ids.Contains(e.targetId))))
                    ev.Add(new SubjEvent { t = e.t, kind = k, actor = e.actorId, target = e.targetId });
            }
            var windows = new List<ClipWindow>();
            int first = 0;
            for (float s = minT; s <= lastStart + 0.001f; s += 0.5f)
            {
                while (first < ev.Count && ev[first].t < s - 2f) first++;
                windows.Add(Judge(spec, ids, ev, first, s));
            }
            // the time that is left out has to be in the log as well, so late windows can be too short
            float longest = 0f;
            foreach (var w in windows) longest = Mathf.Max(longest, w.len);
            if (longest < _clipDuration - 0.1f) longest *= 0.9f;
            windows.RemoveAll(w => w.len < longest - 0.1f);
            Prefer(ref windows, w => !w.fresh);
            Prefer(ref windows, w => !WasShown(spec, ids, w));
            _clipStartT = Pick(spec, windows).start;
        }

        private ClipWindow Judge(TuringTrialSpec spec, List<int> ids, List<SubjEvent> ev, int firstEvent, float start)
        {
            var w = new ClipWindow { start = start, end = CutFrom(start) };
            float lo = start, hi = _logEndT > _logStartT ? Mathf.Min(w.end, _logEndT) : w.end, worst = float.MaxValue, sum = 0f;
            w.end = hi;      // a soldier who is not back before the match ends made the clip endless, so it never counted as shown before
            w.len = Shown(lo, hi);
            foreach (int id in ids)
            {
                float dead = 0f, backAt = -999f;
                foreach (var d in _dead[id])
                {
                    if (d.x < hi && d.y > lo) dead += Shown(lo, Mathf.Min(d.y, hi)) - Shown(lo, Mathf.Max(d.x, lo));
                    if (d.y <= lo) backAt = d.y;
                    if (spec.sideBySide && d.x < lo && lo < d.y + FreshSeconds) w.fresh = true;
                }
                int shots = 0, shotsBefore = 0, hits = 0, kills = 0, taken = 0, takenBefore = 0, nades = 0;
                float firstFight = -1f;
                for (int i = firstEvent; i < ev.Count && ev[i].t <= hi; i++)
                {
                    var e = ev[i];
                    if (LeftOut(e.t)) continue;
                    bool inside = e.t >= lo, on = e.target == id && (e.kind == 1 || e.kind == 2);
                    if (e.actor == id)
                    {
                        if (!inside) { if (e.kind == 0) shotsBefore++; }
                        else if (e.kind == 0) shots++;
                        else if (e.kind == 1) hits++;
                        else if (e.kind == 2) kills++;
                        else nades++;
                        if (inside && e.kind <= 1 && firstFight < 0f) firstFight = e.t - lo;
                    }
                    if (on)
                    {
                        if (!inside) takenBefore++;
                        else
                        {
                            if (e.kind == 1) taken++;
                            if (firstFight < 0f) firstFight = e.t - lo;
                        }
                    }
                    if (inside && (e.actor == id || on)) w.fights++;
                }
                float sc;
                switch (spec.moment)
                {
                    case TuringMoment.Gunfight:
                        // the fight should start 1 to 6 s in, so the clip shows the lead-up and the whole exchange
                        float lead = firstFight < 0f ? 0f : firstFight < 1f ? 0.4f : firstFight <= 6f ? 1f : firstFight <= 0.45f * _clipDuration ? 0.6f : 0.2f;
                        sc = shots >= 2 && hits + taken >= 1 ? (1f + 0.15f * Mathf.Min(hits + 2 * kills, 10)) * lead : 0f;
                        break;
                    case TuringMoment.Intense:
                        sc = 0.15f * shots + hits + 3f * kills + nades;
                        break;
                    default:   // calm: no shots (also none just before it), no damage either way, alive throughout and not just respawned
                        bool calm = shots + shotsBefore == 0 && hits == 0 && kills == 0 && taken + takenBefore == 0 && dead <= 0f && lo - backAt > 2f;
                        sc = calm ? 1f : 0f;
                        break;
                }
                w.dead += dead;
                w.taken += taken;
                w.busy += shots + hits + kills + nades;
                worst = Mathf.Min(worst, sc);
                sum += sc;
            }
            w.both = worst;
            w.either = sum / ids.Count;
            return w;
        }

        private ClipWindow Pick(TuringTrialSpec spec, List<ClipWindow> all)
        {
            var clean = all.FindAll(w => w.dead <= 0f);
            var quiet = clean.Count > 0 ? clean : LeastDead(all);
            if (spec.clipStartMode == TuringClipStartMode.Random) return quiet[UnityEngine.Random.Range(0, quiet.Count)];

            ClipWindow pick;
            if (spec.moment != TuringMoment.Busiest)
            {
                ChosenMoment = spec.moment;
                float keep = spec.moment == TuringMoment.Intense ? 0.85f : spec.moment == TuringMoment.Gunfight ? 0.6f : 1f;
                Func<ClipWindow, float> fit = w => spec.bothSameMoment ? w.both : w.either, one = w => w.either;
                if (Choose(clean, fit, keep, out pick)) return pick;
                // a death that every clip shows alike gives nothing away, so there the asked moment counts for more
                if (Choose(LeastDead(all.FindAll(w => fit(w) > 0f)), fit, keep, out pick)) return pick;
                MomentFits = false;
                if (Choose(clean, one, keep, out pick)) return pick;
                if (Choose(LeastDead(all.FindAll(w => one(w) > 0f)), one, keep, out pick)) return pick;
                if (spec.moment == TuringMoment.Calm && Choose(quiet, w => 1f / (1f + w.fights), 1f, out pick)) return pick;   // the least combat
                ChosenMoment = TuringMoment.Busiest;
            }
            // a side-by-side pair takes any busy window (at least 60 % of the busiest), so repeated pairs from one match differ
            float busy = spec.sideBySide ? 0.6f : 0.85f;
            if (Choose(clean, w => w.busy, busy, out pick) || Choose(LeastDead(all.FindAll(w => w.busy > 0)), w => w.busy, busy, out pick)) return pick;
            return quiet[0];
        }

        /// <summary>One of the windows that score at least <paramref name="keep"/> of the best, of those with the fewest hits taken.</summary>
        private static bool Choose(List<ClipWindow> from, Func<ClipWindow, float> score, float keep, out ClipWindow pick)
        {
            pick = default;
            float best = 0f;
            foreach (var w in from) best = Mathf.Max(best, score(w));
            if (best <= 0f) return false;
            from = from.FindAll(w => score(w) >= keep * best);
            int least = int.MaxValue;
            foreach (var w in from) least = Mathf.Min(least, w.taken);
            from = from.FindAll(w => w.taken == least);
            pick = from[UnityEngine.Random.Range(0, from.Count)];
            return true;
        }

        private static List<ClipWindow> LeastDead(List<ClipWindow> from)
        {
            float least = float.MaxValue;
            foreach (var w in from) least = Mathf.Min(least, w.dead);
            return from.FindAll(w => w.dead <= least + 0.25f);
        }

        private static void Prefer(ref List<ClipWindow> from, Predicate<ClipWindow> which)
        {
            var some = from.FindAll(which);
            if (some.Count > 0) from = some;
        }

        /// <summary>The practice clip, or an earlier trial, showed a good part of this window already: seen again, it is recognised.</summary>
        private static bool WasShown(TuringTrialSpec spec, List<int> ids, ClipWindow w)
        {
            foreach (var s in s_shown)
                if (ids.Contains(s.id) && Mathf.Min(w.end, s.to) - Mathf.Max(w.start, s.from) > 0.25f * (w.end - w.start)
                    && string.Equals(s.dir, spec.logMatchDir, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private void NoteShown(TuringTrialSpec spec, float end)
        {
            if (spec.fullMatchViewer) return;
            foreach (int id in WatchedIds(spec, FocalActorId)) s_shown.Add((spec.logMatchDir, id, _clipStartT, end));
        }
    }
}
