using System.Collections.Generic;
using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// All railings of a map and what the rounds and blasts of a match do to them. Its only input are the numbers that the match log also
    /// has: where a round started and ended, its weapon, where a blast was. The same numbers in the same order give the same railings, so
    /// a replay fires the logged shots again. Nothing here asks the scene, the physics or a random number.
    /// </summary>
    internal sealed class LR2BentYard
    {
        internal struct Hit { public int bar; public float s, size; public Vector3 point, normal, way; public bool broke; }
        internal struct Loose { public int bar; public float lo, hi; public Vector3 way; public float speed; }
        /// <summary>A wall, a deck, a big box: what lies behind it does not feel a blast.</summary>
        internal struct Shield { public Vector3 centre, x, y, z, half; }

        /// <summary>What a round of a gun does to a tube of 50 mm. <see cref="damage"/>: 1 is through.</summary>
        private struct Round { public float damage, push, radius, depth, speed; public bool through; }

        public LR2BentBar[] bars = new LR2BentBar[0];
        public readonly List<LR2BentGroup> groups = new List<LR2BentGroup>();
        public readonly List<Shield> shields = new List<Shield>();
        /// <summary>What the last call did.</summary>
        public readonly List<Hit> hits = new List<Hit>();
        public readonly List<Loose> loose = new List<Loose>();

        /// <summary>
        /// Rounds to a break in one place: 5.45 six, 5.56 five, 7.62 three, on thin tubes of 40 mm and less one or two fewer; a pistol's
        /// round only dents. The speeds are those of the weapon files (BulletPath), for the few millimetres a round falls on its way.
        /// </summary>
        private static Round RoundOf(string gun)
        {
            switch (gun)
            {
                case "FAL": return new Round { damage = 0.34f, push = 0.0085f, radius = 0.0043f, depth = 0.0062f, speed = 560f, through = true };
                case "SVD": return new Round { damage = 0.36f, push = 0.009f, radius = 0.0043f, depth = 0.0062f, speed = 640f, through = true };
                case "MK18": return new Round { damage = 0.2f, push = 0.0055f, radius = 0.0034f, depth = 0.005f, speed = 480f, through = true };
                case "AK-12": return new Round { damage = 0.17f, push = 0.005f, radius = 0.0033f, depth = 0.005f, speed = 530f, through = true };
                case "AK-74N": return new Round { damage = 0.17f, push = 0.005f, radius = 0.0033f, depth = 0.005f, speed = 540f, through = true };
                case "MK23": return new Round { damage = 0.08f, push = 0.003f, radius = 0.0055f, depth = 0.0075f, speed = 270f, through = false };
                default: return new Round { damage = 0.2f, push = 0.0055f, radius = 0.0035f, depth = 0.005f, speed = 520f, through = true };
            }
        }

        /// <summary>Which bars meet, which railing they belong to, what stands on the floor. Once, after all bars are listed.</summary>
        public void Join()
        {
            for (int i = 0; i < bars.Length; i++)
            {
                if (!bars[i].post || bars[i].fixedBar) continue;
                for (int k = 0; k < bars.Length; k++)
                {
                    var r = bars[k];
                    if (r.post || r.fixedBar) continue;
                    if (!Meet(bars[i], r, out float si, out float sk)) continue;
                    bars[i].joints.Add(new LR2BentBar.Joint { s = si, bar = k, other = sk });
                    r.joints.Add(new LR2BentBar.Joint { s = sk, bar = i, other = si });
                }
            }
            foreach (var b in bars)
            {
                b.joints.Sort((x, y) => x.s != y.s ? x.s.CompareTo(y.s) : x.bar.CompareTo(y.bar));
                if (b.post) { b.heldLow = true; b.heldHigh = b.fixedBar; continue; }
                if (b.joints.Count > 0)
                {
                    float up = 0f;
                    foreach (var j in b.joints) up += j.other / bars[j.bar].length;
                    b.up = Mathf.Clamp01(up / b.joints.Count);
                }
                // an end that no post carries is in a wall
                b.heldLow = b.joints.Count == 0 || b.joints[0].s > 0.6f;
                b.heldHigh = b.joints.Count == 0 || b.length - b.joints[b.joints.Count - 1].s > 0.6f;
            }
            var open = new Stack<int>();
            for (int i = 0; i < bars.Length; i++)
            {
                if (bars[i].group >= 0) continue;
                int g = groups.Count;
                var group = new LR2BentGroup();
                groups.Add(group);
                Vector3 along = Vector3.zero;
                float longest = 0f;
                bars[i].group = g;
                open.Push(i);
                while (open.Count > 0)
                {
                    var b = bars[open.Pop()];
                    b.field = group;
                    if (!b.post && b.length > longest) { longest = b.length; along = b.dir; }
                    foreach (var j in b.joints) if (bars[j.bar].group < 0) { bars[j.bar].group = g; open.Push(j.bar); }
                }
                along.y = 0f;
                group.normal = along.sqrMagnitude > 1e-4f ? Vector3.Cross(Vector3.up, along).normalized : Vector3.zero;
            }
        }

        private static bool Meet(LR2BentBar p, LR2BentBar r, out float sp, out float sr)
        {
            Vector3 w = p.a - r.a;
            float b = Vector3.Dot(p.dir, r.dir), d = Vector3.Dot(p.dir, w), e = Vector3.Dot(r.dir, w), k = 1f - b * b;
            sp = sr = 0f;
            if (k < 0.05f) return false;
            sp = Mathf.Clamp((b * e - d) / k, 0f, p.length);
            sr = Mathf.Clamp(e + b * sp, 0f, r.length);
            sp = Mathf.Clamp(Vector3.Dot(r.a + r.dir * sr - p.a, p.dir), 0f, p.length);
            return ((p.a + p.dir * sp) - (r.a + r.dir * sr)).magnitude < Mathf.Max(p.hu, p.hv) + 0.015f && sp > 0.1f;
        }

        public void Reset()
        {
            foreach (var b in bars) if (b.Touched) b.Reset();
            foreach (var g in groups) g.blasts.Clear();
            hits.Clear();
            loose.Clear();
        }

        // ------------------------------------------------------------------------------------------------ a round

        private struct Met { public int bar, side, exit; public float t, tOut, s, across, sOut, acrossOut; public Vector3 normal; }
        private readonly List<Met> _met = new List<Met>();

        /// <summary>The line passes a bar so closely that it is worth a look.</summary>
        public bool Near(Vector3 from, Vector3 to)
        {
            Vector3 way = to - from;
            float length = way.magnitude;
            if (length < 0.05f) return false;
            way /= length;
            for (int i = 0; i < bars.Length; i++) if (Close(bars[i], from, way, length + 0.05f, 0.03f, out _)) return true;
            return false;
        }

        private static bool Close(LR2BentBar b, Vector3 from, Vector3 way, float reach, float more, out float t)
        {
            // the nearest places of the two lines
            Vector3 w = from - b.a;
            float m = Vector3.Dot(way, b.dir), k = 1f - m * m, d = Vector3.Dot(way, w), e = Vector3.Dot(b.dir, w);
            t = k > 1e-4f ? Mathf.Clamp((m * e - d) / k, 0f, reach) : 0f;
            float s = Mathf.Clamp(e + m * t, 0f, b.length);
            t = Mathf.Clamp(Vector3.Dot(b.Rest(s) - from, way), 0f, reach);
            float wide = 0.05f + more + b.hu + b.hv + (b.Touched ? 0.6f : 0f);
            return (from + way * t - b.Rest(s)).sqrMagnitude <= wide * wide;
        }

        /// <summary>A round from its start to where it ended. <paramref name="drop"/>: it falls on its way (BulletPath).</summary>
        public void Shoot(Vector3 from, Vector3 to, string gun, bool suppressed, bool drop, uint count)
        {
            hits.Clear();
            loose.Clear();
            Vector3 way = to - from;
            float length = way.magnitude;
            if (length < 0.05f) return;
            way /= length;
            var round = RoundOf(gun);
            float speed = !drop ? 0f : suppressed && round.speed > 343f ? round.speed * 0.82f : round.speed;
            float reach = length + 0.03f;      // one that stays in a bar ends on its skin
            _met.Clear();
            for (int i = 0; i < bars.Length; i++)
            {
                var b = bars[i];
                if (!Close(b, from, way, reach, 0f, out float t)) continue;
                Vector3 start = from + Vector3.up * Bow(t, length, speed);
                if (Through(i, start, way, reach, out var met)) _met.Add(met);
            }
            _met.Sort((x, y) => x.t != y.t ? x.t.CompareTo(y.t) : x.bar.CompareTo(y.bar));
            foreach (var met in _met) Strike(met, from, way, round, length, speed, count);
        }

        /// <summary>How far the path lies over the straight line between its two ends (BulletPath.Bow, which only needs the speed).</summary>
        private static float Bow(float x, float end, float speed)
        {
            if (speed <= 0f || end < 1f) return 0f;
            float Fall(float d) { float t = d / speed * (1f + d * LR2.Core.LR2World.AirDensity / 840f); return 0.5f * LR2.Core.LR2World.Gravity * t * t; }
            return Fall(end) * (x / end) - Fall(x);
        }

        /// <summary>The first way of the line through the bar as it is now.</summary>
        private bool Through(int index, Vector3 from, Vector3 way, float reach, out Met met)
        {
            met = default;
            var b = bars[index];
            if (!b.Touched) return Slab(index, from, way, reach, b.a, b.dir, b.u, b.v, 0f, b.length, ref met);
            if (b.nodes.Count == 0) b.Trace(bars);
            bool any = false;
            for (int i = 0; i + 1 < b.nodes.Count; i++)
            {
                var p = b.nodes[i];
                var q = b.nodes[i + 1];
                if (p.piece != q.piece) continue;
                Vector3 d = q.p - p.p;
                float l = d.magnitude;
                if (l < 1e-5f) continue;
                d /= l;
                Vector3 u = (b.u - d * Vector3.Dot(b.u, d)).normalized, v = Vector3.Cross(d, u);
                Met one = default;
                if (!Slab(index, from, way, reach, p.p, d, u, v, p.s, q.s, ref one)) continue;
                if (!any || one.t < met.t) { met = one; any = true; }
            }
            return any;
        }

        private bool Slab(int index, Vector3 from, Vector3 way, float reach, Vector3 a, Vector3 dir, Vector3 u, Vector3 v, float s0, float s1, ref Met met)
        {
            var b = bars[index];
            Vector3 w = from - a;
            float ou = Vector3.Dot(w, u), ov = Vector3.Dot(w, v), os = Vector3.Dot(w, dir);
            float du = Vector3.Dot(way, u), dv = Vector3.Dot(way, v), ds = Vector3.Dot(way, dir);
            float t0, t1;
            if (b.round)
            {
                float k = du * du + dv * dv, h = ou * du + ov * dv, c = ou * ou + ov * ov - b.hu * b.hu, disc = h * h - k * c;
                if (k < 1e-6f || disc <= 0f) return false;
                disc = Mathf.Sqrt(disc);
                t0 = (-h - disc) / k; t1 = (-h + disc) / k;
            }
            else
            {
                t0 = float.MinValue; t1 = float.MaxValue;
                if (!Clip(ou, du, b.hu, ref t0, ref t1) || !Clip(ov, dv, b.hv, ref t0, ref t1)) return false;
            }
            if (t0 <= 0.01f || t0 > reach || t1 <= t0) return false;
            float at = os + ds * t0;
            if (at < -0.0005f || at > s1 - s0 + 0.0005f) return false;
            met.bar = index;
            met.t = t0;
            met.tOut = t1;
            met.s = s0 + at;
            met.sOut = s0 + os + ds * t1;
            Side(b, ou + du * t0, ov + dv * t0, out met.side, out met.across);
            Side(b, ou + du * t1, ov + dv * t1, out met.exit, out met.acrossOut);
            Vector2 n = b.Normal(met.side);
            met.normal = u * n.x + v * n.y;
            if (b.round) { Vector2 r = b.OnFace(met.side, met.across) / b.hu; met.normal = u * r.x + v * r.y; }
            return true;
        }

        private static bool Clip(float o, float d, float h, ref float t0, ref float t1)
        {
            if (Mathf.Abs(d) < 1e-7f) return Mathf.Abs(o) < h;
            float a = (-h - o) / d, b = (h - o) / d;
            if (a > b) (a, b) = (b, a);
            t0 = Mathf.Max(t0, a);
            t1 = Mathf.Min(t1, b);
            return t0 < t1;
        }

        /// <summary>The side of the bar a point of its skin is on, and how far across it.</summary>
        private static void Side(LR2BentBar b, float x, float y, out int side, out float across)
        {
            float fx = x / b.hu, fy = y / b.hv;
            side = Mathf.Abs(fx) >= Mathf.Abs(fy) ? fx >= 0f ? 0 : 2 : fy >= 0f ? 1 : 3;
            Vector2 n = b.Normal(side), l = LR2BentBar.Across(n);
            across = x * l.x + y * l.y;
            if (b.round) across = Mathf.Atan2(across, x * n.x + y * n.y) * b.hu;
        }

        private void Strike(in Met met, Vector3 from, Vector3 way, in Round round, float length, float speed, uint count)
        {
            var b = bars[met.bar];
            uint seed = LR2BentBar.Mix((uint)met.bar * 7919u + 13u, count);
            float size = Mathf.Max(b.hu, b.hv) * 2f;
            Vector3 push = way - b.dir * Vector3.Dot(way, b.dir);
            float square = push.magnitude;
            var hit = new Hit { bar = met.bar, s = met.s, size = size, point = from + way * met.t + Vector3.up * Bow(met.t, length, speed), normal = met.normal, way = way };
            float radius = round.radius * Mathf.Lerp(0.95f, 1.12f, LR2BentBar.Hash(seed, 3));
            b.AddHole(met.s, met.side, met.across, radius, round.depth, false, round.through, false, seed);
            // out on the other side a little lower on the bar and bigger, its lips turned outward
            if (round.through && met.exit != met.side)
                b.AddHole(met.sOut, met.exit, met.acrossOut, radius * 1.25f, 0.0022f, true, true, false, LR2BentBar.Mix(seed, 5));
            if (!b.fixedBar)
            {
                float weak = Mathf.Max(0.8f, size / 0.05f);
                Vector3 give = push * (round.push * Mathf.Lerp(0.85f, 1.15f, LR2BentBar.Hash(seed, 4)));
                if (!b.TurnEnd(met.s, give) && b.AddKnock(met.s, give, round.damage * Mathf.Lerp(0.6f, 1f, square) / weak, out Vector3 bent))
                    hit.broke = Break(met.bar, met.s, bent, seed, 1.6f);
            }
            b.nodes.Clear();
            // the upper part of a broken post hangs on its rail and goes with it
            foreach (var j in b.joints)
            {
                var o = bars[j.bar];
                if (o.cuts.Count == 0) continue;
                o.nodes.Clear();
                o.version++;
            }
            hits.Add(hit);
        }

        private bool Break(int bar, float s, Vector3 way, uint seed, float speed)
        {
            if (!bars[bar].TryCut(s, way, seed, speed > 2f ? 0.72f : 0.48f)) return false;
            bars[bar].nodes.Clear();
            LetGo(bars[bar].group, way, speed);
            return true;
        }

        // ------------------------------------------------------------------------------------------------ what still holds

        private readonly HashSet<long> _held = new HashSet<long>();
        private readonly Stack<long> _next = new Stack<long>();

        /// <summary>From the floor and the walls along bars and joints; a piece that is not reached falls.</summary>
        private void LetGo(int group, Vector3 way, float speed)
        {
            _held.Clear();
            _next.Clear();
            void Reach(int bar, int piece)
            {
                long key = ((long)bar << 20) | (uint)piece;
                if (!bars[bar].gone[piece] && _held.Add(key)) _next.Push(key);
            }
            for (int i = 0; i < bars.Length; i++)
            {
                if (bars[i].group != group) continue;
                if (bars[i].heldLow) Reach(i, 0);
                if (bars[i].heldHigh) Reach(i, bars[i].cuts.Count);
            }
            while (_next.Count > 0)
            {
                long key = _next.Pop();
                int bar = (int)(key >> 20), piece = (int)(key & 0xFFFFF);
                var b = bars[bar];
                float lo = b.Low(piece), hi = b.High(piece);
                foreach (var j in b.joints) if (j.s >= lo && j.s <= hi) Reach(j.bar, bars[j.bar].PieceAt(j.other));
            }
            for (int i = 0; i < bars.Length; i++)
            {
                var b = bars[i];
                if (b.group != group) continue;
                for (int p = 0; p <= b.cuts.Count; p++)
                {
                    if (b.gone[p] || _held.Contains(((long)i << 20) | (uint)p)) continue;
                    b.gone[p] = true;
                    loose.Add(new Loose { bar = i, lo = b.Low(p), hi = b.High(p), way = way.sqrMagnitude > 1e-10f ? way.normalized : Vector3.zero, speed = speed });
                }
                // a neighbour's hold may be gone: its line is another one now
                if (b.Touched || loose.Count > 0) { b.version++; b.nodes.Clear(); }
            }
        }

        // ------------------------------------------------------------------------------------------------ a blast

        /// <summary>A blast bends the railing away from it, tears what is next to it and leaves splinter marks. Power 1 is a hand grenade.</summary>
        public void Burst(Vector3 at, float power, uint count)
        {
            hits.Clear();
            loose.Clear();
            int known = bars.Length;
            var near = _near;
            near.Clear();
            for (int i = 0; i < known; i++)
            {
                var b = bars[i];
                float s = Mathf.Clamp(Vector3.Dot(at - b.a, b.dir), 0f, b.length);
                float d = Vector3.Distance(b.Rest(s), at);
                if (d < LR2BentGroup.Reach && !Shielded(at, b.Rest(s))) near.Add((i, s, d));
            }
            // first the railings as a whole
            for (int g = 0; g < groups.Count; g++)
            {
                float best = float.MaxValue;
                Vector3 place = Vector3.zero;
                foreach (var (i, s, d) in near)
                    if (bars[i].group == g && !bars[i].fixedBar && d < best) { best = d; place = bars[i].Rest(s); }
                if (best > 3.4f) continue;
                var group = groups[g];
                Vector3 away = place - at;
                away.y = 0f;
                if (group.normal == Vector3.zero) group.normal = away.sqrMagnitude > 1e-6f ? away.normalized : Vector3.right;
                float side = Vector3.Dot(group.normal, away);
                // a blast over or under it, or at its end, has less to push on
                float square = away.sqrMagnitude > 1e-6f ? Mathf.Abs(side) / away.magnitude : 0f;
                group.blasts.Add(new LR2BentGroup.Blast { at = at, power = power * Mathf.Lerp(0.35f, 1f, square), side = side >= 0f ? 1f : -1f });
                for (int i = 0; i < known; i++) if (bars[i].group == g && !bars[i].fixedBar) { bars[i].version++; bars[i].nodes.Clear(); }
            }
            foreach (var (i, s, d) in near)
            {
                var b = bars[i];
                uint seed = LR2BentBar.Mix((uint)i * 6151u + 7u, count);
                Vector3 way = b.Rest(s) - at;
                way -= b.dir * Vector3.Dot(way, b.dir);
                way = way.sqrMagnitude > 1e-8f ? way.normalized : b.u;
                Splinters(b, at, d, power, seed);
                b.nodes.Clear();
                if (b.fixedBar) continue;
                float tear = 0.75f * power * Mathf.Lerp(0.85f, 1.15f, LR2BentBar.Hash(seed, 9));
                if (d < tear)
                {
                    bool broke = Break(i, s, way, seed, 5f * power);
                    // right beside it a length is torn out
                    if (d < tear * 0.65f)
                    {
                        float half = Mathf.Lerp(0.16f, 0.3f, LR2BentBar.Hash(seed, 10));
                        broke |= Break(i, s + half, way, LR2BentBar.Mix(seed, 11), 5f * power);
                        broke |= Break(i, s - half, way, LR2BentBar.Mix(seed, 12), 5f * power);
                    }
                    if (broke) hits.Add(new Hit { bar = i, s = s, size = Mathf.Max(b.hu, b.hv) * 2f, point = b.Rest(s), normal = -way, way = way, broke = true });
                }
                else if (d < tear * 1.9f)
                {
                    float k = Mathf.InverseLerp(tear * 1.9f, tear, d);
                    if (b.AddKnock(s, way * (0.02f * k), 0.55f * k, out Vector3 bent) && Break(i, s, bent, seed, 4f * power))
                        hits.Add(new Hit { bar = i, s = s, size = Mathf.Max(b.hu, b.hv) * 2f, point = b.Rest(s), normal = -way, way = way, broke = true });
                }
            }
        }

        private readonly List<(int bar, float s, float d)> _near = new List<(int, float, float)>();

        private void Splinters(LR2BentBar b, Vector3 at, float d, float power, uint seed)
        {
            if (d > 3f) return;
            int n = Mathf.Min(5, Mathf.RoundToInt(power * 5f / (0.6f + d * d) + LR2BentBar.Hash(seed, 20)));
            for (int i = 0; i < n; i++)
            {
                uint one = LR2BentBar.Mix(seed, 30u + (uint)i);
                float s = Vector3.Dot(at - b.a, b.dir) + (LR2BentBar.Hash(one, 1) - 0.5f) * 2.4f * Mathf.Max(0.35f, d);
                if (s < 0.03f || s > b.length - 0.03f) continue;
                Vector3 to = at - b.Rest(s);
                Side(b, Vector3.Dot(to, b.u), Vector3.Dot(to, b.v), out int side, out _);
                float half = b.HalfAcross(side), r = Mathf.Lerp(0.0016f, 0.0032f, LR2BentBar.Hash(one, 2));
                b.AddHole(s, side, (LR2BentBar.Hash(one, 3) - 0.5f) * 1.4f * half, r, r * 0.8f, false, LR2BentBar.Hash(one, 4) > 0.45f, true, one);
            }
        }

        private bool Shielded(Vector3 from, Vector3 to)
        {
            Vector3 way = to - from;
            foreach (var w in shields)
            {
                Vector3 o = from - w.centre;
                float t0 = 0f, t1 = 0.93f;
                if (Clip(Vector3.Dot(o, w.x), Vector3.Dot(way, w.x), w.half.x, ref t0, ref t1)
                    && Clip(Vector3.Dot(o, w.y), Vector3.Dot(way, w.y), w.half.y, ref t0, ref t1)
                    && Clip(Vector3.Dot(o, w.z), Vector3.Dot(way, w.z), w.half.z, ref t0, ref t1) && t1 - t0 > 0.002f) return true;
            }
            return false;
        }
    }
}
