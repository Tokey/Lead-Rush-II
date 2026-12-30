using System.Collections.Generic;
using LR2.FX;
using UnityEngine;

namespace LR2.World.City
{
    // Lane D, round 2: how the top comes apart. The real fronts of the architecture are cut along their window fields into pieces of some 15 m2, each on a
    // bone; behind them stand floors, columns, shafts, pipes and torn steel. Rows of windows burst while it leans, fields of the front peel off, storeys crack
    // away from each other on the way down, and what is left bursts when it lands. Every place is a function of the seconds since the bolt.
    internal sealed partial class LR2CityTower
    {
        private const float Tall = 3.9f;        // a storey of the architecture

        private struct Bit
        {
            public Vector3 rest, kick, axis;        // in the frame of its section; kick: speed it gets when it lets go
            public float loose, rate, size, slow;   // when, degrees a second, metres, how soon the air holds it (s)
            public int part, storey;
            public bool glass;
            // the moment it lets go
            public Vector3 from, speed;
            public Quaternion turn;
        }

        private sealed class Falling
        {
            public CityBones bones;
            public readonly List<Bit> bits = new List<Bit>();
        }
        private readonly Falling[] _falls = new Falling[3];
        private Falling _loose;                                    // small things that fly further, and paper
        private GameObject[] _stood;                               // the pieces of the architecture as they stand there before
        private CityBones _struck;                                 // cars, lamps and a corner of a house
        private readonly List<Struck> _hit = new List<Struck>();
        private struct Struck { public int kind; public Vector3 foot, to, axis; public float at, lasts, angle; public Light light; public Collider post; public Quaternion rest; }
        private bool Broken => _falls[0] != null && _falls[0].bones != null;

        private static readonly Vector3[] s_bend = { new Vector3(0.8f, 0.2f, 0.5f), new Vector3(-0.4f, 0.3f, 0.9f), new Vector3(0.9f, -0.5f, -0.3f), new Vector3(-0.6f, 0.4f, 0.7f) };
        private static readonly float[] s_bendBy = { 7f, -5f, 6f, -9f };

        private static float TearAt(int part) => Track.Free + (part == 2 ? s_tears[0] : s_tears[1]);

        /// <summary>A place of a storey that still hangs on its section.</summary>
        private static void Hung(int part, int storey, Vector3 rest, float t, out Vector3 at, out Quaternion turn)
        {
            Track.At(part, t, out Vector3 mid, out Quaternion q, out _);
            float open = Mathf.Clamp01((t - TearAt(part)) / 2.6f);
            open *= open;
            Vector3 c = new Vector3(0f, (storey - 1.5f) * Tall, 0f);
            int k = (part * 3 + storey) & 3;
            var bend = Quaternion.AngleAxis(s_bendBy[k] * open * (1f + 0.4f * part), s_bend[k]);
            Vector3 off = new Vector3(s_bend[k].z * 0.7f, (storey - 1.5f) * 0.9f, s_bend[k].x * 0.7f) * open;
            at = mid + q * (c + off + bend * (rest - c));
            turn = q * bend;
        }

        private static float Hash(int k, int salt) => LR2ShellMesh.Rnd(4267, k, salt);

