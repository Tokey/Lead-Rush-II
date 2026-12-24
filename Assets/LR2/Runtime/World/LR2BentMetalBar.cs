using System.Collections.Generic;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// One bar of a railing (a rail, a post): where it stands, what holds it, and what rounds and blasts did to it. Numbers only, no
    /// scene objects: the same hits in the same order always give the same bar, in the match and in its replay.
    /// <para>
    /// A round leaves a wound (a hole in and out, or a dent) and a knock: the bar gives way at that place, by some millimetres for the
    /// first round and more for each one after it. When a knock has taken as much as the section can bear, the bar is cut there. What
    /// is left between two cuts is a piece; a piece that nothing holds any more has fallen.
    /// </para>
    /// Steel does not stretch, so the free ends turn on an arc of the same length and draw in; between two holds the way is so small
    /// (under 5 cm on 1.5 m) that the length grows by less than half a percent.
    /// </summary>
    internal sealed class LR2BentBar
    {
        internal struct Joint { public float s; public int bar; public float other; }
        internal struct Knock { public float s, damage; public Vector3 push; }
        internal struct Hole
        {
            public bool on, exit, through;
            /// <summary>Along the bar from the middle of the wound, across the face from its middle, the radius of the hole, of the bare metal, the depth of the dent (metres).</summary>
            public float ds, across, radius, bare, depth;
            public uint seed;
        }
        internal sealed class Wound { public float s; public readonly Hole[] face = new Hole[4]; public bool pock; }
        internal struct Cut { public float s, curlLow, curlHigh; public Vector3 way; public uint seed; }

        // ---- at rest
        public Vector3 a, dir, u, v;            // u, v, dir are at right angles, dir = u x v
        public float length, hu, hv;            // half sizes; a round bar has hu = hv = radius
        public bool round, post;
        /// <summary>A fence post with its panels: takes holes and dents and stays where it is.</summary>
        public bool fixedBar;
        /// <summary>The foot of a post in the floor; the ends of a rail that no post holds, in the wall.</summary>
        public bool heldLow, heldHigh;
        /// <summary>How far up its railing a rail runs (1 the top); a post goes from 0 to 1 along its length.</summary>
        public float up = 1f;
        public int group = -1;
        public readonly List<Joint> joints = new List<Joint>(8);

        // ---- what happened to it
        public readonly List<Knock> knocks = new List<Knock>();
        public readonly List<Wound> wounds = new List<Wound>();
        public readonly List<Cut> cuts = new List<Cut>();
        public readonly List<bool> gone = new List<bool> { false };
        public LR2BentGroup field;
        /// <summary>Changes with every hit; 0 = as it was built.</summary>
        public int version;
        public bool Touched => version > 0;
        /// <summary>A part of it hangs on one hold, or on a rail that does: it sinks into its place (noted by <see cref="Trace"/>).</summary>
        public bool Sinks { get; private set; }

        /// <summary>The bent bar in straight steps, for the next rounds and for the colliders.</summary>
        public struct Node { public Vector3 p; public float s; public int piece; }
        public readonly List<Node> nodes = new List<Node>();

        public const float Hand = 0.014f;           // half the length of a wound's part of the mesh
        private const float MostWounds = 40;

        public void Reset()
        {
            knocks.Clear(); wounds.Clear(); cuts.Clear(); gone.Clear(); gone.Add(false); nodes.Clear();
            version = 0;
        }

        public Vector3 Rest(float s) => a + dir * s;
        public float Low(int piece) => piece == 0 ? 0f : cuts[piece - 1].s;
        public float High(int piece) => piece == cuts.Count ? length : cuts[piece].s;
        public int PieceAt(float s)
        {
            int i = 0;
            while (i < cuts.Count && s > cuts[i].s) i++;
            return i;
        }

        /// <summary>Normal of a side (0 u, 1 v, 2 -u, 3 -v) and the way across it.</summary>
        public Vector2 Normal(int f) => f == 0 ? new Vector2(1f, 0f) : f == 1 ? new Vector2(0f, 1f) : f == 2 ? new Vector2(-1f, 0f) : new Vector2(0f, -1f);
        public static Vector2 Across(Vector2 n) => new Vector2(-n.y, n.x);
        public float HalfAcross(int f) => round ? hu * Mathf.PI * 0.25f : (f & 1) == 0 ? hv : hu;
        public float HalfThick(int f) => (f & 1) == 0 ? hu : hv;

        /// <summary>A place on the side: across it from its middle (metres) to the plane of the section.</summary>
        public Vector2 OnFace(int f, float across)
        {
            Vector2 n = Normal(f);
            if (!round) return n * HalfThick(f) + Across(n) * across;
            float w = across / hu, c = Mathf.Cos(w), k = Mathf.Sin(w);
            return (n * c + Across(n) * k) * hu;
        }

        // ------------------------------------------------------------------------------------------------ what happens to it

        /// <summary>Leaves a hole or a dent on one side. Two rounds within a finger's breadth tear one bigger hole.</summary>
        public void AddHole(float s, int f, float across, float radius, float depth, bool exit, bool through, bool pock, uint seed)
        {
            foreach (var c in cuts) if (Mathf.Abs(c.s - s) < 0.055f) return;
            if (s < Hand + 0.004f || s > length - Hand - 0.004f) return;
            if (wounds.Count >= MostWounds && pock) return;
            Wound at = null;
            float best = 2f * Hand + 0.003f;
            foreach (var w in wounds) { float d = Mathf.Abs(w.s - s); if (d < best) { best = d; at = w; } }
            if (at == null)
            {
                if (wounds.Count >= MostWounds) wounds.RemoveAt(0);
                wounds.Add(at = new Wound { s = s, pock = pock });
            }
            else if (pock) return;
            float half = HalfAcross(f);
            ref var h = ref at.face[f];
            if (h.on)
            {
                // the metal between the two holes is torn out: the hole grows toward the new one
                float far = Mathf.Sqrt((h.across - across) * (h.across - across) + (at.s + h.ds - s) * (at.s + h.ds - s));
                float grow = Mathf.Min(0.0028f, 0.25f * far + 0.0008f);
                h.radius = Mathf.Min(h.radius + grow, Mathf.Min(Hand * 0.6f, half * 0.5f));
                h.across = Mathf.Lerp(h.across, across, 0.4f);
                h.ds = Mathf.Lerp(h.ds, s - at.s, 0.4f);
                h.depth = Mathf.Min(h.depth + depth * 0.45f, half * 0.6f);
                h.through |= through;
                h.seed = Mix(h.seed, seed);
            }
            else h = new Hole { on = true, exit = exit, through = through, across = across, ds = s - at.s, radius = radius, depth = depth, seed = seed };
            h.radius = Mathf.Min(h.radius, half * 0.5f);
            h.bare = Mathf.Min(h.radius * (h.through ? 1.95f : 1.7f) + 0.0008f, Mathf.Min(Hand * 0.93f, half * 0.9f));
            h.across = Mathf.Clamp(h.across, -(half * 0.96f - h.bare), half * 0.96f - h.bare);
            h.ds = Mathf.Clamp(h.ds, -(Hand * 0.97f - h.bare), Hand * 0.97f - h.bare);
            version++;
        }

        /// <summary>The bar gives way here. Returns true when it is through.</summary>
        public bool AddKnock(float s, Vector3 push, float damage, out Vector3 way)
        {
            way = push;
            if (fixedBar) return false;
            version++;
            int at = -1;
            float best = 0.08f;
            for (int i = 0; i < knocks.Count; i++)
            {
                float d = Mathf.Abs(knocks[i].s - s);
                if (d < best && PieceAt(knocks[i].s) == PieceAt(s)) { best = d; at = i; }
            }
            if (at < 0) { knocks.Add(new Knock { s = s, push = push, damage = damage }); way = push; return damage >= 0.999f; }
            var k = knocks[at];
            float share = Mathf.InverseLerp(0.08f, 0.045f, best);       // two hands' breadth apart the holes do not help each other
            k.push += push * (1f + 1.4f * k.damage);
            k.push = Vector3.ClampMagnitude(k.push, 0.055f);
            k.s = Mathf.Lerp(k.s, s, 0.35f);
            k.damage += damage * Mathf.Lerp(0.35f, 1f, share);
            way = k.push;
            knocks[at] = k;
            return k.damage >= 0.999f;
        }

        /// <summary>Cuts the bar as near to this place as it can be cut: not through a post and not next to an earlier cut.</summary>
        public bool TryCut(float s, Vector3 way, uint seed, float curl)
        {
            if (fixedBar) return false;
            foreach (var j in joints)
                if (Mathf.Abs(j.s - s) < 0.05f) s = j.s + (s >= j.s && j.s < length - 0.1f || j.s < 0.1f ? 0.05f : -0.05f);
            if (heldLow && s < 0.07f) s = 0.07f;
            if (heldHigh && s > length - 0.07f) s = length - 0.07f;
            if (s < 0.045f || s > length - 0.045f) return false;
            foreach (var c in cuts) if (Mathf.Abs(c.s - s) < 0.1f) return false;
            int i = PieceAt(s);
            if (gone[i]) return false;
            way -= dir * Vector3.Dot(way, dir);
            way = way.sqrMagnitude > 1e-10f ? Unit(way) : u;
            cuts.Insert(i, new Cut { s = s, way = way, seed = seed, curlLow = curl * Mathf.Lerp(0.62f, 1.3f, Hash(seed, 1)), curlHigh = curl * Mathf.Lerp(0.62f, 1.3f, Hash(seed, 2)) });
            gone.Insert(i, false);
            for (int k = wounds.Count - 1; k >= 0; k--) if (Mathf.Abs(wounds[k].s - s) < 0.055f) wounds.RemoveAt(k);
            for (int k = knocks.Count - 1; k >= 0; k--) if (Mathf.Abs(knocks[k].s - s) < 0.09f) knocks.RemoveAt(k);
            version++;
            return true;
        }

        /// <summary>A round or a blast at a torn end turns it further. Returns false when no torn end is near.</summary>
        public bool TurnEnd(float s, Vector3 push)
        {
            for (int i = 0; i < cuts.Count; i++)
            {
                if (Mathf.Abs(cuts[i].s - s) > 0.09f) continue;
                var c = cuts[i];
                float more = Mathf.Min(0.12f, push.magnitude * 14f);
                if (s < c.s) c.curlLow = Mathf.Min(0.95f, c.curlLow + more); else c.curlHigh = Mathf.Min(0.95f, c.curlHigh + more);
                if (push.sqrMagnitude > 1e-10f) c.way = Unit(Vector3.Lerp(c.way, Unit(push), 0.25f));
                c.way = Unit(c.way - dir * Vector3.Dot(c.way, dir));
                cuts[i] = c;
                version++;
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------------------------------------------ the line it is bent along

        private static readonly List<float> s_holds = new List<float>(16);
        private static Vector3[] s_table = new Vector3[256];

        /// <summary>The places of a piece that something holds, from low to high.</summary>
        private void Holds(int piece, LR2BentBar[] all)
        {
            s_holds.Clear();
            float lo = Low(piece), hi = High(piece);
            if (gone[piece]) return;
            if (heldLow && piece == 0) s_holds.Add(0f);
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (var j in joints)
                {
                    if (j.s < lo || j.s > hi) continue;
                    var other = all[j.bar];
                    int p = other.PieceAt(j.other);
                    if (other.gone[p]) continue;
                    if (pass == 0 && !post && !other.Bears(p, this, all)) continue;
                    s_holds.Add(j.s);
                }
                if (s_holds.Count > 0 || post) break;       // hangs only on parts that hang on it: they all count
            }
            if (heldHigh && piece == cuts.Count) s_holds.Add(length);
            s_holds.Sort();
        }

        /// <summary>This piece of a post can carry a rail: it stands in the floor, or another rail holds it.</summary>
        private bool Bears(int piece, LR2BentBar but, LR2BentBar[] all)
        {
            if (heldLow && piece == 0 || heldHigh && piece == cuts.Count) return true;
            float lo = Low(piece), hi = High(piece);
            foreach (var j in joints)
                if (j.s >= lo && j.s <= hi && all[j.bar] != but && !all[j.bar].gone[all[j.bar].PieceAt(j.other)]) return true;
            return false;
        }

        /// <summary>Vector3.normalized gives zero for anything shorter than 0.00001, and the cells of a wound are smaller than that.</summary>
        public static Vector3 Unit(Vector3 v)
        {
            float l = (float)System.Math.Sqrt((double)v.x * v.x + (double)v.y * v.y + (double)v.z * v.z);
            return l > 1e-20f ? v / l : Vector3.zero;
        }

        private static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        /// <summary>
        /// Where the middle of the bar runs. <paramref name="s"/> are places on this piece from low to high.
        /// <paramref name="settle"/>: how far a piece with one hold has sunk (0 to 1).
        /// </summary>
        public void Line(int piece, List<float> s, Vector3[] p, LR2BentBar[] all, float settle = 1f)
        {
            Holds(piece, all);
            float lo = Low(piece), hi = High(piece);
            bool loose = s_holds.Count == 0;
            if (loose) s_holds.Add((lo + hi) * 0.5f);
            int n = s.Count;
            float first = s_holds[0], last = s_holds[s_holds.Count - 1];
            for (int i = 0; i < n; i++)
            {
                float at = s[i];
                p[i] = Rest(at);
                if (at < first || at > last) continue;
                float h0 = first, h1 = last;
                for (int k = 0; k + 1 < s_holds.Count; k++) if (at >= s_holds[k] && at <= s_holds[k + 1]) { h0 = s_holds[k]; h1 = s_holds[k + 1]; }
                Vector3 off = Vector3.zero;
                foreach (var kn in knocks)
                {
                    if (kn.s <= h0 || kn.s >= h1) continue;
                    float x = at - kn.s, room = x < 0f ? kn.s - h0 : h1 - kn.s;
                    float ax = Mathf.Sqrt(x * x + 0.0001f) - 0.01f, rest = Mathf.Clamp01(1f - ax / Mathf.Max(0.02f, room));
                    float bow = rest * Mathf.Sqrt(rest), near = Mathf.Exp(-ax / 0.055f) * rest;
                    off += kn.push * ((0.62f * bow + 0.38f * near) * Mathf.Clamp01(room / 0.18f + 0.25f));
                }
                p[i] = Rest(at) + off;
            }
            float all2 = hi - lo;
            bool one = !loose && s_holds.Count == 1;
            Sinks |= !fixedBar && !loose && (post ? piece > 0 : one);
            if (first > lo + 1e-4f) FreeEnd(piece, s, p, first, lo, loose, one, all2, settle);
            if (last < hi - 1e-4f) FreeEnd(piece, s, p, last, hi, loose, one, all2, settle);
            if (field == null || fixedBar) return;
            if (post && !(heldLow && piece == 0) && !loose)
            {
                // the upper part of a broken post hangs on its rail and goes where that goes
                foreach (var j in joints)
                {
                    if (j.s < lo || j.s > hi || all[j.bar].gone[all[j.bar].PieceAt(j.other)]) continue;
                    Vector3 off = all[j.bar].Moved(j.other, all) * settle;
                    for (int i = 0; i < n; i++) p[i] += off;
                    return;
                }
            }
            for (int i = 0; i < n; i++) p[i] += field.Push(Rest(s[i]), post ? s[i] / length : up, post ? length : 1.05f * up);
        }

        /// <summary>From the last hold to a free end: every bend turns what comes after it, the length stays.</summary>
        private void FreeEnd(int piece, List<float> s, Vector3[] p, float hold, float end, bool loose, bool one, float whole, float settle)
        {
            float sign = end > hold ? 1f : -1f, far = Mathf.Abs(end - hold);
            bool torn = sign > 0f ? piece < cuts.Count : piece > 0;
            Cut c = torn ? cuts[sign > 0f ? piece : piece - 1] : default;
            float curl = torn ? Mathf.Tan(Mathf.Min(1.0f, sign > 0f ? c.curlLow : c.curlHigh)) : 0f;
            float over = Mathf.Min(0.1f + hu, far * 0.8f);
            Vector3 down = Vector3.down - dir * Vector3.Dot(Vector3.down, dir);
            // the hold gives a little, more under a long arm; with a second hold behind it hardly at all
            float sag = post || loose ? 0f : one ? Mathf.Min(0.4f, 0.16f * far + 0.13f * Mathf.Max(0f, far - 0.5f * whole) * 2f) * settle : 0.012f * far;
            int steps = Mathf.Clamp(Mathf.CeilToInt(far / 0.006f), 8, 400);
            if (s_table.Length < steps + 1) s_table = new Vector3[steps + 1];
            float dx = far / steps;
            Vector3 at = Rest(hold);
            s_table[0] = at;
            for (int i = 0; i < steps; i++)
            {
                float x = (i + 0.5f) * dx;
                Vector3 turn = Vector3.zero;
                float held = loose ? 0f : Smooth(x / 0.09f);
                if (torn) turn += c.way * (curl * Smooth((x - far + over) / over) + 0.05f * held);
                turn += down * (sag * held);
                foreach (var k in knocks)
                {
                    float d = (k.s - hold) * sign;
                    if (d <= 0f || d >= far) continue;
                    turn += k.push * (6f * Smooth((x - d + 0.03f) / 0.06f));
                }
                at += (dir * sign + turn).normalized * dx;
                s_table[i + 1] = at;
            }
            for (int i = 0; i < s.Count; i++)
            {
                float x = (s[i] - hold) * sign;
                if (x <= 0f) continue;
                float f = Mathf.Min(x / dx, steps - 0.0001f);
                int k = (int)f;
                p[i] = Vector3.LerpUnclamped(s_table[k], s_table[k + 1], f - k);
            }
        }

        /// <summary>How far this place of the bar is from where it was built.</summary>
        private Vector3 Moved(float s, LR2BentBar[] all)
        {
            if (!Touched) return Vector3.zero;
            if (nodes.Count == 0) Trace(all);
            for (int i = 0; i + 1 < nodes.Count; i++)
                if (nodes[i].piece == nodes[i + 1].piece && s >= nodes[i].s && s <= nodes[i + 1].s)
                    return Vector3.Lerp(nodes[i].p, nodes[i + 1].p, Mathf.InverseLerp(nodes[i].s, nodes[i + 1].s, s)) - Rest(s);
            return Vector3.zero;
        }

        // a hanging post asks for the line of its rail while its own is being made, so there are two sets
        private static readonly List<float>[] s_ats = { new List<float>(64), new List<float>(64), new List<float>(64) };
        private static readonly Vector3[][] s_ps = { new Vector3[64], new Vector3[64], new Vector3[64] };
        private static int s_deep;

        /// <summary>The line in steps of a hand's breadth, for the next rounds.</summary>
        public void Trace(LR2BentBar[] all)
        {
            nodes.Clear();
            Sinks = false;
            int deep = Mathf.Min(s_deep, 2);
            s_deep = deep + 1;
            try { Trace(all, s_ats[deep], ref s_ps[deep]); }
            finally { s_deep = deep; }
        }

        private void Trace(LR2BentBar[] all, List<float> s_at, ref Vector3[] s_p)
        {
            for (int piece = 0; piece <= cuts.Count; piece++)
            {
                if (gone[piece]) continue;
                float lo = Low(piece), hi = High(piece);
                s_at.Clear();
                int n = Mathf.Max(1, Mathf.CeilToInt((hi - lo) / 0.12f));
                for (int i = 0; i <= n; i++) s_at.Add(Mathf.Lerp(lo, hi, i / (float)n));
                foreach (var k in knocks) if (k.s > lo + 0.01f && k.s < hi - 0.01f) s_at.Add(k.s);
                if (hi < length && hi - lo > 0.1f) { s_at.Add(hi - 0.04f); s_at.Add(hi - 0.08f); }
                if (lo > 0f && hi - lo > 0.1f) { s_at.Add(lo + 0.04f); s_at.Add(lo + 0.08f); }
                s_at.Sort();
                if (s_p.Length < s_at.Count) s_p = new Vector3[s_at.Count * 2];
                Line(piece, s_at, s_p, all);
                for (int i = 0; i < s_at.Count; i++) nodes.Add(new Node { p = s_p[i], s = s_at[i], piece = piece });
            }
        }

        // ------------------------------------------------------------------------------------------------ numbers that look random and are not

        public static uint Mix(uint a, uint b)
        {
            uint h = a * 0x9E3779B1u ^ (b + 0x7F4A7C15u);
            h ^= h >> 15; h *= 0x85EBCA77u; h ^= h >> 13; h *= 0xC2B2AE3Du; h ^= h >> 16;
            return h;
        }
        public static float Hash(uint seed, uint k) => (Mix(seed, k * 2654435761u) & 0xFFFFFF) / 16777216f;
    }

    /// <summary>One railing: the bars that hold each other, and the blasts that pushed it.</summary>
    internal sealed class LR2BentGroup
    {
        public struct Blast { public Vector3 at; public float power, side; }
        /// <summary>Level and at right angles to the railing: the way it is weak.</summary>
        public Vector3 normal;
        public readonly List<Blast> blasts = new List<Blast>();

        public const float Reach = 4.2f;

        /// <summary>
        /// Where a blast put this point: away from it, over the railing's weak way, less with the distance and nothing at the floor. The
        /// same for all bars that meet at a point, so the railing stays together. Turning on its foot it also comes down a little.
        /// </summary>
        public Vector3 Push(Vector3 p, float up, float height)
        {
            float sum = 0f;
            foreach (var b in blasts)
            {
                float d = Vector3.Distance(p, b.at);
                if (d >= Reach) continue;
                sum += b.side * b.power * 1.1f * Mathf.Exp(-0.5f * d) * (1f - d / Reach);     // a grenade: 0.20 m at 2 m (0.14 before 12-23)
            }
            sum = 0.62f * (float)System.Math.Tanh(sum / 0.62f) * up;
            return normal * sum + Vector3.down * (0.5f * sum * sum / Mathf.Max(0.3f, height));
        }
    }
}
