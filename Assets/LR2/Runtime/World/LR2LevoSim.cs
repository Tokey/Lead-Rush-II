using System;
using System.Collections.Generic;

namespace LR2.World
{
    /// <summary>
    /// 12-22: how a steel structure falls, worked out while the map loads. Rigid parts in one upright plane (x along the fall, y up),
    /// joined at the places where they give way: a joint holds until its plastic moment is reached and then turns against it, as a steel
    /// section that buckles does. Ropes only pull. The ground and the buildings are boxes; one with a limit breaks when a blow is harder.
    /// Position based, in small steps, in doubles and without any state from outside: the same input gives the same track on every
    /// machine. The game plays the track (<see cref="At"/>), so a replay and a jump inside it see the same fall.
    /// </summary>
    internal sealed class LR2LevoSim
    {
        public static double G => LR2.Core.LR2World.IsEarthDefault ? 9.81 : LR2.Core.LR2World.Gravity;
        public const int Rate = 60;              // poses kept per second
        private const int Sub = 24;              // steps for each of them
        private const double H = 1.0 / (Rate * Sub);

        public sealed class Body
        {
            public string name;
            public double x, y, a, vx, vy, w;                // middle of mass; a turns from x to y (counter clockwise)
            public double m = 1, inertia = 1;
            public double freeAt;                             // seconds: held where it is until then
            public readonly List<double> px = new List<double>(), py = new List<double>();       // points that touch things, own frame
            internal double ox, oy, oa;
            public int only = -1;                             // touches only this box (-1: all)
            public double firstTouch = -1, touchSpeed, touchX, touchY;      // the first hard blow
            internal double Wm(double t) => t < freeAt ? 0 : 1 / m;
            internal double Wi(double t) => t < freeAt ? 0 : 1 / inertia;
        }

        public sealed class Joint
        {
            public int a, b;                                  // a may be -1: the world
            public double ax, ay, bx, by, moment, lo = -9, hi = 9, off = 1e9;
            internal double rest;
            public bool gone;
            /// <summary>How far it has turned.</summary>
            public double turned;
        }

        public sealed class Rope { public int a, b; public double ax, ay, bx, by, length, off = 1e9; }

        public sealed class Box { public double x0, x1, y0, y1, limit = 1e18; public double brokenAt = -1; public string name; }

        public readonly List<Body> Bodies = new List<Body>();
        public readonly List<Joint> Joints = new List<Joint>();
        public readonly List<Rope> Ropes = new List<Rope>();
        public readonly List<Box> Boxes = new List<Box>();
        public double friction = 0.5;
        /// <summary>From here on the bent steel takes the last movement away.</summary>
        public double calm = 8.5;

        public int Frames { get; private set; }
        public float Seconds => Frames / (float)Rate;
        private float[] _track;                               // [frame * bodies * 3]
        /// <summary>When the last part comes to rest.</summary>
        public double RestAt { get; private set; }

        /// <summary>A bar from (x0, y0) to (x1, y1) and as thick as <paramref name="deep"/>, with points along both sides.</summary>
        public Body Bar(string name, double x0, double y0, double x1, double y1, double deep, double mass, double every = 0.5)
        {
            double l = Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
            var b = new Body { name = name, x = (x0 + x1) / 2, y = (y0 + y1) / 2, a = Math.Atan2(y1 - y0, x1 - x0), m = mass, inertia = mass * (l * l + deep * deep) / 12 };
            int n = Math.Max(1, (int)Math.Round(l / every));
            for (int i = 0; i <= n; i++)
                for (int s = -1; s <= 1; s += 2) { b.px.Add(-l / 2 + l * i / n); b.py.Add(s * deep / 2); }
            Bodies.Add(b);
            return b;
        }

        /// <summary>Adds a weight at a place of the world to a body: middle and inertia move with it. Its corners touch things too.</summary>
        public void Weight(Body b, double wx, double wy, double mass, double halfX, double halfY)
        {
            double c = Math.Cos(b.a), s = Math.Sin(b.a);
            double nx = (b.x * b.m + wx * mass) / (b.m + mass), ny = (b.y * b.m + wy * mass) / (b.m + mass);
            double i = b.inertia + b.m * ((b.x - nx) * (b.x - nx) + (b.y - ny) * (b.y - ny))
                     + mass * ((halfX * halfX + halfY * halfY) / 3 + (wx - nx) * (wx - nx) + (wy - ny) * (wy - ny));
            double dx = b.x - nx, dy = b.y - ny, lx = c * dx + s * dy, ly = -s * dx + c * dy;
            for (int k = 0; k < b.px.Count; k++) { b.px[k] += lx; b.py[k] += ly; }
            b.x = nx; b.y = ny; b.m += mass; b.inertia = i;
            for (int u = -1; u <= 1; u++)
                for (int v = -1; v <= 1; v++)
                {
                    double qx = wx + u * halfX - nx, qy = wy + v * halfY - ny;
                    b.px.Add(c * qx + s * qy); b.py.Add(-s * qx + c * qy);
                }
        }