        private void BuildBreak(Transform[] tops)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            _stood = new GameObject[3];
            var b = CityPlan.Block("T");
            float[] cuts = { 105f, 120.6f, 136.2f, 150f };
            int bones = 0, triangles = 0;
            for (int part = 0; part < 3; part++)
            {
                _stood[part] = tops[part].gameObject;
                var fall = new Falling { bones = new CityBones() };
                var r = new System.Random(4500 + part);
                float inset = part == 2 ? 3.8f : 2.4f, hx = (b.x1 - b.x0) * 0.5f - inset, hz = (b.z1 - b.z0) * 0.5f - inset, foot = cuts[part], high = cuts[part + 1] - foot, storey = high / 4f;
                Vector3 Middle(float y) => new Vector3((b.x0 + b.x1) * 0.5f + CityArchitecture.TowerLean.x * (y - CityPlan.Floor3), y, (b.z0 + b.z1) * 0.5f + CityArchitecture.TowerLean.y * (y - CityPlan.Floor3));
                var to = _parts[part].transform.worldToLocalMatrix;
                float tear0 = part == 0 ? LetsGo + 0.4f : TearAt(part), tear1 = part == 2 ? 999f : TearAt(part + 1), lands = Track.Lands[part];
                int Piece(Vector3 world, int st, float size, float loose, Vector3 outward, float force, bool glass = false)
                {
                    Vector3 rest = to.MultiplyPoint3x4(world);
                    int i = fall.bones.Bone(rest);
                    bool crash = loose >= lands;
                    if (crash) loose = lands + F(r, 0f, 0.12f);
                    fall.bits.Add(new Bit
                    {
                        rest = rest, part = part, storey = st, loose = loose, size = size, glass = glass, slow = Mathf.Lerp(1.8f, 5f, Mathf.Clamp01(size / 4f)),
                        kick = (outward + new Vector3(F(r, -0.5f, 0.5f), F(r, -0.3f, 0.6f), F(r, -0.5f, 0.5f))) * (force * F(r, 0.6f, 1.5f)),
                        axis = new Vector3(F(r, -1f, 1f), F(r, -1f, 1f), F(r, -1f, 1f)).normalized, rate = F(r, 25f, 95f) * (size < 2f ? 2.2f : 1f)
                    });
                    return i;
                }
                // the seeds of the fields on each front: along it, and up
                var seeds = new List<(int side, float u, float y, int bone, int st)>();
                for (int side = 0; side < 4; side++)
                {
                    float half = (side & 1) == 0 ? hz : hx;             // 0 east, 1 south, 2 west, 3 north
                    int cols = Mathf.Max(2, Mathf.RoundToInt(half * 2f / 3.9f));
                    for (int j = 0; j < 4; j++)
                        for (int c = 0; c < cols; c++)
                        {
                            float u = (c + F(r, 0.1f, 0.9f)) / cols * 2f - 1f, y = (j + F(r, 0.15f, 0.85f)) * storey;
                            Vector3 out_ = side == 0 ? Vector3.right : side == 1 ? Vector3.back : side == 2 ? Vector3.left : Vector3.forward, m = Middle(foot + y);
                            Vector3 w = m + (side == 0 ? new Vector3(hx, 0f, u * hz) : side == 1 ? new Vector3(u * hx, 0f, -hz) : side == 2 ? new Vector3(-hx, 0f, u * hz) : new Vector3(u * hx, 0f, hz));
                            bool street = side < 2, hinge = part == 0 && j < 2 && street && (side == 0 ? u < 0.4f : u > -0.4f);
                            float p = (float)r.NextDouble(), at;
                            if (hinge && p < 0.55f) at = Jerks[2 + r.Next(5)] + F(r, 0.03f, 0.35f);
                            else if (part == 0 && j == 0) at = LetsGo + F(r, 0.2f, 3.6f);
                            else if (j == 0 && p < 0.5f) at = tear0 + F(r, 0f, 0.5f);
                            else if (j == 3 && part < 2 && p < 0.45f) at = tear1 + F(r, 0f, 0.5f);
                            else if (p > 0.72f) at = F(r, Track.Free - 1.2f, lands - 0.25f);
                            else at = lands;
                            seeds.Add((side, side < 1 || side == 2 ? u * hz : u * hx, y, Piece(w, j, 4f, at, out_, hinge ? 2.2f : 3.4f), j));
                        }
                }
                // the panes, a row for each storey and front: they burst from the joint upwards
                var glass = new int[16];
                for (int side = 0; side < 4; side++)
                    for (int j = 0; j < 4; j++)
                    {
                        int row = part * 4 + j;
                        float at = row < Jerks.Length ? Jerks[row] + F(r, 0f, 0.4f) : LetsGo + (row - Jerks.Length) * 0.75f + F(r, 0f, 0.5f);
                        glass[side * 4 + j] = Piece(Middle(foot + (j + 0.5f) * storey), j, 1f, at + (side > 1 ? 0.8f : 0f), Vector3.zero, 0f, true);
                    }
                // the core of each storey: shaft, pipes; it holds the longest
                var core = new int[4];
                for (int j = 0; j < 4; j++)
                {
                    core[j] = Piece(Middle(foot + (j + 0.5f) * storey), j, 6f, lands, Vector3.zero, 1f);
                    fall.bones.Add(CoreShape(r, hx, hz, storey, part == 2 && j == 3), _look, to * Matrix4x4.Translate(Middle(foot + j * storey)), core[j]);
                    // its floor in four parts, with the columns that carry the one above
                    for (int q = 0; q < 4; q++)
                    {
                        float sx = (q & 1) == 0 ? -1f : 1f, sz = (q & 2) == 0 ? -1f : 1f, p = (float)r.NextDouble();
                        float at = j == 0 && part > 0 && p < 0.35f ? tear0 + F(r, 0.05f, 0.6f) : p > 0.72f ? F(r, tear0 + 0.4f, lands - 0.2f) : lands;
                        int i = Piece(Middle(foot + (j + 0.1f) * storey) + new Vector3(sx * hx * 0.5f, 0f, sz * hz * 0.5f), j, 5f, at, new Vector3(sx, -0.4f, sz), 1.6f);
                        fall.bones.Add(FloorShape(r, hx, hz, storey, sx, sz, j == 0, j == 3 && part < 2), _look, to * Matrix4x4.Translate(Middle(foot + j * storey)), i);
                    }
                }
                int BoneOf(Vector3 mid, Vector3 n, float area, bool pane)
                {
                    float y = mid.y - foot;
                    Vector3 m = Middle(mid.y), d = mid - m;
                    int j = Mathf.Clamp(Mathf.FloorToInt(y / storey), 0, 3);
                    float ex = d.x / hx, ez = d.z / hz;
                    // the plates that closed its ends
                    if (Mathf.Abs(n.y) > 0.9f && area > 25f && !(part == 2 && y > high - 1f)) return -1;
                    if (Mathf.Max(Mathf.Abs(ex), Mathf.Abs(ez)) < 0.80f || part == 2 && y > high + 0.3f && Mathf.Max(Mathf.Abs(ex), Mathf.Abs(ez)) < 0.86f) return core[j];
                    int side = Mathf.Abs(ex) > Mathf.Abs(ez) ? ex > 0f ? 0 : 2 : ez < 0f ? 1 : 3;
                    float u = (side & 1) == 0 ? d.z : d.x;
                    // half of the panes burst, field by field; the rest goes down with its front: without them it would be a scaffold
                    if (pane && y < high && Hash(side * 1009 + Mathf.FloorToInt(u / 1.6f) * 31 + Mathf.FloorToInt(y / storey * 2f), 31 + part) < 0.45f) return glass[side * 4 + j];
                    // whole window fields: the edge of a piece runs along posts and sills
                    float cu = (Mathf.Floor(u / 1.6f) + 0.5f) * 1.6f, cy = (Mathf.Floor(y / storey * 2f) + 0.5f) * storey * 0.5f, best = 1e9f;
                    int bone = core[j];
                    foreach (var s in seeds)
                    {
                        if (s.side != side) continue;
                        float e = (s.u - cu) * (s.u - cu) + (s.y - cy) * (s.y - cy) * 1.2f;
                        if (e < best) { best = e; bone = s.bone; }
                    }
                    return bone;
                }
                foreach (var cut in CityCut.Take(tops[part], new Bounds(Middle(foot + high * 0.5f), Vector3.one * 60f), _ => true, false))
                {
                    bool pane = cut.look.name.Contains("Window") || cut.look.name.Contains("Glass");
                    fall.bones.Add(cut, to, (mid, n, area) => BoneOf(mid, n, area, pane));
                }
                fall.bones.Make("Tower top in pieces " + part, transform);
                bones += fall.bones.Count; triangles += fall.bones.Triangles;
                _falls[part] = fall;
                LetGo(fall);
            }
            SmallThings();
            Neighbours();
            StartCoroutine(Warm());
            Debug.Log(System.FormattableString.Invariant($"[LR2] CITY tower comes apart into {bones} pieces and {_loose.bones.Count} small ones, {triangles + _loose.bones.Triangles} triangles, {_hit.Count} things beside it are struck; {clock.ElapsedMilliseconds} ms"));
        }

        /// <summary>Drawn once for a moment while the map starts, so that the first frame of the fall does not send them to the graphics card.</summary>
        private System.Collections.IEnumerator Warm()
        {
            foreach (var f in _falls) f.bones.On = true;
            _loose.bones.On = true;
            for (int i = 0; i < 4; i++) yield return null;
            if (_phase == Phase.Stands) { foreach (var f in _falls) f.bones.On = false; _loose.bones.On = false; }
        }

        /// <summary>The state in which each piece leaves its section.</summary>
        private static void LetGo(Falling f)
        {
            for (int i = 0; i < f.bits.Count; i++)
            {
                var b = f.bits[i];
                bool crash = b.loose >= Track.Lands[b.part];
                float t = crash ? Track.Lands[b.part] - 0.001f : b.loose;
                Hung(b.part, b.storey, b.rest, t, out Vector3 at, out Quaternion q);
                Hung(b.part, b.storey, b.rest, t - 0.03f, out Vector3 before, out _);
                b.from = at; b.turn = q;
                b.speed = (at - before) / 0.03f + q * b.kick;
                if (crash)
                {
                    // the ground takes its speed; it bursts apart, up and to the sides
                    var c = CityPlan.Event("A" + (b.part + 1)).Centre;
                    Vector3 away = new Vector3(at.x - c.x, 0f, at.z - c.z);
                    b.speed = away.normalized * (3f + 6f * Hash(i, 3)) + Vector3.up * (1f + 9f * Hash(i, 4)) + Vector3.back * (4f * Hash(i, 5));
                    b.rate *= 1.6f;
                }
                f.bits[i] = b;
            }
        }

