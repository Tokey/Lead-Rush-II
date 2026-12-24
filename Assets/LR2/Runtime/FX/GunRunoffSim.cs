using System;
using UnityEngine;

namespace LR2.FX
{
    // Water (and blood) that walks on the gun's real triangles. Only Vector3/Matrix4x4 maths and Mathf here, no engine calls,
    // so the offline test (a dotnet console program) runs the same code on the real gun meshes.

    /// <summary>The gun as a triangle soup in the space of its root (the pose it was read in), with a 4 mm grid for the
    /// nearest-point and ray queries of the drops. Built once per gun; Build may run on another thread.</summary>
    public sealed class DropSurface
    {
        public const float Cell = 0.004f;

        public readonly Vector3[] V, Vn;       // three per triangle
        public readonly int[] Owner, Mat;      // per triangle: which moving transform carries it, which material it wears
        public Vector3[] Fn;                   // per triangle, outward
        public Vector3 Min, Max;
        private int _nx, _ny, _nz;
        private int[] _start, _items, _stamp;
        private int _stampNow;

        public int Triangles => Owner.Length;

        public DropSurface(Vector3[] v, Vector3[] vn, int[] owner, int[] mat)
        {
            V = v; Vn = vn; Owner = owner; Mat = mat;
        }

        public void Build()
        {
            int n = Owner.Length;
            Fn = new Vector3[n];
            _stamp = new int[n];
            Min = new Vector3(1e9f, 1e9f, 1e9f);
            Max = -Min;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = V[i * 3], b = V[i * 3 + 1], c = V[i * 3 + 2];
                Vector3 f = Vector3.Cross(b - a, c - a);
                float len = f.magnitude;
                f = len > 1e-14f ? f / len : Vector3.zero;
                if (Vector3.Dot(f, Vn[i * 3] + Vn[i * 3 + 1] + Vn[i * 3 + 2]) < 0f) f = -f;     // a mirrored part
                Fn[i] = f;
                Min = Vector3.Min(Min, Vector3.Min(a, Vector3.Min(b, c)));
                Max = Vector3.Max(Max, Vector3.Max(a, Vector3.Max(b, c)));
            }
            if (n == 0) { Min = Max = Vector3.zero; }
            // nothing of a gun is further than this: a stray huge mesh must not blow up the grid
            Min = Vector3.Max(Min, new Vector3(-0.2f, -0.45f, -0.7f));
            Max = Vector3.Min(Max, new Vector3(0.2f, 0.3f, 1.2f));
            _nx = Mathf.Clamp(Mathf.CeilToInt((Max.x - Min.x) / Cell) + 1, 1, 101);
            _ny = Mathf.Clamp(Mathf.CeilToInt((Max.y - Min.y) / Cell) + 1, 1, 189);
            _nz = Mathf.Clamp(Mathf.CeilToInt((Max.z - Min.z) / Cell) + 1, 1, 476);
            _start = new int[_nx * _ny * _nz + 1];
            Fill(true);
            for (int i = 1; i < _start.Length; i++) _start[i] += _start[i - 1];
            _items = new int[_start[_start.Length - 1]];
            Fill(false);
        }

        private void Fill(bool count)
        {
            for (int i = 0; i < Owner.Length; i++)
            {
                if (Fn[i] == Vector3.zero) continue;
                Vector3 a = V[i * 3], b = V[i * 3 + 1], c = V[i * 3 + 2];
                Vector3 lo = Vector3.Min(a, Vector3.Min(b, c)), hi = Vector3.Max(a, Vector3.Max(b, c));
                if (lo.x > Max.x || hi.x < Min.x || lo.y > Max.y || hi.y < Min.y || lo.z > Max.z || hi.z < Min.z) continue;
                int x0 = Ix(lo.x, Min.x, _nx), x1 = Ix(hi.x, Min.x, _nx), y0 = Ix(lo.y, Min.y, _ny), y1 = Ix(hi.y, Min.y, _ny),
                    z0 = Ix(lo.z, Min.z, _nz), z1 = Ix(hi.z, Min.z, _nz);
                bool big = (x1 - x0 + 1) * (y1 - y0 + 1) * (z1 - z0 + 1) > 8;
                for (int z = z0; z <= z1; z++)
                    for (int y = y0; y <= y1; y++)
                        for (int x = x0; x <= x1; x++)
                        {
                            // a long slanted triangle: only the squares its plane passes through
                            if (big)
                            {
                                var mid = new Vector3(Min.x + (x + 0.5f) * Cell, Min.y + (y + 0.5f) * Cell, Min.z + (z + 0.5f) * Cell);
                                if (Mathf.Abs(Vector3.Dot(mid - a, Fn[i])) > Cell * 0.87f) continue;
                            }
                            int k = (z * _ny + y) * _nx + x;
                            if (count) _start[k + 1]++;
                            else _items[_start[k]++] = i;
                        }
            }
            if (count) return;
            // the fill moved every start on to the next one's: move them back
            for (int k = _start.Length - 1; k > 0; k--) _start[k] = _start[k - 1];
            _start[0] = 0;
        }

