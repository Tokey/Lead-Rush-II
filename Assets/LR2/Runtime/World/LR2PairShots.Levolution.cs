using System.Collections;
using System.Collections.Generic;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World
{
    internal sealed partial class LR2PairShots
    {
        /// <summary>
        /// 12-22, <c>-lr2PairParts levolution</c> (with <c>-lr2Levolution -lr2Breach -lr2Collapse -lr2Look</c>, on Foundry): the old chimney.
        /// Grenades go off at its foot, one after the other, until it falls by its own rule (the log says how hard the rest of the foot is
        /// pressed after each); <c>-lr2LevoWay n</c> brings it down the n-th way at once. The fall is filmed from two places: time stands
        /// still at each moment while both pictures are taken (<c>levo_a_*</c>, <c>levo_b_*</c>, the number is the time since the
        /// warning in tenths of a second). Then the way it opened from inside and outside, a lying section from close by, the smoke 15 and 40 s later, and the
        /// jumps of a replay: back up, half way down, all down.
        /// <para>On the other maps, and on Foundry with <c>-lr2LevoBolt</c>, lightning does it: the storm cell (<c>warning</c>), the bolt held at
        /// its peak, then the fall of that structure at its own moments, its cover and the way it opened. With <c>-lr2LevoAt s</c> the strike of
        /// a running match does it instead of the film (the pictures wait for it).</para>
        /// </summary>
        private IEnumerator LevolutionFilm(Vector3 outside, float outsideYaw)
        {
            if (LR2Levolution.Stacks.Count == 0) { Debug.Log("[LR2] PAIR SHOTS levolution: nothing to bring down on this map (or it is off)"); yield break; }
            var stack = LR2Levolution.Stacks[0];
            Vector3 foot = stack.Foot;
            var steel = stack as LR2BigFall;
            var brick = stack as LR2OldStack;
            Vector3 centre = steel != null ? steel.LandsRound : foot;
            bool bolt = steel != null || LR2RunFlags.HasFlag("-lr2LevoBolt");
            int forced = LR2RunFlags.HasFlag("-lr2LevoWay") ? Mathf.Clamp((int)LR2RunFlags.Number("-lr2LevoWay", 1f), 0, stack.Ways - 1) : -1;
            int way = forced >= 0 ? forced : Mathf.Min(1, stack.Ways - 1);
            Vector3 d = Quaternion.Euler(0f, stack.AzimuthOf(way), 0f) * Vector3.forward;
            Alone(null);
            At(outside, outsideYaw);
            var places = LevoPlaces(foot, d, centre, stack);
            if (places.Count == 0) { Debug.Log("[LR2] PAIR SHOTS levolution: no place to look from"); yield break; }
            At(new Vector3(places[0].x, places[0].y - 1.6f, places[0].z), Quaternion.LookRotation(foot - places[0]).eulerAngles.y);

            Pose View(int i)
            {
                // the bolt and the first lean are high up, the rest is where it lands
                float high = stack.Top.y - foot.y, k = steel == null ? 0f : Mathf.Clamp01((stack.Seconds - 3f) / 3f);
                Vector3 look = steel == null ? foot + d * 4.5f + Vector3.up * 5f : Vector3.Lerp(foot + d * 3f + Vector3.up * high * 0.52f, centre + Vector3.up * 2.2f, k);
                return new Pose(places[i], Quaternion.LookRotation(look - places[i]));
            }
            IEnumerator Both(string name)
            {
                float scale = Time.timeScale;
                Time.timeScale = 0f;
                for (int i = 0; i < places.Count; i++)
                {
                    _drawer.pose = View(i);
                    for (int f = 0; f < 8; f++) yield return null;
                    yield return Shot($"levo_{(char)('a' + i)}_{name}", 0f);
                }
                _drawer.pose = View(0);
                Time.timeScale = scale;
            }

            _drawer.pose = View(0);
            yield return Frames(90);
            yield return Both("before");
            // its foot from close by
            _drawer.pose = new Pose(foot + d * 4.2f + Vector3.up * 1.6f, Quaternion.LookRotation(-d * 4.2f + Vector3.up * 0.6f));
            yield return Shot("levo_foot", 0.4f);

            if (bolt)
            {
                var ws = WeatherSystem.Instance;
                bool match = LR2RunFlags.HasFlag("-lr2LevoAt");
                if (match)
                {
                    for (int guard = 0; guard < 20000 && stack.Stands; guard++)
                    {
                        if (LR2LevoStrike.Left > 0f && LR2LevoStrike.Left < 2f) { yield return Both("warning"); break; }
                        yield return null;
                    }
                    for (int guard = 0; guard < 600 && stack.Stands; guard++) yield return null;
                    yield return Both("bolt");
                }
                else
                {
                    ws?.StormFx?.Quiet(120f);
                    WeatherSystem.StormCell = 1f;
                    WeatherSystem.Gust = 0.8f;
                    ws?.Thunderhead(new Vector3(foot.x, 0f, foot.z), 420f);
                    yield return Frames(Mathf.RoundToInt(6f / Step));
                    yield return Both("warning");
                    WeatherSystem.Gust = 0f;
                    ws?.StormFx?.Hold(4f);
                    bool drawn = ws != null && ws.StrikeThing(stack.Top);
                    yield return Frames(12);
                    yield return Both("bolt");
                    ws?.StormFx?.Hold(0f);
                    stack.Begin(way, 77, null, replay: false, lightning: true);
                    Debug.Log($"[LR2] PAIR SHOTS levolution: bolt drawn {drawn}");
                }
            }
            else if (forced >= 0) LR2Levolution.Fall(0, forced, 77, null);
            else
            {
                Vector3 side = Vector3.Cross(Vector3.up, d);
                Vector3[] throws = { foot + Flat4(d) * 1.45f + side * 0.1f, foot + Flat4(side) * 1.45f, foot + Flat4(-side) * 1.45f, foot + Flat4(d) * 1.4f - side * 0.6f };
                for (int g = 0; g < throws.Length && stack.Stands; g++)
                {
                    Vector3 at = throws[g] + Vector3.up * 0.25f;
                    int holes = WallBreach.HolesOpened;
                    WallBreach.OnBlast(at, 1f);
                    LR2Blast.Frag(at);
                    yield return Frames(45);
                    Debug.Log(System.FormattableString.Invariant($"[LR2] PAIR SHOTS levolution: grenade {g + 1} at {at}, {WallBreach.HolesOpened - holes} holes, pressure {brick.Pressure:0.00} (falls at 2.45), stands {stack.Stands}"));
                    if (!stack.Stands) break;
                    yield return Shot($"levo_foot_{g + 1}", 0.8f);
                }
                if (stack.Stands) { Debug.Log("[LR2] PAIR SHOTS levolution: it still stands, brought down by hand"); LR2Levolution.Fall(0, way, 77, null); }
            }
            _drawer.pose = View(0);
            float slowest = 0f;
            foreach (float when in stack.Moments)
            {
                for (int guard = 0; guard < 900 && stack.Seconds < when; guard++)
                {
                    float from = Time.realtimeSinceStartup;
                    yield return null;
                    slowest = Mathf.Max(slowest, Time.realtimeSinceStartup - from);
                }
                yield return Both(Mathf.RoundToInt(when * 10f).ToString("000"));
            }
            Debug.Log(System.FormattableString.Invariant($"[LR2] PAIR SHOTS levolution: {LR2Levolution.Last}; down {stack.IsDown}, slowest frame on the way {slowest * 1000f:0} ms, wall falls {CellWall.Collapses}, ways through walls {CellWall.PathsMade}, {LR2LingerSmoke.Describe()}, {LR2Fallout.Describe()}"));

            WeatherSystem.StormCell = 0f;
            // what is there now: from the other side of the wall, along the way it opened, and a section from 3 m
            Vector3 cover = stack.CoverAt(0), second = stack.CoverAt(1);
            Vector3 across = Vector3.Cross(Vector3.up, d);
            _drawer.pose = new Pose(cover + across * 3.2f + Vector3.up * 0.7f, Quaternion.LookRotation(-across * 3.2f - Vector3.up * 0.6f));
            yield return Shot("levo_cover", 0.5f);
            _drawer.pose = new Pose(cover - d * 2.2f - across * 2.4f + Vector3.up * 0.8f, Quaternion.LookRotation(d * 6f + across * 2f + Vector3.up * 0.2f));
            yield return Shot("levo_way_out", 0.5f);
            _drawer.pose = new Pose(second + d * 3.6f + across * 1.6f + Vector3.up * 0.8f, Quaternion.LookRotation(-d * 6f - across * 2.4f + Vector3.up * 0.8f));
            yield return Shot("levo_way_in", 0.5f);
            _drawer.pose = new Pose(second + d * 1.2f - across * 2.2f + Vector3.up * 0.7f, Quaternion.LookRotation(-d * 1.6f + across * 1.2f + Vector3.up * 2.6f));
            yield return Shot("levo_roof", 0.5f);
            _drawer.pose = View(0);
            yield return Frames(Mathf.RoundToInt(5f / Step));
            yield return Both("smoke_15s");
            yield return Frames(Mathf.RoundToInt(24f / Step));
            yield return Both("smoke_40s");

            // what a replay does with it: the foot's cells keep the state they have
            LR2WallDust.Clear();
            stack.ReplaySet(null, 0f);
            yield return Both("jump_whole");
            stack.ReplaySet($"way={way};seed=77", stack.Moments[6]);
            yield return Both("jump_half");
            yield return Frames(Mathf.RoundToInt(3f / Step));
            yield return Both("jump_half_then");
            stack.ReplaySet($"way={way};seed=77", 60f);
            yield return Both("jump_down");
            _drawer.pose = null;
            At(outside, outsideYaw);
            yield return Frames(4);
        }

        /// <summary>The side of a square foot that looks this way.</summary>
        private static Vector3 Flat4(Vector3 d) => Mathf.Abs(d.x) > Mathf.Abs(d.z) ? new Vector3(Mathf.Sign(d.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(d.z));

        /// <summary>Two eyes on the floor from which most of the shaft and of the place where it will lie can be seen, a good angle apart.</summary>
        private static List<Vector3> LevoPlaces(Vector3 foot, Vector3 d, Vector3 centre, LR2BigThing thing)
        {
            var found = new List<(Vector3 at, float score, float turn)>();
            for (int a = 0; a < 360; a += 12)
                for (float far = 13f; far <= (thing is LR2BigFall ? 32f : 24f); far += 2.5f)
                {
                    Vector3 o = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                    if (!NavMesh.SamplePosition(centre + o * far, out var hit, 1.2f, NavMesh.AllAreas) || Mathf.Abs(hit.position.y - foot.y) > 0.6f) continue;
                    Vector3 eye = hit.position + Vector3.up * 1.6f;
                    float s = 0f;
                    float high = thing.Top.y - foot.y;
                    foreach (float y in new[] { 0.11f, 0.28f, 0.48f, 0.7f, 0.93f })
                        if (Seen(eye, foot + Vector3.up * (y * high))) s += 1f;
                    foreach (float t in new[] { -3f, 0f, 3f })
                        if (Seen(eye, (centre == foot ? foot + d * 7.8f : centre) + d * t + Vector3.up * 1.6f)) s += 0.8f;
                    s += 0.8f * Mathf.Abs(Vector3.Cross(o, d).y) - 0.05f * Mathf.Abs(far - 18f);      // it falls across the picture
                    if (Physics.CheckSphere(eye, 0.4f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                    found.Add((eye, s, a));
                }
            found.Sort((x, y) => y.score.CompareTo(x.score));
            var picked = new List<Vector3>();
            if (found.Count == 0) return picked;
            picked.Add(found[0].at);
            foreach (var f in found)
                if (Mathf.Abs(Mathf.DeltaAngle(f.turn, found[0].turn)) > 60f) { picked.Add(f.at); break; }
            Debug.Log(System.FormattableString.Invariant($"[LR2] PAIR SHOTS levolution: looks from {string.Join(" and ", picked)}, best score {found[0].score:0.0} of 8.2"));
            return picked;
        }

        private static bool Seen(Vector3 eye, Vector3 at) =>
            !Physics.Linecast(eye, at, out var hit, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) || hit.collider.GetComponentInParent<LR2BigThing>() != null;
    }
}