        private static readonly Vector3 s_down = Vector3.down * 9.81f;
        /// <summary>Thrown, with the air holding it: it comes to rest against it after <paramref name="slow"/> seconds of fall.</summary>
        internal static Vector3 Thrown(Vector3 from, Vector3 speed, float slow, float u)
        {
            float e = 1f - Mathf.Exp(-u / slow);
            return from + speed * (slow * e) + s_down * (slow * (u - slow * e));
        }

        private static bool Buried(Vector3 p) => p.y < 0.1f || p.y < 8.4f && p.x < -15.3f && p.x > -29f && p.z > 13f && p.z < 27f;

        private void PoseBreak(float t)
        {
            for (int part = 0; part < 3; part++)
            {
                var f = _falls[part];
                bool there = t > 0f && t < Track.Lands[part] + 3.2f;
                if (f.bones.On != there) f.bones.On = there;
                bool stands = t <= 0f;
                if (_stood[part] != null && _stood[part].activeSelf != stands) _stood[part].SetActive(stands);
                if (!there) continue;
                for (int i = 0; i < f.bits.Count; i++)
                {
                    var b = f.bits[i];
                    if (t < b.loose)
                    {
                        Hung(b.part, b.storey, b.rest, Mathf.Min(t, Track.Lands[part] - 0.001f), out Vector3 at, out Quaternion q);
                        // before a field of the front goes it bulges, a little more with each jerk
                        float near = b.loose - t;
                        if (near < 5f && b.kick.sqrMagnitude > 0.5f && b.loose < Track.Lands[part])
                        {
                            float k = 1f - near / 5f;
                            k = k * k;
                            at += q * (b.kick.normalized * (0.35f * k));
                            q *= Quaternion.AngleAxis(6f * k * Mathf.Sin(b.rate), b.axis);
                        }
                        f.bones.Set(i, at, q);
                        continue;
                    }
                    if (b.glass) { f.bones.Set(i, default, Quaternion.identity, false); continue; }
                    float u = t - b.loose;
                    Vector3 p = Thrown(b.from, b.speed, b.slow, u);
                    f.bones.Set(i, p, Quaternion.AngleAxis(b.rate * u, b.axis) * b.turn, !Buried(p));
                }
            }
            PoseSmall(t);
            PoseStruck(t);
        }

        // ------------------------------------------------------------------------------------------------ behind the front

        private static CityShape CoreShape(System.Random r, float hx, float hz, float high, bool top)
        {
            var s = new CityShape();
            float w = hx * 0.36f, d = hz * 0.34f;
            // four walls of the shafts, each of a few unequal parts
            for (int k = 0; k < 4; k++)
                for (int i = 0; i < 3; i++)
                {
                    bool alongX = (k & 1) == 0;
                    float u = ((i + 0.5f) / 3f * 2f - 1f) * (alongX ? w : d), h = high * F(r, 0.82f, 1.12f), o = (k < 2 ? 1f : -1f) * (alongX ? d : w);
                    s.Lump(CityMat.Concrete, new Vector3(alongX ? u : o, h * 0.5f, alongX ? o : u), alongX ? new Vector3(w * 0.70f, h, 0.26f) : new Vector3(0.26f, h, d * 0.70f), Quaternion.identity, r, 0.07f);
                }
            // risers, ducts, a stair
            for (int i = 0; i < 5; i++) { float x = F(r, -w, w), z = (i % 2 == 0 ? 1f : -1f) * (d + 0.3f); s.Bar(i % 2 == 0 ? CityMat.MetalRust : CityMat.MetalDark, new Vector3(x, -0.4f, z), new Vector3(x + F(r, -0.1f, 0.1f), high + F(r, 0f, 0.9f), z), F(r, 0.08f, 0.2f)); }
            s.Lump(CityMat.Tin, new Vector3(F(r, -1f, 1f), high - 0.75f, d + 1f), new Vector3(hx * 1.5f, 0.45f, 0.7f), Quaternion.Euler(0f, 0f, F(r, -5f, 5f)), r, 0.08f);
            s.Lump(CityMat.Concrete, new Vector3(0f, high * 0.5f, 0f), new Vector3(1.1f, 0.2f, high * 1.1f), Quaternion.Euler(42f, 0f, 0f), r, 0.05f);
            for (int i = 0; i < 14; i++) s.Bent(CityMat.MetalRust, new Vector3(F(r, -w, w), high, (i % 2 == 0 ? d : -d)), new Vector3(F(r, -0.3f, 0.3f), 1f, F(r, -0.3f, 0.3f)).normalized, F(r, 0.5f, 1.8f), 0.045f, 70f, r, 3);
            return s;
        }