        public static void Local(Body b, double wx, double wy, out double lx, out double ly)
        {
            double c = Math.Cos(b.a), s = Math.Sin(b.a);
            lx = c * (wx - b.x) + s * (wy - b.y);
            ly = -s * (wx - b.x) + c * (wy - b.y);
        }

        public Joint Pin(Body a, Body b, double wx, double wy, double moment, double lo = -9, double hi = 9)
        {
            var j = new Joint { a = a == null ? -1 : Bodies.IndexOf(a), b = Bodies.IndexOf(b), moment = moment, lo = lo, hi = hi };
            if (a == null) { j.ax = wx; j.ay = wy; } else Local(a, wx, wy, out j.ax, out j.ay);
            Local(b, wx, wy, out j.bx, out j.by);
            Joints.Add(j);
            return j;
        }

        public Rope Tie(Body a, Body b, double ax, double ay, double bx, double by, double off)
        {
            var r = new Rope { a = a == null ? -1 : Bodies.IndexOf(a), b = Bodies.IndexOf(b), off = off, length = Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by)) };
            if (a == null) { r.ax = ax; r.ay = ay; } else Local(a, ax, ay, out r.ax, out r.ay);
            Local(b, bx, by, out r.bx, out r.by);
            Ropes.Add(r);
            return r;
        }

        // ------------------------------------------------------------------------------------------------ the steps

        private struct Touch { public int body; public double rx, ry, nx, ny, push; }
        private readonly List<Touch> _touch = new List<Touch>(256);

        public void Run(double seconds)
        {
            int n = Bodies.Count;
            Frames = (int)Math.Round(seconds * Rate);
            _track = new float[(Frames + 1) * n * 3];
            foreach (var j in Joints) j.rest = Bodies[j.b].a - (j.a < 0 ? 0 : Bodies[j.a].a);
            double t = 0;
            for (int f = 0; f <= Frames; f++)
            {
                for (int k = 0; k < n; k++)
                {
                    var b = Bodies[k];
                    int o = (f * n + k) * 3;
                    _track[o] = (float)b.x; _track[o + 1] = (float)b.y; _track[o + 2] = (float)b.a;
                    if (b.vx * b.vx + b.vy * b.vy > 0.0025 || Math.Abs(b.w) > 0.02) RestAt = t;
                }
                if (f == Frames) break;
                for (int s = 0; s < Sub; s++) { Step(t); t += H; }
            }
        }

        private void Step(double t)
        {
            for (int k = 0; k < Bodies.Count; k++)
            {
                var b = Bodies[k];
                b.ox = b.x; b.oy = b.y; b.oa = b.a;
                if (t < b.freeAt) { b.vx = b.vy = b.w = 0; continue; }
                b.vy -= G * H;
                b.x += b.vx * H; b.y += b.vy * H; b.a += b.w * H;
            }
            _touch.Clear();
            for (int it = 0; it < 4; it++)
            {
                foreach (var j in Joints)
                {
                    if (t >= j.off) j.gone = true;
                    if (!j.gone) Hold(j, t);
                }
                foreach (var r in Ropes) if (t < r.off) Pull(r, t);
                if (it == 0) Contacts(t);
                else Again();
            }
            for (int k = 0; k < Bodies.Count; k++)
            {
                var b = Bodies[k];
                if (t < b.freeAt) continue;
                b.vx = (b.x - b.ox) / H; b.vy = (b.y - b.oy) / H; b.w = (b.a - b.oa) / H;
            }
            // the plastic moment: takes the turning away as far as it reaches
            foreach (var j in Joints)
            {
                if (j.gone) continue;
                var b = Bodies[j.b];
                double wa = j.a < 0 ? 0 : Bodies[j.a].w, ia = j.a < 0 ? 0 : Bodies[j.a].Wi(t), ib = b.Wi(t);
                if (ia + ib <= 0) continue;
                double l = -(b.w - wa) / (ia + ib), most = j.moment * H;
                l = Math.Max(-most, Math.Min(most, l));
                b.w += l * ib;
                if (j.a >= 0) Bodies[j.a].w -= l * ia;
                j.turned = b.a - (j.a < 0 ? 0 : Bodies[j.a].a) - j.rest;
            }
            // what lies on something: no bouncing, and rubbing
            for (int i = 0; i < _touch.Count; i++)
            {
                var c = _touch[i];
                if (c.push <= 0) continue;
                var b = Bodies[c.body];
                double vx = b.vx - b.w * c.ry, vy = b.vy + b.w * c.rx;
                double vn = vx * c.nx + vy * c.ny, tx = -c.ny, ty = c.nx, vt = vx * tx + vy * ty;
                double im = b.Wm(t), ii = b.Wi(t), rn = c.rx * c.ny - c.ry * c.nx, rt = c.rx * ty - c.ry * tx;
                if (vn > 0) Kick(b, c, c.nx, c.ny, -vn / (im + rn * rn * ii), im, ii);
                double l = -vt / (im + rt * rt * ii), most = friction * c.push / H;
                Kick(b, c, tx, ty, Math.Max(-most, Math.Min(most, l)), im, ii);
            }
            double slow = 1 - (t < calm ? 0.15 : 5) * H;
            foreach (var b in Bodies) { b.w *= slow; if (t >= calm) { b.vx *= slow; b.vy *= slow; } }
        }

        private static void Kick(Body b, in Touch c, double dx, double dy, double p, double im, double ii)
        {
            b.vx += dx * p * im; b.vy += dy * p * im;
            b.w += (c.rx * dy - c.ry * dx) * p * ii;
        }

        private void Move(int k, double rx, double ry, double dx, double dy, double p, double t)
        {
            if (k < 0) return;
            var b = Bodies[k];
            double im = b.Wm(t), ii = b.Wi(t);
            b.x += dx * p * im; b.y += dy * p * im;
            b.a += (rx * dy - ry * dx) * p * ii;
        }

        private void Arm(int k, double lx, double ly, out double rx, out double ry, out double wx, out double wy)
        {
            if (k < 0) { rx = ry = 0; wx = lx; wy = ly; return; }
            var b = Bodies[k];
            double c = Math.Cos(b.a), s = Math.Sin(b.a);
            rx = c * lx - s * ly; ry = s * lx + c * ly;
            wx = b.x + rx; wy = b.y + ry;
        }

        private double Ease(int k, double rx, double ry, double dx, double dy, double t)
        {
            if (k < 0) return 0;
            double r = rx * dy - ry * dx;
            return Bodies[k].Wm(t) + r * r * Bodies[k].Wi(t);
        }

        private void Hold(Joint j, double t)
        {
            // the turn it allows
            double wa = j.a < 0 ? 0 : Bodies[j.a].Wi(t), wb = Bodies[j.b].Wi(t);
            double turn = Bodies[j.b].a - (j.a < 0 ? 0 : Bodies[j.a].a) - j.rest, over = turn < j.lo ? turn - j.lo : turn > j.hi ? turn - j.hi : 0;
            if (over != 0 && wa + wb > 0)
            {
                Bodies[j.b].a -= over * wb / (wa + wb);
                if (j.a >= 0) Bodies[j.a].a += over * wa / (wa + wb);
            }
            Arm(j.a, j.ax, j.ay, out double r1x, out double r1y, out double ax, out double ay);
            Arm(j.b, j.bx, j.by, out double r2x, out double r2y, out double bx, out double by);
            double dx = bx - ax, dy = by - ay, d = Math.Sqrt(dx * dx + dy * dy);
            if (d < 1e-12) return;
            dx /= d; dy /= d;
            double w = Ease(j.a, r1x, r1y, dx, dy, t) + Ease(j.b, r2x, r2y, dx, dy, t);
            if (w <= 0) return;
            Move(j.a, r1x, r1y, dx, dy, d / w, t);
            Move(j.b, r2x, r2y, dx, dy, -d / w, t);
        }

        private void Pull(Rope r, double t)
        {
            Arm(r.a, r.ax, r.ay, out double r1x, out double r1y, out double ax, out double ay);
            Arm(r.b, r.bx, r.by, out double r2x, out double r2y, out double bx, out double by);
            double dx = bx - ax, dy = by - ay, d = Math.Sqrt(dx * dx + dy * dy);
            if (d <= r.length) return;
            dx /= d; dy /= d;
            double w = Ease(r.a, r1x, r1y, dx, dy, t) + Ease(r.b, r2x, r2y, dx, dy, t);
            if (w <= 0) return;
            Move(r.a, r1x, r1y, dx, dy, (d - r.length) / w, t);
            Move(r.b, r2x, r2y, dx, dy, -(d - r.length) / w, t);
        }

        private readonly List<double> _depth = new List<double>(256), _lx = new List<double>(256), _ly = new List<double>(256);
        private readonly List<int> _box = new List<int>(256);

        private void Contacts(double t)
        {
            _lx.Clear(); _ly.Clear(); _box.Clear();
            for (int k = 0; k < Bodies.Count; k++)
            {
                var b = Bodies[k];
                if (t < b.freeAt) continue;
                double c = Math.Cos(b.a), s = Math.Sin(b.a), oc = Math.Cos(b.oa), os = Math.Sin(b.oa);
                for (int i = 0; i < b.px.Count; i++)
                {
                    double rx = c * b.px[i] - s * b.py[i], ry = s * b.px[i] + c * b.py[i], x = b.x + rx, y = b.y + ry;
                    for (int q = 0; q < Boxes.Count; q++)
                    {
                        var e = Boxes[q];
                        if (e.brokenAt >= 0 || x <= e.x0 || x >= e.x1 || y >= e.y1 || y <= e.y0) continue;
                        if (b.only >= 0 && b.only != q) continue;
                        // out the way it came in: over the top if it was above before, else by the nearer side
                        double oy = b.oy + os * b.px[i] + oc * b.py[i];
                        double nx = 0, ny = 1;
                        if (oy < e.y1 - 0.05) { if (x - e.x0 < e.x1 - x) nx = -1; else nx = 1; ny = 0; if (Math.Min(x - e.x0, e.x1 - x) > e.y1 - y) { nx = 0; ny = 1; } }
                        double vx = b.vx - b.w * ry, vy = b.vy + b.w * rx, vn = -(vx * nx + vy * ny);
                        double r = rx * ny - ry * nx, w = b.Wm(t) + r * r * b.Wi(t), blow = vn / w;
                        if (vn > 1.5 && b.firstTouch < 0) { b.firstTouch = t; b.touchSpeed = vn; b.touchX = x; b.touchY = y; }
                        if (blow > e.limit)
                        {
                            e.brokenAt = t;
                            double keep = blow > 0 ? e.limit / blow : 1;       // what breaking it took
                            var hit = new Touch { rx = rx, ry = ry };
                            Kick(b, hit, nx, ny, blow * Math.Min(0.8, keep), b.Wm(t), b.Wi(t));
                            continue;
                        }
                        _touch.Add(new Touch { body = k, nx = nx, ny = ny });
                        _lx.Add(b.px[i]); _ly.Add(b.py[i]); _box.Add(q);
                    }
                }
            }
            Again();
        }

        private void Again()
        {
            for (int i = 0; i < _touch.Count; i++)
            {
                var c = _touch[i];
                var b = Bodies[c.body];
                var e = Boxes[_box[i]];
                double cs = Math.Cos(b.a), sn = Math.Sin(b.a);
                c.rx = cs * _lx[i] - sn * _ly[i]; c.ry = sn * _lx[i] + cs * _ly[i];
                double x = b.x + c.rx, y = b.y + c.ry, deep = c.ny > 0 ? e.y1 - y : c.nx > 0 ? e.x1 - x : x - e.x0;
                if (deep > 0)
                {
                    double r = c.rx * c.ny - c.ry * c.nx, w = 1 / b.m + r * r / b.inertia, p = deep / w;
                    b.x += c.nx * p / b.m; b.y += c.ny * p / b.m; b.a += r * p / b.inertia;
                    c.push += p;
                }
                _touch[i] = c;
            }
        }

        // ------------------------------------------------------------------------------------------------ the track

        /// <summary>The pose of a body so many seconds after the start: middle and turn from its first pose are up to the caller.</summary>
        public void At(int body, float t, out float x, out float y, out float a)
        {
            float f = Math.Max(0f, Math.Min(Frames, t * Rate));
            int i = Math.Min(Frames - 1, (int)f), n = Bodies.Count, o = (i * n + body) * 3, p = o + n * 3;
            float k = f - i;
            x = _track[o] + (_track[p] - _track[o]) * k;
            y = _track[o + 1] + (_track[p + 1] - _track[o + 1]) * k;
            a = _track[o + 2] + (_track[p + 2] - _track[o + 2]) * k;
        }
    }
}