        private static int Ix(float v, float min, int n)
        {
            int i = (int)((v - min) / Cell);
            return i < 0 ? 0 : i >= n ? n - 1 : i;
        }

        /// <summary>The nearest point of the surface to p within r, on a face not turned further from nRef than minDot.</summary>
        public bool Closest(Vector3 p, float r, Vector3 nRef, float minDot, out int tri, out Vector3 point)
        {
            tri = -1;
            point = p;
            float best = float.MaxValue;
            if (p.x + r < Min.x || p.x - r > Max.x || p.y + r < Min.y || p.y - r > Max.y || p.z + r < Min.z || p.z - r > Max.z) return false;
            int stamp = ++_stampNow;
            int x0 = Ix(p.x - r, Min.x, _nx), x1 = Ix(p.x + r, Min.x, _nx), y0 = Ix(p.y - r, Min.y, _ny), y1 = Ix(p.y + r, Min.y, _ny),
                z0 = Ix(p.z - r, Min.z, _nz), z1 = Ix(p.z + r, Min.z, _nz);
            for (int z = z0; z <= z1; z++)
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        int k = (z * _ny + y) * _nx + x;
                        for (int j = _start[k]; j < _start[k + 1]; j++)
                        {
                            int i = _items[j];
                            if (_stamp[i] == stamp) continue;
                            _stamp[i] = stamp;
                            float dot = Vector3.Dot(Fn[i], nRef);
                            if (dot < minDot) continue;
                            // the plane first: most triangles are out by it alone
                            float plane = Mathf.Abs(Vector3.Dot(p - V[i * 3], Fn[i]));
                            if (plane > r || plane >= best) continue;
                            Vector3 q = OnTriangle(p, V[i * 3], V[i * 3 + 1], V[i * 3 + 2]);
                            float d = (q - p).magnitude;
                            if (d > r) continue;
                            float score = d + 0.0006f * (1f - dot);
                            if (score < best) { best = score; tri = i; point = q; }
                        }
                    }
            return tri >= 0;
        }

        private static Vector3 OnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0f && d2 <= 0f) return a;
            Vector3 bp = p - b;
            float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0f && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));
            Vector3 cp = p - c;
            float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0f && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4;
            if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f) return b + (c - b) * ((d4 - d3) / (d4 - d3 + (d5 - d6)));
            float den = 1f / (va + vb + vc);
            return a + ab * (vb * den) + ac * (vc * den);
        }

        /// <summary>The first face turned towards the ray (dir a unit vector).</summary>
        public bool Raycast(Vector3 o, Vector3 dir, float maxT, out int tri, out float t)
        {
            tri = -1;
            t = maxT;
            // into the box of the grid first
            float enter = 0f, exit = maxT;
            if (!Slab(o.x, dir.x, Min.x, Min.x + _nx * Cell, ref enter, ref exit) || !Slab(o.y, dir.y, Min.y, Min.y + _ny * Cell, ref enter, ref exit)
                || !Slab(o.z, dir.z, Min.z, Min.z + _nz * Cell, ref enter, ref exit)) return false;
            Vector3 s = o + dir * (enter + 1e-6f);
            int x = Ix(s.x, Min.x, _nx), y = Ix(s.y, Min.y, _ny), z = Ix(s.z, Min.z, _nz);
            int sx = dir.x >= 0f ? 1 : -1, sy = dir.y >= 0f ? 1 : -1, sz = dir.z >= 0f ? 1 : -1;
            float tx = Next(o.x, dir.x, Min.x, x), ty = Next(o.y, dir.y, Min.y, y), tz = Next(o.z, dir.z, Min.z, z);
            float dx = Mathf.Abs(dir.x) > 1e-9f ? Cell / Mathf.Abs(dir.x) : 1e30f, dy = Mathf.Abs(dir.y) > 1e-9f ? Cell / Mathf.Abs(dir.y) : 1e30f,
                  dz = Mathf.Abs(dir.z) > 1e-9f ? Cell / Mathf.Abs(dir.z) : 1e30f;
            int stamp = ++_stampNow;
            while (true)
            {
                int k = (z * _ny + y) * _nx + x;
                for (int j = _start[k]; j < _start[k + 1]; j++)
                {
                    int i = _items[j];
                    if (_stamp[i] == stamp) continue;
                    _stamp[i] = stamp;
                    if (Vector3.Dot(Fn[i], dir) >= 0f) continue;
                    Vector3 a = V[i * 3], e1 = V[i * 3 + 1] - a, e2 = V[i * 3 + 2] - a;
                    Vector3 q = Vector3.Cross(dir, e2);
                    float det = Vector3.Dot(e1, q);
                    if (det > -1e-12f && det < 1e-12f) continue;
                    float inv = 1f / det;
                    Vector3 w = o - a;
                    float u = Vector3.Dot(w, q) * inv;
                    if (u < -1e-4f || u > 1.0001f) continue;
                    Vector3 r = Vector3.Cross(w, e1);
                    float v = Vector3.Dot(dir, r) * inv;
                    if (v < -1e-4f || u + v > 1.0001f) continue;
                    float h = Vector3.Dot(e2, r) * inv;
                    if (h <= 0f || h >= t) continue;
                    t = h;
                    tri = i;
                }
                float next = Mathf.Min(tx, Mathf.Min(ty, tz));
                if (next >= t || next >= exit) break;
                if (next == tx) { x += sx; tx += dx; if (x < 0 || x >= _nx) break; }
                else if (next == ty) { y += sy; ty += dy; if (y < 0 || y >= _ny) break; }
                else { z += sz; tz += dz; if (z < 0 || z >= _nz) break; }
            }
            return tri >= 0;
        }

        private static float Next(float o, float d, float min, int i) =>
            d > 1e-9f ? (min + (i + 1) * Cell - o) / d : d < -1e-9f ? (min + i * Cell - o) / d : 1e30f;

        private static bool Slab(float o, float d, float lo, float hi, ref float t0, ref float t1)
        {
            if (Mathf.Abs(d) < 1e-9f) return o >= lo && o <= hi;
            float a = (lo - o) / d, b = (hi - o) / d;
            if (a > b) { float x = a; a = b; b = x; }
            if (a > t0) t0 = a;
            if (b < t1) t1 = b;
            return t0 <= t1;
        }

        /// <summary>The smooth normal at a point of a triangle (for the shading of a bead on a bevel).</summary>
        public Vector3 SmoothNormal(int tri, Vector3 p)
        {
            Vector3 a = V[tri * 3], e1 = V[tri * 3 + 1] - a, e2 = V[tri * 3 + 2] - a, w = p - a;
            float d11 = Vector3.Dot(e1, e1), d12 = Vector3.Dot(e1, e2), d22 = Vector3.Dot(e2, e2), den = d11 * d22 - d12 * d12;
            if (den < 1e-18f) return Fn[tri];
            float u = (d22 * Vector3.Dot(w, e1) - d12 * Vector3.Dot(w, e2)) / den;
            float v = (d11 * Vector3.Dot(w, e2) - d12 * Vector3.Dot(w, e1)) / den;
            Vector3 n = Vn[tri * 3] * (1f - u - v) + Vn[tri * 3 + 1] * u + Vn[tri * 3 + 2] * v;
            return Vector3.Dot(n, Fn[tri]) > 0.3f * n.magnitude && n.sqrMagnitude > 1e-8f ? n.normalized : Fn[tri];
        }
    }

    /// <summary>
    /// The drops on one gun. Sizes are footprint diameters in metres. The numbers:
    /// a bead lets go on an upright metal face at about 3.5 mm (the owner's brief: 3-4 mm), and since weight goes with d^3 sin(a)
    /// and the hold of the contact line with d (Furmidge, J. Colloid Sci. 17, 1962), the size it runs at goes with 1/sqrt(pull);
    /// drops slide at 1-20 cm/s; a hanging drop falls at about 4.8 mm (capillary length of water 2.7 mm).
    /// Blood is thick: it runs from 1.7 times the size, at a third of the speed.
    /// </summary>
    public sealed class DropSim
    {
        public enum State : byte { None, Sitting, Running, Hanging, Falling }

        public const float RunSizeWater = 0.0035f, FallSizeWater = 0.0048f, BloodRun = 1.7f, BloodSpeed = 0.3f, BloodFall = 1.2f;
        public const int MaxDrops = 200, MaxWater = 120, MaxBlood = 48, MaxHanging = 14, MaxFalling = 24, MaxThreads = 220, MaxRings = 16;

        public struct Drop
        {
            public State state;
            public bool blood, seen;
            public int tri, owner;
            public Vector3 p, n, dir;        // rest space; falling: p in the world, dir its speed
            public float d, v, age, wait, grain, stretch, travel, ground, seed;
            public Vector3 trail;
        }

        public struct Thread
        {
            public Vector3 a, b, n;
            public int owner, colour;
            public float width, age, life;
            public bool blood;
        }

        public struct Ring { public Vector3 p; public float age, d; public int colour; public bool blood, live; }

        public struct Input
        {
            public float dt, rain;                  // rain 0..1 (0 under a roof)
            public Vector3 gravity, gunAccel;       // in the gun root's space, m/s2
            public Vector3 kick;                    // a shot: an added pull, in g, root space
            public Matrix4x4 worldFromRoot, rootFromWorld;
            public Vector3 gravityWorld, gunVelocity;
            public Vector3 eye, aim, fwd;           // root space
            public bool hasEye;
        }

        public readonly Drop[] Drops = new Drop[MaxDrops];
        public readonly Thread[] Threads = new Thread[MaxThreads];
        public readonly Ring[] Rings = new Ring[MaxRings];
        public Matrix4x4[] Move = Array.Empty<Matrix4x4>();     // per owner: rest root space -> root space now
        public DropSurface Surface;
        /// <summary>Asked once per fall: the height of the ground under a world point.</summary>
        public Func<Vector3, float> GroundAt;
        public float Wet;                                       // how much water is on the gun, 0..1
        public int Shed, Landed, Joined, Splashes;              // counts for the checks
        private int _nextThread, _nextRing;
        private float _rainDue, _spillDue, _cool;
        private readonly System.Random _rng = new System.Random(12345);

        private float Rnd() => (float)_rng.NextDouble();
        private float Rnd(float a, float b) => a + (b - a) * (float)_rng.NextDouble();

        public void Clear()
        {
            Array.Clear(Drops, 0, Drops.Length);
            Array.Clear(Threads, 0, Threads.Length);
            Array.Clear(Rings, 0, Rings.Length);
            Wet = 0f; _rainDue = _spillDue = 0f;
        }

        /// <summary>A new surface (parts changed): the drops find their place on it again.</summary>
        public void Use(DropSurface s, int owners)
        {
            Surface = s;
            Move = new Matrix4x4[owners];
            for (int i = 0; i < owners; i++) Move[i] = Matrix4x4.identity;
            Array.Clear(Threads, 0, Threads.Length);
            for (int i = 0; i < MaxDrops; i++)
            {
                ref var d = ref Drops[i];
                if (d.state == State.None || d.state == State.Falling) continue;
                if (s == null || !s.Closest(d.p, 0.003f, d.n, 0.5f, out int tri, out Vector3 q)) { d.state = State.None; continue; }
                d.tri = tri; d.owner = s.Owner[tri]; d.p = q; d.n = s.Fn[tri]; d.trail = q;
            }
        }

        public void Count(out int sitting, out int running, out int hanging, out int falling, out int blood)
        {
            sitting = running = hanging = falling = blood = 0;
            for (int i = 0; i < MaxDrops; i++)
            {
                if (Drops[i].state == State.None) continue;
                if (Drops[i].blood) blood++;
                switch (Drops[i].state)
                {
                    case State.Sitting: sitting++; break;
                    case State.Running: running++; break;
                    case State.Hanging: hanging++; break;
                    case State.Falling: falling++; break;
                }
            }
        }

        private int CountState(State s)
        {
            int n = 0;
            for (int i = 0; i < MaxDrops; i++) if (Drops[i].state == s) n++;
            return n;
        }

        /// <summary>A free place; with the kind full, the oldest of its sitting beads makes way.</summary>
        private int Slot(bool blood)
        {
            int free = -1, oldest = -1, same = 0;
            float age = -1f;
            for (int i = 0; i < MaxDrops; i++)
            {
                if (Drops[i].state == State.None) { if (free < 0) free = i; continue; }
                if (Drops[i].blood != blood) continue;
                same++;
                if (Drops[i].state == State.Sitting && Drops[i].age > age) { age = Drops[i].age; oldest = i; }
            }
            if (same >= (blood ? MaxBlood : MaxWater) || free < 0) return oldest;
            return free;
        }

        /// <summary>The largest a drop may be at a place (rest = now for the body): small near the eye (q142: big ones there were
        /// dark bubbles).</summary>
        private static float Cap(in Input u, Vector3 pNow, bool blood)
        {
            float max = blood ? 0.0085f : 0.0075f;
            if (!u.hasEye) return max;
            float k = Mathf.Clamp01(((pNow - u.eye).magnitude - 0.11f) / 0.24f);
            return Mathf.Lerp(blood ? 0.006f : 0.0042f, max, k);
        }

        /// <summary>A place the player looks through when aiming (as GunBloodFX.InSightWindow).</summary>
        public static bool InSightWindow(Vector3 p, Vector3 aim, Vector3 fwd)
        {
            Vector3 rel = p - aim;
            float along = Vector3.Dot(rel, fwd);
            Vector3 across = rel - fwd * along;
            if (Mathf.Abs(along) < 0.07f && Mathf.Abs(across.x) < 0.016f && across.y > -0.03f && across.y < 0.012f) return true;
            // and further on, what stands up to the aiming line (a front sight)
            return along >= 0.07f && along < 0.6f && Mathf.Abs(across.x) < 0.008f && across.y > -0.008f && across.y < 0.012f;
        }

        /// <summary>A drop comes down on the gun along dir (rest space) through the point at. False: it missed, or it is not allowed
        /// there.</summary>
        public bool Land(Vector3 at, Vector3 dir, float d, bool blood, in Input u, Func<Vector3, Vector3, bool> wanted = null)
        {
            if (Surface == null) return false;
            dir.Normalize();
            if (!Surface.Raycast(at - dir * 0.35f, dir, 0.8f, out int tri, out float t)) return false;
            Vector3 p = at - dir * 0.35f + dir * t;
            int owner = Surface.Owner[tri];
            Vector3 now = Move[owner].MultiplyPoint3x4(p);
            if (u.hasEye && ((now - u.eye).sqrMagnitude < 0.09f * 0.09f || InSightWindow(now, u.aim, u.fwd))) return false;
            if (wanted != null && !wanted(now, Move[owner].MultiplyVector(Surface.Fn[tri]))) return false;
            Landed++;
            d = Mathf.Min(d, Cap(u, now, blood));
            for (int j = 0; j < MaxDrops; j++)
            {
                ref var o = ref Drops[j];
                if (o.state == State.None || o.state == State.Falling || o.blood != blood || o.owner != owner) continue;
                float reach = (o.d + d) * 0.45f;
                if ((o.p - p).sqrMagnitude > reach * reach) continue;
                o.d = Mathf.Min(Cube(o.d, d), Cap(u, now, blood));
                o.age = Mathf.Min(o.age, 4f);
                Joined++;
                return true;
            }
            int s = Slot(blood);
            if (s < 0) return false;
            Drops[s] = new Drop
            {
                state = State.Sitting, blood = blood, tri = tri, owner = owner, p = p, n = Surface.Fn[tri], d = d,
                grain = Rnd(0.82f, 1.25f), wait = Rnd(0.05f, 0.5f), trail = p, seed = Rnd(0f, 6.28f), stretch = 1f,
            };
            return true;
        }

        private static float Cube(float a, float b) => Mathf.Pow(a * a * a + b * b * b, 1f / 3f);

        /// <summary>The rain: beads land from above, a share slanted onto the side the player sees, and water that gathered on top
        /// spills over onto the left side and runs. Real rain of 50 mm/h puts about 0.4 ml a second on a rifle, some 7 hanging
        /// drops' worth; these rates are a readable share of that.</summary>
        public void Rain(in Input u, float zMin, float zMax, Func<Vector3, Vector3, bool> wanted)
        {
            if (Surface == null) return;
            Wet = u.rain > 0.1f ? Mathf.MoveTowards(Wet, u.rain, u.dt * 0.35f) : Mathf.MoveTowards(Wet, 0f, u.dt / 35f);
            if (u.rain <= 0.1f) { _rainDue = _spillDue = 0f; return; }
            _rainDue += u.dt * u.rain * 16f;
            for (int k = 0; k < 3 && _rainDue >= 1f; k++)
            {
                _rainDue -= 1f;
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    var at = new Vector3(Rnd(-0.03f, 0.03f), Rnd(-0.01f, 0.05f), Rnd(zMin, zMax));
                    bool side = Rnd() < 0.45f;
                    var dir = side ? new Vector3(Rnd(0.8f, 2.2f), -1f, Rnd(-0.3f, 0.3f)) : new Vector3(Rnd(-0.2f, 0.25f), -1f, Rnd(-0.2f, 0.2f));
                    if (!side) at.y = 0f;
                    float r = Rnd();
                    if (Land(at, dir, 0.0021f + 0.0023f * r * r, false, u, wanted)) break;
                }
            }
            _rainDue = Mathf.Min(_rainDue, 2f);
            // the spill: a bead already past the size that runs, high on the left side
            _spillDue += u.dt * u.rain * u.rain * 3.5f;
            if (_spillDue < 1f) return;
            _spillDue -= 1f;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                var at = new Vector3(0f, Rnd(-0.005f, 0.045f), Rnd(zMin, zMax));
                if (Land(at, new Vector3(1f, -0.25f, 0f), Rnd(0.0042f, 0.0052f), false, u, wanted)) break;
            }
        }

        public void Step(in Input u)
        {
            if (Surface == null || u.dt <= 0f) return;
            float dt = Mathf.Min(u.dt, 0.05f);
            float scaleG = 1f / 9.81f;
            Vector3 pull = (u.gravity - u.gunAccel) * scaleG + u.kick;
            float shake = u.gunAccel.magnitude * scaleG + u.kick.magnitude;
            _cool -= dt;
            bool jolt = shake > 0.85f && _cool <= 0f;
            if (jolt) _cool = 0.12f;
            int hanging = CountState(State.Hanging), falling = CountState(State.Falling);

            for (int i = 0; i < MaxThreads; i++)
                if (Threads[i].life > 0f && (Threads[i].age += dt * (u.rain > 0.1f ? 1f : 1.6f)) >= Threads[i].life) Threads[i].life = 0f;
            for (int i = 0; i < MaxRings; i++)
                if (Rings[i].live && (Rings[i].age += dt) > 0.28f) Rings[i].live = false;

            for (int i = 0; i < MaxDrops; i++)
            {
                ref var d = ref Drops[i];
                if (d.state == State.None) continue;
                d.age += dt;
                if (d.state == State.Falling) { Fall(ref d, u, dt); continue; }
                if (d.owner >= Move.Length) { d.state = State.None; continue; }

                // dry: out of the rain a bead is gone within a minute; in it, old ones make way slowly
                float dry = u.rain > 0.1f ? (d.age > 25f ? 0.00012f : 0f) : (0.00006f + d.d * 0.012f) * (d.blood ? 0.4f : 1f);
                d.d -= dry * dt;
                if (d.d < 0.0011f || d.age > (d.blood ? 55f : 90f)) { d.state = State.None; continue; }

                // the pull in the space the drop's own part was read in (a rigid move: the transpose turns it back)
                Vector3 a = Back(Move[d.owner], pull);
                float an = Vector3.Dot(a, d.n);
                Vector3 at = a - d.n * an;
                float ft = at.magnitude;
                float runSize = RunSizeWater * (d.blood ? BloodRun : 1f) * d.grain;

                if (d.state == State.Hanging) { Hang(ref d, u, dt, a, an, shake, jolt, ref falling); continue; }

                // a jolt throws the big ones off
                if (jolt && !d.blood && d.d > 0.0029f && falling < MaxFalling && Rnd() < (d.d - 0.0026f) * 260f * Mathf.Min(1.5f, shake - 0.6f))
                {
                    Vector3 fling = Move[d.owner].MultiplyVector(d.n * 0.25f) - u.gunAccel * 0.02f;
                    Release(ref d, u, fling);
                    falling++;
                    continue;
                }
                // under a face turned down: it hangs there, or falls when big
                if (an > 0.55f)
                {
                    if (hanging < MaxHanging && d.d > 0.0028f) { d.state = State.Hanging; d.stretch = 1f; d.v = 0f; hanging++; continue; }
                }

                if (d.state == State.Sitting)
                {
                    if (d.wait > 0f) { d.wait -= dt * (shake > 0.5f ? 6f : 1f); continue; }
                    // a big bead on a flat top spreads until it finds the edge and goes over the side
                    bool spill = d.d > 0.0056f && ft < 0.35f && !d.blood;
                    if (d.d * Mathf.Sqrt(ft) <= runSize && !spill) { d.wait = 0.15f + 0.2f * d.grain; continue; }
                    d.state = State.Running;
                    d.v = 0.006f;
                    d.trail = d.p;
                    d.travel = 0f;
                }

                // running
                bool creep = d.d > 0.0048f && ft < 0.35f && !d.blood;
                if (creep)
                {
                    float nowX = Move[d.owner].MultiplyPoint3x4(d.p).x;
                    Vector3 side = Back(Move[d.owner], new Vector3(nowX > 0.006f ? 1f : -1f, -0.3f, 0f));
                    at += (side - d.n * Vector3.Dot(side, d.n)) * 0.3f;
                    ft = at.magnitude;
                }
                float drive = d.d * Mathf.Sqrt(ft) / runSize;
                if (drive < 0.72f || ft < 0.02f) { d.state = State.Sitting; d.v = 0f; d.wait = 0.3f; continue; }
                // stick and slip: near the limit it halts and goes again
                if (drive < 1.35f && Rnd() < dt * 1.6f) { d.state = State.Sitting; d.v = 0f; d.wait = Rnd(0.1f, 0.7f); continue; }
                float want = Mathf.Clamp(0.022f + 0.1f * (drive - 0.8f), 0.01f, 0.2f) * (d.blood ? BloodSpeed : 1f);
                d.v += (want - d.v) * Mathf.Min(1f, dt / 0.09f);
                Vector3 dir = at / ft + Vector3.Cross(d.n, at / ft) * (Mathf.Sin(d.travel * 900f + d.seed) * 0.22f);
                float left = d.v * dt;
                for (int sub = 0; sub < 3 && left > 1e-6f; sub++)
                {
                    float s = Mathf.Min(left, 0.0018f);
                    left -= s;
                    Vector3 t = dir - d.n * Vector3.Dot(dir, d.n);
                    if (t.sqrMagnitude < 1e-6f) break;
                    t.Normalize();
                    Vector3 was = d.p;
                    if (!Walk(ref d, t, s))
                    {
                        // the surface ends here: water gathers at the edge and hangs
                        if (hanging < MaxHanging) { d.state = State.Hanging; d.stretch = 1f; hanging++; JoinHanging(i); }
                        else { d.state = State.Sitting; d.wait = 1f; }
                        d.v = 0f;
                        break;
                    }
                    d.travel += (d.p - was).magnitude;
                    d.dir = t;
                    if (Vector3.Dot(Back(Move[d.owner], pull), d.n) > 0.5f) break;      // turned under: seen to next frame
                }

                if (d.state == State.None) continue;        // it ran into a hanging drop

                Vector3 now = Move[d.owner].MultiplyPoint3x4(d.p);
                if (u.hasEye && InSightWindow(now, u.aim, u.fwd)) { d.state = State.None; continue; }
                d.d = Mathf.Min(d.d, Cap(u, now, d.blood));

                // the thread it leaves, and now and then a small bead that stays
                if ((d.p - d.trail).sqrMagnitude > 0.003f * 0.003f)
                {
                    AddThread(d, d.trail, d.p);
                    float run = (d.p - d.trail).magnitude;
                    d.trail = d.p;
                    d.d *= 1f - run * (d.blood ? 0.9f : 0.45f);
                    if (d.d > 0.0033f && Rnd() < (d.blood ? 0.06f : 0.2f)) LeaveBead(ref d, Rnd(0.0015f, 0.0023f));
                }
                Gather(i, u, now);
            }
        }

        private static Vector3 Back(in Matrix4x4 m, Vector3 v) =>
            new Vector3(m.m00 * v.x + m.m10 * v.y + m.m20 * v.z, m.m01 * v.x + m.m11 * v.y + m.m21 * v.z, m.m02 * v.x + m.m12 * v.y + m.m22 * v.z);

        /// <summary>One step of at most 2 mm along the surface; false where there is no surface to go on to.</summary>
        private bool Walk(ref Drop d, Vector3 t, float s)
        {
            // a wall ahead (a groove side, a step up): on to it
            Vector3 o = d.p + d.n * 0.0005f;
            if (Surface.Raycast(o, t, s + 0.0004f, out int wall, out float h) && Vector3.Dot(Surface.Fn[wall], d.n) < 0.75f)
            {
                Set(ref d, wall, o + t * h);
                return true;
            }
            // the probe goes ahead and down, so that at a rounded or sharp edge the face round the corner is the nearest
            Vector3 q = d.p + t * s - d.n * (s * 0.8f);
            if (!Surface.Closest(q, Mathf.Max(0.0022f, s * 1.6f), d.n, -0.35f, out int tri, out Vector3 p)) return false;
            if (Vector3.Dot(p - d.p, t) < s * 0.15f) return false;
            Set(ref d, tri, p);
            return true;
        }

        private void Set(ref Drop d, int tri, Vector3 p)
        {
            int owner = Surface.Owner[tri];
            if (owner != d.owner) d.trail = p;
            d.tri = tri; d.owner = owner; d.p = p; d.n = Surface.Fn[tri];
        }

        private void AddThread(in Drop d, Vector3 a, Vector3 b)
        {
            Threads[_nextThread] = new Thread
            {
                a = a, b = b, n = d.n, owner = d.owner, colour = Surface.Mat[d.tri], blood = d.blood,
                width = d.d * (d.blood ? 0.55f : 0.34f), life = d.blood ? Rnd(6f, 12f) : Rnd(0.7f, 2.2f),
            };
            _nextThread = (_nextThread + 1) % MaxThreads;
        }

        private void LeaveBead(ref Drop d, float small)
        {
            int s = Slot(d.blood);
            if (s < 0) return;
            Vector3 back = d.p - d.dir * (d.d * 0.9f);
            if (!Surface.Closest(back, 0.002f, d.n, 0.5f, out int tri, out Vector3 q)) return;
            Drops[s] = new Drop
            {
                state = State.Sitting, blood = d.blood, tri = tri, owner = Surface.Owner[tri], p = q, n = Surface.Fn[tri], d = small,
                grain = 1.2f, wait = 1f, trail = q, seed = d.seed, stretch = 1f, age = d.blood ? 20f : 12f,
            };
            d.d = Mathf.Pow(Mathf.Max(0f, d.d * d.d * d.d - small * small * small), 1f / 3f);
        }

        /// <summary>What a running drop touches it takes along.</summary>
        private void Gather(int self, in Input u, Vector3 now)
        {
            ref var d = ref Drops[self];
            for (int j = 0; j < MaxDrops; j++)
            {
                if (j == self) continue;
                ref var o = ref Drops[j];
                if (o.state == State.None || o.state == State.Falling || o.blood != d.blood || o.owner != d.owner) continue;
                float reach = (d.d + o.d) * 0.48f;
                if ((o.p - d.p).sqrMagnitude > reach * reach) continue;
                float sum = Mathf.Min(Cube(d.d, o.d), Cap(u, now, d.blood));
                Joined++;
                if (o.state == State.Hanging) { o.d = sum; d.state = State.None; return; }
                d.d = sum;
                d.age = Mathf.Min(d.age, 6f);
                o.state = State.None;
            }
        }

        private void JoinHanging(int self)
        {
            ref var d = ref Drops[self];
            for (int j = 0; j < MaxDrops; j++)
            {
                if (j == self) continue;
                ref var o = ref Drops[j];
                if (o.state != State.Hanging || o.blood != d.blood || o.owner != d.owner) continue;
                if ((o.p - d.p).sqrMagnitude > 0.0055f * 0.0055f) continue;
                o.d = Cube(o.d, d.d);
                d.state = State.None;
                Joined++;
                return;
            }
        }

        private void Hang(ref Drop d, in Input u, float dt, Vector3 a, float an, float shake, bool jolt, ref int falling)
        {
            float fall = FallSizeWater * (d.blood ? BloodFall : 1f);
            float g = a.magnitude;
            // the gun turned over: this is the top now
            if (an < -0.6f * g) { d.state = State.Sitting; d.wait = 0.2f; return; }
            // the film over the wet gun runs down to it
            float feed = d.blood ? 0f : Wet * (u.rain > 0.1f ? 1f : 0.3f) * (0.15f + 0.45f * Frac(d.seed * 7.3f));
            if (feed > 0.01f) d.d = Mathf.Pow(d.d * d.d * d.d + FallSizeWater * FallSizeWater * FallSizeWater * feed * dt / 1.3f, 1f / 3f);
            if (d.stretch > 1f || d.d > fall * Mathf.Pow(Mathf.Max(0.35f, g), -0.33f))
            {
                d.stretch += dt * (d.blood ? 2.5f : 5f) * Mathf.Max(0.5f, g);
                if (d.stretch < 1.9f) return;
            }
            else if (!(jolt && d.d > 0.0028f)) return;
            if (falling >= MaxFalling) return;
            float total = d.d;
            var left = d;
            Release(ref d, u, Vector3.zero);
            d.d = total * 0.92f;
            falling++;
            // a little stays on the edge
            int s = Slot(left.blood);
            if (s < 0 || Drops[s].state == State.Falling) return;
            left.d = total * 0.42f;
            left.stretch = 1f;
            left.age = Mathf.Min(left.age, 10f);
            Drops[s] = left;
        }

        /// <summary>A part where it was when the gun was read (the body; a magazine that is in).</summary>
        private static bool Still(in Matrix4x4 m) => m.m00 > 0.999f && m.m11 > 0.999f && m.m22 > 0.999f
            && m.m03 * m.m03 + m.m13 * m.m13 + m.m23 * m.m23 < 1e-6f;

        private static float Frac(float x) => x - Mathf.Floor(x);

        private void Release(ref Drop d, in Input u, Vector3 kickRoot)
        {
            Vector3 root = Move[d.owner].MultiplyPoint3x4(d.p + d.n * (d.d * 0.35f));
            Vector3 world = u.worldFromRoot.MultiplyPoint3x4(root);
            d.p = world;
            d.dir = u.gunVelocity + u.worldFromRoot.MultiplyVector(kickRoot);
            d.state = State.Falling;
            d.v = 0f;
            d.age = 0f;
            d.ground = GroundAt != null ? GroundAt(world) : world.y - 1.3f;
            Shed++;
        }

        private void Fall(ref Drop d, in Input u, float dt)
        {
            d.dir += u.gravityWorld * dt;
            d.dir *= 1f - 0.25f * dt;        // the air on a 4 mm drop (terminal speed about 8 m/s)
            Vector3 was = d.p;
            d.p += d.dir * dt;
            d.v = d.dir.magnitude;
            // a part of the gun below (the magazine under the receiver): it lands there and does not go through
            if (Surface != null && d.age > 0.06f && d.age < 0.5f)
            {
                Vector3 a = u.rootFromWorld.MultiplyPoint3x4(was), b = u.rootFromWorld.MultiplyPoint3x4(d.p), step = b - a;
                float len = step.magnitude;
                if (len > 1e-5f && Surface.Raycast(a, step / len, len, out int tri, out float t) && Surface.Owner[tri] < Move.Length
                    && Still(Move[Surface.Owner[tri]]))
                {
                    d.p = a + step / len * t;
                    d.tri = tri; d.owner = Surface.Owner[tri]; d.n = Surface.Fn[tri];
                    d.state = State.Sitting; d.v = 0f; d.wait = 0.05f; d.age = 8f; d.trail = d.p; d.stretch = 1f;
                    return;
                }
            }
            if (d.p.y <= d.ground)
            {
                Rings[_nextRing] = new Ring { p = new Vector3(d.p.x, d.ground + 0.004f, d.p.z), d = d.d, colour = Surface != null && d.tri < Surface.Triangles ? Surface.Mat[d.tri] : 0, blood = d.blood, live = true };
                _nextRing = (_nextRing + 1) % MaxRings;
                Splashes++;
                d.state = State.None;
            }
            else if (d.age > 1.5f) d.state = State.None;
        }
    }
}