        /// <summary>A quarter of a floor with its beams, two columns, a wall, what hangs from the ceiling. Its outer rim is torn, steel looks out of it.</summary>
        private static CityShape FloorShape(System.Random r, float hx, float hz, float high, float sx, float sz, bool lowest, bool highest)
        {
            var s = new CityShape();
            const int Nx = 5, Nz = 4;
            float w = hx - 0.35f, d = hz - 0.35f, cx = w / Nx, cz = d / Nz;
            for (int i = 0; i < Nx; i++)
                for (int k = 0; k < Nz; k++)
                {
                    bool rim = i == Nx - 1 || k == Nz - 1;
                    if (rim && r.NextDouble() < 0.30 || !rim && r.NextDouble() < 0.05) continue;
                    s.Lump(CityMat.Concrete, new Vector3(sx * (i + 0.5f) * cx, F(r, -0.02f, 0.02f), sz * (k + 0.5f) * cz), new Vector3(cx * 1.10f, 0.30f, cz * 1.10f), rim ? Quaternion.Euler(F(r, -9f, 9f), F(r, -7f, 7f), F(r, -9f, 9f)) : Quaternion.Euler(0f, F(r, -2f, 2f), 0f), r, rim ? 0.32f : 0.05f);
                }
            foreach (float x in new[] { 0.34f, 0.72f }) s.Beam(CityMat.MetalRust, new Vector3(sx * w * x, -0.36f, 0f), new Vector3(sx * w * x, -0.36f, sz * d * F(r, 0.75f, 1.05f)), 0.22f, 0.42f);
            foreach (float z in new[] { 0.45f, 0.95f }) s.Beam(CityMat.MetalRust, new Vector3(0f, -0.34f, sz * d * z), new Vector3(sx * w * F(r, 0.8f, 1.05f), -0.34f, sz * d * z), 0.22f, 0.42f);
            // columns: they run past a joint, bent
            for (int c = 0; c < 3; c++)
            {
                Vector3 at = new Vector3(sx * w * (c == 0 ? 0.95f : c == 1 ? 0.95f : 0.42f), 0f, sz * d * (c == 0 ? 0.95f : c == 1 ? 0.28f : 0.95f));
                float up = high + (highest ? F(r, -1.4f, 2.6f) : 0f), down = lowest ? F(r, 0.2f, 2.4f) : 0f;
                Vector3 bend = new Vector3(F(r, -0.4f, 0.4f), 0f, F(r, -0.4f, 0.4f));
                s.Beam(CityMat.MetalRust, at, at + Vector3.up * Mathf.Min(up, high), 0.36f, 0.4f);
                if (up > high) s.Beam(CityMat.MetalRust, at + Vector3.up * high, at + Vector3.up * up + bend * (up - high), 0.36f, 0.4f);
                if (down > 0f) s.Beam(CityMat.MetalRust, at, at + Vector3.down * down - bend * down, 0.36f, 0.4f);
            }
            // what was in the rooms
            if (r.NextDouble() < 0.8) s.Lump(CityMat.Plaster, new Vector3(sx * w * F(r, 0.45f, 0.65f), high * 0.42f, sz * d * 0.5f), new Vector3(0.14f, high * 0.8f, d * F(r, 0.5f, 0.9f)), Quaternion.Euler(F(r, -4f, 4f), 0f, F(r, -7f, 7f)), r, 0.2f);
            for (int i = 0; i < 3; i++) s.Lump(i == 0 ? CityMat.Wood : CityMat.MetalDark, new Vector3(sx * w * F(r, 0.2f, 0.9f), 0.5f, sz * d * F(r, 0.3f, 0.9f)), new Vector3(F(r, 0.8f, 1.6f), 0.7f, 0.7f), Quaternion.Euler(0f, F(r, 0f, 360f), F(r, -12f, 12f)), r, 0.15f);
            for (int i = 0; i < 4; i++) s.Lump(CityMat.Plaster, new Vector3(sx * w * F(r, 0.2f, 0.95f), high - F(r, 0.6f, 1.4f), sz * d * F(r, 0.2f, 0.95f)), new Vector3(F(r, 0.6f, 1.8f), 0.05f, F(r, 0.6f, 1.2f)), Quaternion.Euler(F(r, -50f, 50f), F(r, 0f, 360f), F(r, -30f, 30f)), r, 0.15f);
            // steel out of the rim, cables that hang
            for (int i = 0; i < 26; i++)
            {
                bool east = i % 2 == 0;
                Vector3 at = east ? new Vector3(sx * w * 0.93f, 0f, sz * d * F(r, 0.05f, 1f)) : new Vector3(sx * w * F(r, 0.05f, 1f), 0f, sz * d * 0.93f), out_ = east ? Vector3.right * sx : Vector3.forward * sz;
                s.Bent(CityMat.MetalRust, at, (out_ + new Vector3(F(r, -0.4f, 0.4f), F(r, -0.6f, 0.3f), F(r, -0.4f, 0.4f))).normalized, F(r, 0.5f, 1.7f), 0.04f, 90f, r, 3);
            }
            for (int i = 0; i < 4; i++) s.Bent(CityMat.MetalDark, new Vector3(sx * w * F(r, 0.5f, 1f), -0.2f, sz * d * F(r, 0.5f, 1f)), Vector3.down, F(r, 1.2f, 4f), 0.05f, 50f, r, 5);
            return s;
        }

        // ------------------------------------------------------------------------------------------------ small things, paper

        private static CityShape Scrap(System.Random r, int kind, float size)
        {
            var s = new CityShape();
            var none = Quaternion.identity;
            switch (kind)
            {
                case 0:     // a slab with its steel
                    s.Lump(CityMat.Concrete, Vector3.zero, new Vector3(size, size * 0.2f + 0.06f, size * F(r, 0.5f, 0.9f)), none, r, 0.45f);
                    for (int i = 0; i < 6; i++) s.Bent(CityMat.MetalRust, new Vector3(size * 0.3f * (i % 2 == 0 ? 1f : -1f), 0f, F(r, -0.3f, 0.3f) * size), new Vector3(i % 2 == 0 ? 1f : -1f, F(r, -0.4f, 0.4f), F(r, -0.4f, 0.4f)).normalized, size * F(r, 0.3f, 0.8f), 0.022f + size * 0.008f, 90f, r, 3);
                    break;
                case 1:     // a frame of posts
                    for (int i = 0; i < 3; i++) s.Bar(CityMat.MetalDark, new Vector3((i - 1) * size * 0.4f, -size * 0.5f, 0f), new Vector3((i - 1) * size * 0.4f + F(r, -0.1f, 0.1f), size * F(r, 0.2f, 0.5f), F(r, -0.1f, 0.1f)), 0.07f);
                    s.Bar(CityMat.MetalDark, new Vector3(-size * 0.45f, -size * 0.1f, 0f), new Vector3(size * 0.45f, 0f, 0f), 0.06f);
                    s.Lump(CityMat.MetalDark, new Vector3(0f, -size * 0.32f, 0f), new Vector3(size * 0.75f, size * 0.36f, 0.05f), Quaternion.Euler(0f, 0f, 3f), r, 0.3f);
                    break;
                case 2: s.Beam(CityMat.MetalRust, Vector3.left * size * 0.8f, Vector3.right * size * 0.8f, 0.10f + 0.07f * size, 0.14f + 0.09f * size); break;
                case 3: s.Lump(CityMat.Limestone, Vector3.zero, new Vector3(size, size * 0.7f, size * 0.5f), none, r, 0.5f); break;
                case 4: s.Lump(CityMat.Tin, Vector3.zero, new Vector3(size, 0.03f, size * 0.7f), none, r, 0.35f); break;
                case 5:     // paper
                    s.Plate(CityMat.Plaster, new Vector3(-0.15f, 0f, -0.21f), new Vector3(-0.15f, 0.03f, 0.21f), new Vector3(0.15f, 0f, 0.21f), new Vector3(0.15f, -0.02f, -0.21f), Vector3.up);
                    s.Plate(CityMat.Plaster, new Vector3(-0.15f, -0.004f, -0.21f), new Vector3(-0.15f, 0.026f, 0.21f), new Vector3(0.15f, -0.004f, 0.21f), new Vector3(0.15f, -0.024f, -0.21f), Vector3.down);
                    break;
                default: s.Lump(CityMat.Rubble, Vector3.zero, Vector3.one * size, none, r, 0.55f); break;
            }
            return s;
        }

