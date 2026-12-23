using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.World
{
    // What breaks, falls, shoots and walks. The effects of the walls, the blasts and the large falls call this; in a replay the same calls come again,
    // so nothing has to be logged for it. A minute of it is kept: the killcam shows a moment that is some seconds old, and there the clouds are set up
    // from what had happened until then.
    public sealed partial class LR2DustSim
    {
        private const float Kept = 75f, FarthestStart = 75f;
        private readonly List<LR2DustPlan.Event> _log = new List<LR2DustPlan.Event>(512);
        private int _cursor;                // the next event that the clouds do not know yet
        private float _was;
        private int _seed = 1;

        private struct Beginning { public Vector3 middle; public float floor; public int scale; public float at; public int seed; public bool past; public Color colour; }
        private readonly List<Beginning> _begin = new List<Beginning>(Clouds);

        private static bool Killcam => KillcamDirector.IsPlaying && KillcamDirector.Instance.DebugSampleTime > 0f;
        /// <summary>The moment that is shown.</summary>
        private static float Now => Killcam ? KillcamDirector.Instance.DebugSampleTime : Time.time;

        private static bool On => Instance != null && Instance._ready && !Away;
        /// <summary>The list takes events before the simulation is ready: a replay tells what had happened in its first frames.</summary>
        private static bool Listens => Instance != null && !Away;

        // ------------------------------------------------------------------------------------------------ calls of the effects

        /// <summary>Material torn out of a wall at these places (LR2WallDust.Broke).</summary>
        internal static void Broke(LR2WallDust.Kind kind, Vector3 through, float area, float power, List<Vector3> places)
        {
            if (!On || places.Count == 0) return;
            var b = BoxOf(places);
            if (area > 0.05f) { Instance.Gone(places, through); Instance.Broken(b); }
            if (area < LR2DustPlan.LeastTorn) return;           // a round into a wall: that is LR2HitFx's
            Instance.Note(new LR2DustPlan.Event { what = LR2DustPlan.What.Torn, a = b.min, b = b.max, way = through.normalized, size = area, power = power, colour = LR2DustPlan.ColourOf((int)kind) });
        }

        /// <summary>A section lets go along these places (LR2WallDust.Seam).</summary>
        internal static void Seam(LR2WallDust.Kind kind, Vector3 side, float area, List<Vector3> places)
        {
            if (!On || places.Count == 0) return;
            var b = BoxOf(places);
            Instance.Broken(b);
            // the line runs over the upper edge; what falls reaches down to the floor
            float height = Mathf.Clamp(area / Mathf.Max(0.8f, Mathf.Max(b.size.x, b.size.z)), 0.4f, 4f);
            b.min = new Vector3(b.min.x, Mathf.Max(b.max.y - height - 0.4f, Floor(b.center) + 0.05f), b.min.z);
            Instance.Note(new LR2DustPlan.Event { what = LR2DustPlan.What.Seam, a = b.min, b = b.max, way = side.normalized, size = area, power = 1f, colour = LR2DustPlan.ColourOf((int)kind) });
        }

        /// <summary>Something came down (LR2WallDust.Landed).</summary>
        internal static void Landed(LR2WallDust.Kind kind, Bounds b, float area, float speed)
        {
            if (!On || area < 0.03f) return;
            if (area > 0.5f) Instance.Broken(b);
            if (area < LR2DustPlan.LeastLanded) return;         // single bricks
            Instance.Note(new LR2DustPlan.Event { what = LR2DustPlan.What.Landed, a = b.min, b = new Vector3(b.max.x, b.min.y + 0.3f, b.max.z), way = Vector3.up, size = area, power = speed, colour = LR2DustPlan.ColourOf((int)kind) });
        }

        /// <summary>A grenade (LR2Blast.Frag). The killcam shows a blast again: the clouds know it already.</summary>
        internal static void Blast(Vector3 at, bool again)
        {
            if (!On || again && Killcam) return;
            Instance.Note(new LR2DustPlan.Event { what = LR2DustPlan.What.Blast, a = at, b = at, way = Vector3.up, power = 1f, colour = LR2DustPlan.ColourOf(0) });
        }

        /// <summary>A drum or a bottle of gas (LR2Blast.Fuel).</summary>
        internal static void Fuel(Vector3 at, float size)
        {
            if (On) Instance.Note(new LR2DustPlan.Event { what = LR2DustPlan.What.Fuel, a = at, b = at, way = Vector3.up, power = size, colour = LR2DustPlan.ColourOf(0) });
        }

        /// <summary>A part of a tower or a crane struck the ground some seconds ago (0: now).</summary>
        internal static void Fell(Vector3 at, Vector3 along, Vector3 push, float wide, float power, int kind, int seed, float since)
        {
            if (!Listens || power <= 0f) return;
            Instance.Broken(new Bounds(at + Vector3.up, new Vector3(Mathf.Abs(along.x) * 2f + wide * 2f, 3f, Mathf.Abs(along.z) * 2f + wide * 2f)));
            // LR2Fallout.Kind: brick, concrete, steel, water
            float much = kind == 2 ? 0.6f : kind == 3 ? 0.5f : 1f;
            Instance.Note(new LR2DustPlan.Event { what = LR2DustPlan.What.Fall, a = at - along, b = at + along, way = push, size = wide, power = power * much, colour = LR2DustPlan.ColourOf(kind == 0 ? 1 : 0), seed = seed }, since);
        }

        /// <summary>A prop broke apart (LR2LingerSmoke.Wreck).</summary>
        internal static void Wrecked(Vector3 centre, Vector3 size, SurfaceType surface)
        {
            if (!On) return;
            Instance.Broken(new Bounds(centre, size));
            Instance.Note(new LR2DustPlan.Event { what = LR2DustPlan.What.Wreck, a = centre - size * 0.5f, b = centre + size * 0.5f, way = Vector3.up, size = size.x * size.y * size.z, power = 1f,
                colour = LR2DustPlan.ColourOf(surface == SurfaceType.Wood ? 3 : surface == SurfaceType.Metal ? 4 : 0) });
        }

        private void OnShot(ShotEvent e)
        {
            if (e.hasEndPoint) Shot(e.origin, e.endPoint, e.suppressed);
            else Shot(e.origin, e.origin + (e.roundDirection.sqrMagnitude > 0.5f ? e.roundDirection : e.direction).normalized * 60f, e.suppressed);
        }

        /// <summary>A round: it leaves a channel in the dust. Also called for the shots of a recorded match.</summary>
        internal static void Shot(Vector3 from, Vector3 end, bool suppressed)
        {
            if (!On || Instance._alive == 0) return;
            Vector3 way = (end - from).normalized;
            if (way.sqrMagnitude < 0.5f) return;
            if (!suppressed) { Instance._flashes[Instance._nextFlash] = new Flash { at = from + way * 0.6f, born = Time.time }; Instance._nextFlash = (Instance._nextFlash + 1) % Instance._flashes.Length; }
            Instance.Note(new LR2DustPlan.Event { what = LR2DustPlan.What.Muzzle, a = from, b = from, way = way, power = suppressed ? 0.5f : 1f, colour = Color.grey });
            Instance.Note(new LR2DustPlan.Event { what = LR2DustPlan.What.Round, a = from, b = end, way = way, power = 1f, colour = Color.grey });
        }

        /// <summary>A jump, a new scene: nothing is in the air. What had happened before the new moment may come after it (<see cref="PastWall"/>).</summary>
        internal static void Clear()
        {
            var s = Instance;
            if (s == null) return;
            s._log.Clear();
            s._cursor = 0;
            if (!s._ready) return;
            foreach (var seen in s._seen) seen.on = false;
            s.Empty();
            s.AllAgain();
        }

        // ------------------------------------------------------------------------------------------------ past events, for a jump in a replay

        /// <summary>For a jump in a replay, from the rows of the match log: a wall fell (<paramref name="area"/> m2) or a grenade went off <paramref name="since"/> seconds ago.</summary>
        internal static void PastWall(int kind, Vector3 at, Vector3 through, float area, float since)
        {
            if (!Listens || since > 60f) return;
            Vector3 along = Vector3.Cross(Vector3.up, through).normalized * Mathf.Clamp(Mathf.Sqrt(area) * 0.5f, 0.3f, 2.5f);
            float floor = Floor(at);
            Instance.Note(new LR2DustPlan.Event { what = LR2DustPlan.What.Seam, a = new Vector3(at.x, floor + 0.05f, at.z) - along, b = new Vector3(at.x, Mathf.Max(at.y, floor + 1f), at.z) + along, way = through, size = area, power = 1f, colour = LR2DustPlan.ColourOf(kind) }, since);
        }

        internal static void PastBlast(Vector3 at, float since)
        {
            if (Listens && since < 40f) Instance.Note(new LR2DustPlan.Event { what = LR2DustPlan.What.Blast, a = at, b = at, way = Vector3.up, power = 1f, colour = LR2DustPlan.ColourOf(0) }, since);
        }

        // ------------------------------------------------------------------------------------------------ the list

        private void Note(LR2DustPlan.Event e, float since = 0f)
        {
            e.at = Time.time - since;
            if (e.seed == 0) e.seed = _seed = _seed * 7 % 9973 + 1;
            int at = _log.Count;
            while (at > 0 && _log[at - 1].at > e.at) at--;
            _log.Insert(at, e);
            if (at < _cursor) _cursor++;
            if (since > 0.05f) _tellAgain = true;
        }

        private bool _tellAgain;                  // something from before was told late: the clouds are set up anew

        private static Bounds BoxOf(List<Vector3> places)
        {
            var b = new Bounds(places[0], Vector3.zero);
            for (int i = 1; i < places.Count; i++) b.Encapsulate(places[i]);
            b.Expand(0.12f);
            return b;
        }

        private static float Floor(Vector3 at) => Physics.Raycast(at + Vector3.up * 0.2f, Vector3.down, out var hit, 12f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? hit.point.y : at.y - 1.5f;

        private void Empty()
        {
            for (int i = 0; i < _clouds.Count; i++) _clouds[i].End();        // what bots look through stays until a new answer comes or it is too old (Through)
            _begin.Clear();
            _alive = 0;
        }

        /// <summary>The clock: it jumps when the killcam begins, ends or cuts; then the clouds are set up anew.</summary>
        private void Clock()
        {
            float now = Now;
            if (_tellAgain || now < _was - 0.05f || now > _was + 1.5f && _was > 0f) { _tellAgain = false; Rebuild(now); }
            _was = now;
            // what is new
            while (_cursor < _log.Count && _log[_cursor].at <= now + 0.001f) Tell(_log[_cursor++]);
            int old = 0;
            while (old < _log.Count && _log[old].at < Time.time - Kept) old++;
            if (old > 32 || _log.Count > 6000) { old = Mathf.Max(old, _log.Count - 5000); _log.RemoveRange(0, old); _cursor = Mathf.Max(0, _cursor - old); }
        }

        private void Tell(in LR2DustPlan.Event e)
        {
            Vector3 mid = (e.a + e.b) * 0.5f;
            if (e.what == LR2DustPlan.What.Round) mid = e.a;
            bool pushes = e.what == LR2DustPlan.What.Round || e.what == LR2DustPlan.What.Muzzle || e.what == LR2DustPlan.What.Walk;
            LR2DustCloud home = null;
            foreach (var c in _clouds)
            {
                if (!c.Alive) continue;
                if (pushes) { if (Meets(c, e)) c.Give(e); continue; }
                // the smaller cells know the wall better; a tower needs the large ones
                if (c.Covers(mid, 2.5f) && (home == null || c.Scale < home.Scale) && !(LR2DustPlan.Starts(e) == 2 && c.Scale < 2 + _coarser)) home = c;
            }
            if (pushes) return;
            if (home != null) { home.Give(e); Push(e, home); return; }
            Push(e, null);
            int size = LR2DustPlan.Starts(e);
            if (size == 0) return;
            if (LR2ParticleLightSync.HasView && (LR2ParticleLightSync.ViewNear(mid) - mid).magnitude > FarthestStart) return;
            foreach (var b in _begin) if ((b.middle - mid).sqrMagnitude < 36f && b.scale >= size + _coarser) return;      // it is among the first events of that one
            if (_begin.Count >= Clouds) return;
            // a tower that has begun to fall goes on in the same direction
            Vector3 middle = mid + (e.what == LR2DustPlan.What.Fall ? new Vector3(e.way.x, 0f, e.way.z).normalized * 4f : Vector3.zero);
            _begin.Add(new Beginning { middle = middle, floor = Mathf.Min(e.a.y, Floor(mid)), scale = size + _coarser, at = e.at, colour = e.colour });
        }

        // the other clouds only feel the pressure of a blast
        private void Push(in LR2DustPlan.Event e, LR2DustCloud but)
        {
            if (e.what != LR2DustPlan.What.Blast && e.what != LR2DustPlan.What.Fuel && e.what != LR2DustPlan.What.Fall) return;
            foreach (var c in _clouds) if (c.Alive && c != but && c.Covers((e.a + e.b) * 0.5f, 0.5f)) c.Give(e, true);
        }

        private static bool Meets(LR2DustCloud c, in LR2DustPlan.Event e)
        {
            var b = new Bounds();
            b.SetMinMax(c.Low, c.High);
            if (b.Contains(e.a) || b.Contains(e.b)) return true;
            return e.what == LR2DustPlan.What.Round && b.IntersectRay(new Ray(e.a, e.way), out float far) && far < (e.b - e.a).magnitude;
        }

        /// <summary>One new cloud a frame: it is some milliseconds of work for the graphics card to look at its place.</summary>
        private bool Beginnings(Vector4 sun)
        {
            if (_begin.Count == 0) return false;
            var b = _begin[0];
            _begin.RemoveAt(0);
            LR2DustCloud c = null;
            foreach (var o in _clouds) if (!o.Alive) { c = o; break; }
            if (c == null)
            {
                // all are in use: the one with the least dust that is not new makes room
                float least = float.MaxValue;
                foreach (var o in _clouds) { float worth = o.All / (o.Scale * o.Scale) * Mathf.Exp(-o.Age * 0.05f) + (o.Age < 5f ? 1000f : 0f); if (worth < least) { least = worth; c = o; } }
            }
            if (!b.past && !Killcam) _seen[_clouds.IndexOf(c)].on = false;
            float now = Now;
            float start = b.past ? now : Mathf.Max(b.at, now - 0.1f);
            c.Begin(_cmd, b.middle, b.floor, b.scale, start, sun, b.colour);
            _alive++;
            for (int i = 0; i < _cursor && i < _log.Count; i++)
            {
                var e = _log[i];
                Vector3 mid = (e.a + e.b) * 0.5f;
                if (e.what == LR2DustPlan.What.Round || e.what == LR2DustPlan.What.Muzzle || !c.Covers(mid, 1f)) continue;
                if (b.past)
                {
                    if (now - e.at > 45f) continue;
                    // each event belongs to one cloud, as in play; the others only feel its pressure
                    bool mine = e.at == b.at && e.seed == b.seed || !(LR2DustPlan.Starts(e) == 2 && c.Scale < 2 + _coarser) && _owned.Add((e.at, e.seed));
                    if (!mine)
                    {
                        if (e.what == LR2DustPlan.What.Blast || e.what == LR2DustPlan.What.Fuel || e.what == LR2DustPlan.What.Fall) c.Give(e, true);
                        continue;
                    }
                    if (e.at < start && LR2DustPlan.Wide(e, 0f) > 0f) start = e.at;
                    c.Give(e);
                    c.Room(e, now);
                    continue;
                }
                // the blast that opened the wall, and whatever else came in the same moment
                if (e.at < b.at - 0.4f) continue;
                if (e.at < start) e.at = start;
                c.Give(e);
            }
            if (b.past) c.Past(start);
            return true;
        }

        private readonly HashSet<(float at, int seed)> _owned = new HashSet<(float, int)>();       // events that a cloud of this rebuild has taken

        /// <summary>The clouds as they are at this moment, from the list: at most three, the newest and the largest first.</summary>
        private void Rebuild(float now)
        {
            Empty();
            _owned.Clear();
            _cursor = 0;
            while (_cursor < _log.Count && _log[_cursor].at <= now) _cursor++;
            for (int i = _cursor - 1; i >= 0 && _begin.Count < Clouds; i--)
            {
                var e = _log[i];
                int size = LR2DustPlan.Starts(e);
                if (size == 0 || now - e.at > 45f) continue;
                Vector3 mid = (e.a + e.b) * 0.5f;
                bool known = false;
                foreach (var b in _begin) known |= (b.middle - mid).sqrMagnitude < 36f && b.scale >= size + _coarser;
                if (known) continue;
                _begin.Add(new Beginning { middle = mid, floor = Mathf.Min(e.a.y, Floor(mid)), scale = size + _coarser, at = e.at, seed = e.seed, past = true, colour = e.colour });
                _owned.Add((e.at, e.seed));
            }
        }

        // ------------------------------------------------------------------------------------------------ those who walk

        private struct Foot { public Vector3 at; public float when; }
        private readonly Dictionary<Combatant, Foot> _feet = new Dictionary<Combatant, Foot>();

        private void Walkers()
        {
            var all = Combatant.All;
            float now = Time.time;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (c == null || !c.IsAlive) continue;
                Vector3 at = c.transform.position;
                if (!_feet.TryGetValue(c, out var was) || now - was.when > 0.5f) { _feet[c] = new Foot { at = at, when = now }; continue; }
                float dt = now - was.when;
                if (dt < 0.05f) continue;
                _feet[c] = new Foot { at = at, when = now };
                Vector3 way = at - was.at;
                float speed = way.magnitude / dt;
                if (speed < 0.4f || speed > 14f) continue;
                var e = new LR2DustPlan.Event { at = now, what = LR2DustPlan.What.Walk, a = was.at, b = at, way = way.normalized, size = dt, power = Mathf.Min(speed / 2f, 3f), colour = Color.grey, seed = i };
                foreach (var cloud in _clouds) if (cloud.Alive && Meets(cloud, e)) cloud.Give(e);
            }
        }
    }
}