        private void SmallThings()
        {
            _loose = new Falling { bones = new CityBones() };
            var r = new System.Random(4600);
            void One(int kind, float size, float at, Vector3 from, Vector3 speed, float slow)
            {
                int i = _loose.bones.Bone(Vector3.zero);
                _loose.bones.Add(Scrap(r, kind, size), _look, Matrix4x4.identity, i);
                _loose.bits.Add(new Bit { loose = at, from = from, speed = speed, slow = slow, size = kind == 5 ? 0f : size, axis = new Vector3(F(r, -1f, 1f), F(r, -1f, 1f), F(r, -1f, 1f)).normalized, rate = F(r, 90f, 420f) / (0.6f + size), turn = Quaternion.Euler(F(r, 0f, 360f), F(r, 0f, 360f), 0f) });
            }
            // while it groans and tips: from the joint, on the side of the street
            for (int i = 0; i < 46; i++)
            {
                float t = i < 20 ? Jerks[i % Jerks.Length] + F(r, 0f, 0.5f) : LetsGo + F(r, 0f, 4f);
                bool east = r.NextDouble() < 0.5;
                Vector3 p = east ? new Vector3(HalfX, F(r, -9f, 4f), F(r, -HalfZ, HalfZ)) : new Vector3(F(r, -HalfX, HalfX), F(r, -9f, 4f), -HalfZ);
                One(r.Next(5), F(r, 0.5f, 2.2f), t, On(0, t, p), (east ? Vector3.right : Vector3.back) * F(r, 1f, 6f) + new Vector3(F(r, -1f, 1f), F(r, -1f, 2f), F(r, -1f, 1f)), 3.5f);
            }
            // where it breaks, and all the way down
            for (int i = 0; i < 84; i++)
            {
                int part = i % 3;
                float t = i < 48 ? Track.Free + s_tears[i % 2] + F(r, 0f, 0.35f) : F(r, Track.Free - 0.5f, Track.Lands[part] - 0.4f);
                if (i < 48) part = i % 2 == 0 ? 1 + r.Next(2) : r.Next(2);
                float end = i < 48 ? (i % 2 == 0 ? (part == 1 ? 7f : -7f) : (part == 0 ? 7f : -7f)) : F(r, -7f, 7f);
                Vector3 p = new Vector3(F(r, -HalfX, HalfX), end, F(r, -HalfZ, HalfZ)), a = On(part, t, p), way = (a - On(part, t - 0.03f, p)) / 0.03f;
                One(r.Next(5), F(r, 0.5f, 2.4f), t, a, way * F(r, 0.7f, 1.05f) + new Vector3(F(r, -8f, 8f), F(r, -3f, 7f), F(r, -8f, 8f)), 4f);
            }
            // thrown out by the blow: the smaller, the further
            for (int i = 0; i < 120; i++)
            {
                int n = i % 3;
                var f = CityPlan.Event("A" + (n + 1));
                float size = 0.14f + 0.9f * Mathf.Pow((float)r.NextDouble(), 2.2f), a = F(r, 0f, 6.283f), v = Mathf.Lerp(20f, 6f, size) * F(r, 0.5f, 1.15f);
                Vector3 c = f.Centre + new Vector3(F(r, -0.4f, 0.4f) * f.Size.x, F(r, 0.6f, 4f), F(r, -0.4f, 0.4f) * f.Size.y);
                One(r.Next(8) < 5 ? 6 : r.Next(5), size, Track.Lands[n] + F(r, 0f, 0.10f), c, new Vector3(Mathf.Cos(a) * v, F(r, 4f, 17f), Mathf.Sin(a) * v), 5f);
            }
            // paper out of the storeys: it sails for a long time
            for (int i = 0; i < 90; i++)
            {
                float t = i < 30 ? LetsGo + F(r, 0f, 4f) : F(r, Track.Free, Track.Lands[0]);
                int part = r.Next(3);
                Vector3 p = On(part, t, new Vector3(F(r, -1f, 1f) * HalfX, F(r, -7f, 7f), -HalfZ));
                One(5, 0.3f, t, p, new Vector3(F(r, -4f, 9f), F(r, -8f, 1f), F(r, -9f, 3f)), 0.33f);
            }
            _loose.bones.Make("Small things of the tower", transform);
            for (int i = 0; i < _loose.bits.Count; i++) _loose.bones.Set(i, default, Quaternion.identity, false);
        }

        private void PoseSmall(float t)
        {
            var f = _loose;
            bool there = t > 1f && t < 75f;
            if (f.bones.On != there) f.bones.On = there;
            if (!there) return;
            float gust = Mathf.Clamp01((t - Track.Lands[0]) / 1.5f), blown = 15f * (1f - Mathf.Exp(-Mathf.Max(0f, t - Track.Lands[0]) / 2.5f));
            for (int i = 0; i < f.bits.Count; i++)
            {
                var b = f.bits[i];
                float u = t - b.loose;
                if (u < 0f) { f.bones.Set(i, default, Quaternion.identity, false); continue; }
                Vector3 p = Thrown(b.from, b.speed, b.slow, u);
                if (b.size == 0f)
                {
                    // paper: it rocks, and the front takes it along
                    float k = i * 1.7f;
                    p += new Vector3(Mathf.Sin(u * 1.3f + k), 0f, Mathf.Cos(u * 1.1f + k)) * Mathf.Min(u, 3f) * 0.9f;
                    p += (p.z > 18f ? Vector3.forward : Vector3.back) * blown * gust;
                    p.y = Mathf.Max(p.y, 0.05f + 0.01f * (i % 5));
                    bool lies = p.y < 0.12f;
                    if (lies && t > Track.Lands[2] + 9f + i * 0.1f) { f.bones.Set(i, default, Quaternion.identity, false); continue; }
                    f.bones.Set(i, p, lies ? Quaternion.Euler(0f, i * 47f, 0f) : Quaternion.AngleAxis(b.rate * u * 0.6f, b.axis) * b.turn);
                    continue;
                }
                float low = Ground(p) + b.size * 0.16f;
                if (p.y < low)
                {
                    // when it struck, and one hop after that; it stays lying where it is small
                    float lo = 0f, hi = u;
                    for (int k = 0; k < 11; k++) { float m = (lo + hi) * 0.5f; if (Thrown(b.from, b.speed, b.slow, m).y < low) hi = m; else lo = m; }
                    Vector3 hit = Thrown(b.from, b.speed, b.slow, lo), way = (hit - Thrown(b.from, b.speed, b.slow, lo - 0.03f)) / 0.03f;
                    float hop = Mathf.Min(-way.y * 0.22f, 4f), last = 2f * hop / 9.81f, v = Mathf.Min(u - lo, last);
                    bool lies = u - lo >= last;
                    if (lies && (b.size > 0.5f || u - lo > 0f && Buried(hit + Vector3.up * 0.3f))) { f.bones.Set(i, default, Quaternion.identity, false); continue; }
                    p = hit + new Vector3(way.x, 0f, way.z) * (0.35f * v) + Vector3.up * (hop * v - 4.905f * v * v);
                    p.y = Mathf.Max(p.y, low);
                    f.bones.Set(i, InStreet(p), Quaternion.AngleAxis(b.rate * (lo + v * 0.6f), b.axis) * b.turn);
                    continue;
                }
                f.bones.Set(i, InStreet(p), Quaternion.AngleAxis(b.rate * u, b.axis) * b.turn);
            }
        }

        private static float Ground(Vector3 p) => Mathf.Abs(p.x) > 9f && Mathf.Abs(p.z) > 5.6f ? 0.15f : 0f;
        /// <summary>The house fronts stop what flies along the street.</summary>
        private static Vector3 InStreet(Vector3 p)
        {
            if (p.y > 12f) return p;
            if (Mathf.Abs(p.z) > 9f && Mathf.Abs(p.x) > 14.7f && p.x > -23f) p.x = Mathf.Sign(p.x) * 14.7f;
            return p;
        }

        // ------------------------------------------------------------------------------------------------ what stands beside it

        /// <summary>Two cars under it are thrown up and come to lie on the heaps, three lamps go over, the corner of the house over the crossing is torn open.</summary>
        private void Neighbours()
        {
            _struck = new CityBones();
            var root = transform.root;
            var one = Matrix4x4.identity;
            bool Not(MeshRenderer r) => !r.transform.IsChildOf(CityEventHost.Instance.transform) && !r.name.StartsWith("Far_", System.StringComparison.Ordinal) && !r.name.StartsWith("Dress_Mark", System.StringComparison.Ordinal);
            void Car(Vector3 at, Vector3 half, float when, Vector3 to, Quaternion rest, Vector3 axis)
            {
                var box = new Bounds(at + Vector3.up * (half.y + 0.05f), half * 2f);
                var cuts = CityCut.Take(root, box, p => p.y > 0.055f, true, Not);
                int n = 0;
                foreach (var c in cuts) n += c.t.Count / 3;
                if (n < 200) return;
                Vector3 mid = at + Vector3.up * 0.7f;
                int bone = _struck.Bone(mid);
                foreach (var c in cuts) _struck.Add(c, one, (_, __, ___) => bone);
                _hit.Add(new Struck { kind = 0, foot = mid, to = to, axis = axis, at = when, lasts = 1.75f, angle = 360f, rest = rest });
            }
            Car(new Vector3(-7.75f, 0f, 4f), new Vector3(2.6f, 1.05f, 1.2f), Track.Lands[2], new Vector3(-6.3f, 2.5f, -1.1f), Quaternion.Euler(12f, 62f, 158f), new Vector3(0.9f, 0.2f, 0.4f));
            Car(new Vector3(-6.95f, 0f, 38.2f), new Vector3(1.2f, 1.05f, 2.6f), Track.Lands[0], new Vector3(1.4f, 2.7f, 31.6f), Quaternion.Euler(-24f, 28f, 14f), new Vector3(0.3f, 0.3f, 1f));
            foreach (var (at, way, when) in new[] { (new Vector3(-9.6f, 0.15f, 13.8f), new Vector3(-0.06f, 0f, -1f), Track.Lands[1] + 0.05f), (new Vector3(-9.6f, 0.15f, 31f), new Vector3(-0.1f, 0f, 1f), Track.Lands[0] + 0.05f), (new Vector3(9.6f, 0.15f, 26.5f), new Vector3(0.12f, 0f, 1f), Track.Lands[0] + 0.25f) })
            {
                float over = -Mathf.Sign(at.x);
                var box = new Bounds(at + new Vector3(over * 1.45f, 4.6f, 0f), new Vector3(3.9f, 9.2f, 1.3f));
                var cuts = CityCut.Take(root, box, p => p.y > 0.17f && (Mathf.Abs(p.x - at.x) < 0.7f && Mathf.Abs(p.z - at.z) < 0.65f || p.y > 6.6f && Mathf.Abs(p.z - at.z) < 0.35f), true, Not);
                int n = 0;
                foreach (var c in cuts) n += c.t.Count / 3;
                if (n < 40) continue;
                int bone = _struck.Bone(at);
                foreach (var c in cuts) _struck.Add(c, one, (_, __, ___) => bone);
                Light lamp = null;
                foreach (var l in root.GetComponentsInChildren<Light>(true)) if (l.name == "StreetLight" && Vector2.Distance(new Vector2(l.transform.position.x, l.transform.position.z), new Vector2(at.x + over * 2.9f, at.z)) < 1.2f) lamp = l;
                Collider post = null;
                foreach (var c in root.GetComponentsInChildren<BoxCollider>(true)) if (c.name == "LampPost" && Vector2.Distance(new Vector2(c.transform.position.x, c.transform.position.z), new Vector2(at.x, at.z)) < 0.4f) post = c;
                _hit.Add(new Struck { kind = 1, foot = at, axis = Vector3.Cross(Vector3.up, way).normalized, at = when, lasts = 1.35f, angle = 88f, light = lamp, post = post });
            }
            Corner(root, Not);
            if (_struck.Count == 0) { _struck = null; return; }
            _struck.Make("Struck by the tower", transform);
            _struck.On = true;
        }

        private GameObject _wall;
        private static readonly Vector3 TornCorner = new Vector3(15f, 19.5f, 9f);

        /// <summary>The corner of the block over the crossing (C2): stone and windows between 14 and 25 m, three metres to one side and four to the other.</summary>
        private void Corner(Transform root, System.Predicate<MeshRenderer> not)
        {
            float Wide(float y, float most, float seed) => most * Mathf.Sqrt(Mathf.Clamp01(1f - Mathf.Pow((y - TornCorner.y) / 5.6f, 2f))) * (0.72f + 0.56f * Mathf.PerlinNoise(y * 0.9f, seed));
            bool Mine(Vector3 p)
            {
                float x = p.x - TornCorner.x, z = p.z - TornCorner.z;
                if (x < -0.9f || z < -0.9f || x > 5.5f || z > 4.5f) return false;
                bool south = z < 0.75f && x < Wide(p.y, 4.6f, 3.1f), west = x < 0.75f && z < Wide(p.y, 2.4f, 8.7f);
                return south || west;
            }
            var box = new Bounds(TornCorner + new Vector3(2.2f, 0f, 1.6f), new Vector3(8f, 11.4f, 7f));
            var cuts = CityCut.Take(root, box, Mine, true, r => not(r) && r.name.Contains("Core_C2"), 0.8f);
            int n = 0;
            foreach (var c in cuts) n += c.t.Count / 3;
            if (n < 30) return;
            // six pieces of it go with the blow
            var bones = new int[6];
            for (int i = 0; i < 6; i++)
            {
                Vector3 mid = TornCorner + new Vector3(i % 2 == 0 ? 2f : 0.2f, -3.8f + 3.6f * (i / 2), i % 2 == 0 ? 0f : 1f);
                bones[i] = _struck.Bone(mid);
                _hit.Add(new Struck { kind = 2, foot = mid, to = new Vector3(i % 2 == 0 ? 0.6f : -3.4f, 1f + 0.6f * i, i % 2 == 0 ? -3.6f : -0.8f), axis = new Vector3(Hash(i, 21) - 0.5f, Hash(i, 22) - 0.5f, Hash(i, 23) - 0.5f).normalized, at = Track.Lands[2] + 0.12f + 0.09f * (5 - i), lasts = 3.2f, angle = 60f + 60f * Hash(i, 24) });
            }
            foreach (var c in cuts) _struck.Add(c, Matrix4x4.identity, (p, _, __) => bones[Mathf.Clamp(Mathf.FloorToInt((p.y - TornCorner.y + 5.4f) / 3.6f), 0, 2) * 2 + (p.z - TornCorner.z < 0.5f && p.x - TornCorner.x > 0.8f ? 0 : 1)]);
            // the rooms behind it
            var s = new CityShape();
            var q = new System.Random(4700);
            for (int f = 0; f < 4; f++)
            {
                float y = TornCorner.y - 5.4f + f * 3.6f;
                for (int i = 0; i < 6; i++) for (int k = 0; k < 4; k++) s.Lump(CityMat.Concrete, new Vector3(TornCorner.x + 0.55f + i * 0.95f + (k == 0 || i == 0 ? F(q, 0f, 0.3f) : 0f), y, TornCorner.z + 0.55f + k * 0.95f), new Vector3(1.05f, 0.28f, 1.05f), Quaternion.Euler(0f, F(q, -3f, 3f), 0f), q, k == 0 || i == 0 ? 0.35f : 0.04f);
                for (int i = 0; i < 22; i++) { bool south = i % 2 == 0; s.Bent(CityMat.MetalRust, new Vector3(TornCorner.x + (south ? F(q, 0.3f, 4.6f) : 0.4f), y, TornCorner.z + (south ? 0.4f : F(q, 0.3f, 2.6f))), ((south ? Vector3.back : Vector3.left) + new Vector3(F(q, -0.4f, 0.4f), F(q, -0.9f, 0.1f), F(q, -0.4f, 0.4f))).normalized, F(q, 0.3f, 1.2f), 0.028f, 90f, q, 3); }
                if (f == 3) break;
                s.Lump(CityMat.Plaster, new Vector3(TornCorner.x + 5.4f, y + 1.8f, TornCorner.z + 2.2f), new Vector3(0.16f, 3.5f, 4.4f), Quaternion.identity, q, 0.03f);
                s.Lump(CityMat.Plaster, new Vector3(TornCorner.x + 3f, y + 1.8f, TornCorner.z + 4.1f), new Vector3(6f, 3.5f, 0.16f), Quaternion.identity, q, 0.03f);
                s.Beam(CityMat.MetalRust, new Vector3(TornCorner.x + 0.5f, y, TornCorner.z + 0.5f), new Vector3(TornCorner.x + 0.5f + F(q, -0.2f, 0.2f), y + 3.6f, TornCorner.z + 0.5f), 0.3f, 0.34f);
                s.Lump(f == 1 ? CityMat.Wood : CityMat.MetalDark, new Vector3(TornCorner.x + F(q, 1.6f, 4f), y + 0.55f, TornCorner.z + 1.8f), new Vector3(1.4f, 0.8f, 0.7f), Quaternion.Euler(0f, F(q, 0f, 90f), 6f), q, 0.12f);
                s.Lump(CityMat.Tin, new Vector3(TornCorner.x + 2.6f, y + 3f, TornCorner.z + 0.9f), new Vector3(3.6f, 0.3f, 0.5f), Quaternion.Euler(0f, 4f, -9f), q, 0.1f);
            }
            _wall = s.Make("Rooms behind the torn corner", transform, _look);
        }

        private void PoseStruck(float t)
        {
            if (_struck == null) return;
            for (int i = 0; i < _hit.Count; i++)
            {
                var h = _hit[i];
                float u = t - h.at;
                if (h.kind == 1)
                {
                    bool down = u > 0f;
                    if (h.light != null && h.light.gameObject.activeSelf == down) h.light.gameObject.SetActive(!down);
                    if (h.post != null && h.post.enabled == down) h.post.enabled = !down;
                }
                if (u <= 0f) { _struck.Set(i, h.foot, Quaternion.identity); continue; }
                float s = Mathf.Clamp01(u / h.lasts);
                if (h.kind == 0)
                {
                    // up, once over, down on the heap; there it rocks and is still
                    Vector3 p = Vector3.Lerp(h.foot, h.to, s) + Vector3.up * (4.905f * h.lasts * h.lasts * s * (1f - s));
                    var q = Quaternion.AngleAxis(h.angle * (1f - s), h.axis) * Quaternion.Slerp(Quaternion.identity, h.rest, s);
                    float v = u - h.lasts;
                    if (v > 0f) q *= Quaternion.Euler(5f * Mathf.Exp(-v / 0.3f) * Mathf.Sin(v * 11f), 0f, 0f);
                    _struck.Set(i, p, q);
                }
                else if (h.kind == 1)
                {
                    float a = s * s * h.angle, v = u - h.lasts;
                    if (v > 0f) a -= 5f * Mathf.Exp(-v / 0.35f) * Mathf.Abs(Mathf.Sin(v * 9f));
                    _struck.Set(i, h.foot, Quaternion.AngleAxis(a, h.axis));
                }
                else
                {
                    Vector3 p = Thrown(h.foot, h.to, 5f, u);
                    _struck.Set(i, p, Quaternion.AngleAxis(h.angle * u, h.axis), p.y > 0.3f);
                }
            }
        }

        // ------------------------------------------------------------------------------------------------ the air: what the simulation of the front is given

        internal static readonly Color DustColour = new Color(0.54f, 0.435f, 0.36f, 1f);
        private static readonly Color s_grey = new Color(0.50f, 0.42f, 0.37f, 1f), s_sooty = new Color(0.17f, 0.15f, 0.135f, 1f);

        /// <summary>The share of the dust that is gone each second besides what it loses by itself: thick for five seconds, then quickly thin.</summary>
        internal static float Fading(float age) => age < 2f ? 0f : age < 4.5f ? 0.17f * (age - 2f) : age < 14f ? 0.42f : 0.16f;

        /// <summary>Sources of dust and of wind for the simulation, by the clock of the fall that began at <paramref name="began"/>.</summary>
        internal static void Airs(float began, List<LR2DustPlan.Puff> to)
        {
            var r = new System.Random(4800);
            // what the sections draw behind them, once they are low enough for the box
            for (float t = Track.Free; t < Track.Lands[2]; t += 0.11f)
                for (int part = 0; part < 3; part++)
                {
                    if (t > Track.Lands[part] - 0.05f) continue;
                    Track.At(part, t, out Vector3 at, out Quaternion q, out _);
                    if (at.y > 66f) continue;
                    Track.At(part, t - 0.05f, out Vector3 was, out _, out _);
                    Vector3 way = (at - was) / 0.05f;
                    to.Add(new LR2DustPlan.Puff { from = began + t, seconds = 0.13f, a = at + q * Vector3.down * 6f, b = at + q * Vector3.up * 6f, radius = 4.6f, speed = way * 0.5f, share = 0.25f, dust = 0.16f, lumpy = 0.95f, colour = part == 0 ? s_sooty : s_grey, seed = r.Next(97) });
                }
            for (int n = 0; n < 3; n++)
            {
                var f = CityPlan.Event("A" + (n + 1));
                float t = began + Track.Lands[n];
                Vector3 c = f.Centre, half = new Vector3(0f, 0f, f.Size.y * 0.36f);
                float wide = f.Size.x * 0.40f;
                // the air under it leaves before it strikes and takes the dirt of the street along
                to.Add(new LR2DustPlan.Puff { from = t - 0.45f, seconds = 0.45f, a = c - half + Vector3.up, b = c + half + Vector3.up, radius = wide, outward = 13f, speed = Vector3.down * 2f, share = 0.4f, dust = 0.30f, lumpy = 0.9f, colour = DustColour, seed = 11 + n });
                to.Add(new LR2DustPlan.Puff { from = t, seconds = 0.40f, a = c - half + Vector3.up * 2f, b = c + half + Vector3.up * 2f, radius = wide, swell = 6.5f, outward = 22f, speed = Vector3.up * 3f, share = 0.7f, dust = 2.6f, lumpy = 0.75f, colour = s_grey, seed = 21 + n });
                // tongues, not one ball
                for (int i = 0; i < 7; i++)
                {
                    float a = F(r, 0f, 6.283f);
                    Vector3 d = new Vector3(Mathf.Cos(a), F(r, 0.25f, 1.1f), Mathf.Sin(a)).normalized, from = c + new Vector3(d.x * wide * 0.7f, 2f, d.z * half.z);
                    to.Add(new LR2DustPlan.Puff { from = t + F(r, 0f, 0.15f), seconds = F(r, 0.35f, 0.6f), a = from, b = from + d * 4f, radius = F(r, 1.5f, 2.4f), speed = d * F(r, 18f, 27f), share = 0.6f, dust = 1.7f, lumpy = 0.9f, colour = i % 3 == 0 ? s_sooty : DustColour, seed = r.Next(97) });
                }
                to.Add(new LR2DustPlan.Puff { from = t + 0.1f, seconds = 1.1f, a = c - half * 0.7f + Vector3.up * 3f, b = c + half * 0.7f + Vector3.up * 3f, radius = wide * 0.8f, speed = Vector3.up * 15f, share = 0.25f, heat = 1.2f, dust = 1.6f, lumpy = 0.95f, colour = s_grey, seed = 31 + n });
                to.Add(new LR2DustPlan.Puff { from = t + 0.9f, seconds = 11f, a = c - half + Vector3.up * 1.8f, b = c + half + Vector3.up * 1.8f, radius = wide * 0.7f, speed = Vector3.up * 1.6f, share = 0.03f, heat = 0.5f, dust = 1.6f, lumpy = 1f, colour = DustColour, seed = 41 + n });
            }
            // down the streets: the jets that the fronts of the houses keep together
            void Jet(Vector3 from, Vector3 way, Vector3 beside, float half, float at, float speed, float dust)
            {
                for (int i = 0; i < 3; i++)
                {
                    float u = (i - 1) * 0.75f, k = F(r, 0.75f, 1.1f);
                    Vector3 p = from + beside * (u * half) + Vector3.up * F(r, 2f, 4.5f);
                    to.Add(new LR2DustPlan.Puff { from = at + F(r, 0f, 0.35f), seconds = F(r, 0.9f, 1.5f), a = p, b = p + way * 5f, radius = F(r, 2.6f, 3.9f), speed = way * (speed * k) + Vector3.up * F(r, 0f, 2.5f), share = 0.45f, dust = dust * F(r, 0.7f, 1.3f), lumpy = 0.85f, colour = i % 3 == 1 ? s_grey : DustColour, seed = r.Next(97) });
                }
                // the front itself runs on: it pushes the air before it and tears the dirt of the street up, slower with every house it passes
                const float Reach = 50f, Tires = 2.7f, Each = 0.30f;
                for (float t = 0.45f; t < 6.2f; t += Each)
                    for (int lane = -1; lane <= 1; lane++)
                    {
                        float lag = lane == 0 ? 0f : 0.35f, s = Mathf.Max(0.1f, t - lag - F(r, 0f, 0.25f)), v = Reach / Tires * Mathf.Exp(-s / Tires), run = Reach * (1f - Mathf.Exp(-s / Tires));
                        bool roll = r.Next(3) == 0;     // over it the lobes turn forward and up
                        Vector3 p = from + way * run + beside * ((lane * 0.62f + F(r, -0.12f, 0.12f)) * half) + Vector3.up * (roll ? F(r, 6f, 10f) : F(r, 1.5f, 4f));
                        to.Add(new LR2DustPlan.Puff { from = at + t, seconds = Each, a = p, b = p + way * (v * Each), radius = F(r, 3.2f, 5f), speed = way * (v * (roll ? 0.9f : 1.3f) + 2f) + Vector3.up * (roll ? F(r, 1f, 4f) : F(r, 0f, 1.5f)), share = 0.32f, dust = F(r, 0.35f, 0.8f) * Mathf.Exp(-t / 7f), lumpy = 0.95f, colour = lane == 0 ? DustColour : s_grey, seed = r.Next(97) });
                    }
            }
            float a1 = began + Track.Lands[0] + 0.15f, a3 = began + Track.Lands[2] + 0.12f;
            var north = CityPlan.Event("A1"); var cross = CityPlan.Event("A3");
            Jet(new Vector3(0f, 0f, north.z1), Vector3.forward, Vector3.right, 12f, a1, 25f, 1.5f);
            Jet(new Vector3(0f, 0f, cross.z0), Vector3.back, Vector3.right, 12f, a3, 27f, 1.7f);
            Jet(new Vector3(cross.x1 + 2f, 0f, 1f), Vector3.right, Vector3.forward, 7f, a3, 25f, 1.5f);
            Jet(new Vector3(cross.x0 - 1f, 0f, 1f), Vector3.left, Vector3.forward, 7f, a3, 25f, 1.5f);
        }
    }
}
