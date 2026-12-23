using System.Collections.Generic;
using UnityEngine;

namespace LR2.World
{
    /// <summary>What a piece of the rubble is. The axes of its box: see <see cref="LR2BlastSiteShape.Piece"/>.</summary>
    public enum LR2BlastKind
    {
        Slab,           // broken floor slab with rebar: x length, y thickness, z width
        WallPiece,      // piece of a brick wall: x width, y height, z thickness
        BrickClump,     // bricks that still hold together
        Block,          // lump of concrete
        Beam,           // bent steel beam: z length, y height of the section
        Sheet,          // torn roof sheet: x length, y depth, z width
        MissileBody,    // torn skin of the middle: z along the missile
        MissileTail,    // motor case with four fins: z along the missile, +z is the tail end
        MissileMotor,   // the nozzle and its ring: z along the missile
        Tyre,           // axis y
        BurntFrame      // steel frame of a burnt trolley with its generator: x length, y height, z width
    }

    /// <summary>
    /// 12-23: the plan of a place where a missile of 0.5 m by 6 m hit a small building: the ground, every piece of rubble and every place that
    /// burns. Numbers only: no scene, no Unity objects, no random from outside, so the editor (colliders, nav mesh) and the game (looks, fire)
    /// get the same place from the same three numbers. Everything is in metres from the middle of the crater at the height of the ground
    /// around it, with the turn <c>yaw</c> already in it: the object that carries it stands with rotation zero and scale one.
    /// </summary>
    public sealed class LR2BlastSiteShape
    {
        /// <summary>One piece: a box (middle, turn, size). Solid ones need a box collider of exactly this size.</summary>
        public struct Piece
        {
            public LR2BlastKind kind;
            public Vector3 position;        // middle of the box
            public Quaternion rotation;
            public Vector3 size;            // full lengths
            public bool solid;
            public bool heavyBurnt;         // stands in or beside a fire
            public int seed;
            public float top;               // highest corner over the ground around the crater
        }

        public enum FireKind { Gap, Edge, Big, Fuel }

        /// <summary>One place that burns.</summary>
        public struct Fire
        {
            public FireKind kind;
            public Vector3 position;        // foot of the flames, on the ground
            public float height;            // usual height of the flames
            public float width;             // of the burning strip or spot
            public float turn;              // direction of the strip in degrees about y (Edge)
            public float strength;          // 0 to 1
            public float hurts;             // radius that burns a soldier, 0 for none
            public int seed;
        }

        /// <summary>A heap of small rubble under the larger pieces, part of the ground.</summary>
        public struct Mound { public Vector2 at; public float radius, height; }

        /// <summary>A free way: no solid piece within half the width of the line from a to b.</summary>
        public struct Lane { public Vector3 a, b; public float width; }

        public const float MaxDepth = 0.6f;
        public const float LaneWidth = 1.7f;

        public int Seed { get; private set; }
        public float Radius { get; private set; }
        public float Yaw { get; private set; }
        /// <summary>How far down the ground may go under the ground around it.</summary>
        public float Depth { get; private set; }
        public float Rim { get; private set; }
        /// <summary>From here on the ground is flat (height 0) and no piece stands.</summary>
        public float Reach { get; private set; }
        public readonly List<Piece> Pieces = new List<Piece>(64);
        public readonly List<Fire> Fires = new List<Fire>(16);
        public readonly List<Mound> Mounds = new List<Mound>(8);
        public readonly List<Lane> Lanes = new List<Lane>(2);

        private float _p1, _p2, _p3;
        private Vector2 _laneX, _laneZ;             // unit directions of the two ways
        private float _offX, _offZ;                 // their distance from the middle
        private uint _state;

        /// <param name="floorDrop">How deep the ground may be cut here. 0.6 where the map has a real hole for it; 0 where the floor must stay
        /// flat: then the middle lies on the floor and only the rim and the heaps rise over it.</param>
        public static LR2BlastSiteShape Make(int seed, float craterRadius, float yaw, float floorDrop = MaxDepth)
        {
            var s = new LR2BlastSiteShape { Seed = seed, Radius = Mathf.Clamp(craterRadius, 1.6f, 6f), Yaw = yaw };
            s.Build(Mathf.Clamp(floorDrop, 0f, MaxDepth));
            return s;
        }

        // -------------------------------------------------------------------------------------------------- ground

        /// <summary>Height of the ground at a place (metres from the middle).</summary>
        public float Height(float x, float z)
        {
            float r = Mathf.Sqrt(x * x + z * z);
            if (r >= Reach) return 0f;
            float a = Mathf.Atan2(z, x);
            // a crater in made ground is never round
            float edge = Radius * (1f + 0.09f * Mathf.Sin(2f * a + _p1) + 0.06f * Mathf.Sin(3f * a + _p2) + 0.03f * Mathf.Sin(7f * a + _p3));
            float u = r / edge, h;
            float rim = Rim * (0.8f + 0.2f * Mathf.Sin(3f * a + _p3) + 0.12f * Mathf.Sin(5f * a + _p1)) * WayDip(x, z);
            if (u < 1f)
            {
                float bowl = u * u * (3f - 2f * u);             // flat floor, steeper wall
                h = Mathf.Lerp(-Depth, rim, bowl * 0.6f + u * u * 0.4f);
            }
            else
            {
                float o = (r - edge) / Mathf.Max(0.5f, Radius * 0.85f);
                h = rim * Mathf.Max(0f, 1f - o) * Mathf.Exp(-1.1f * o);
            }
            float heap = 0f;
            for (int i = 0; i < Mounds.Count; i++)
            {
                var m = Mounds[i];
                float dx = x - m.at.x, dz = z - m.at.y, q = (dx * dx + dz * dz) / (m.radius * m.radius);
                if (q < 1f) heap = Mathf.Max(heap, m.height * (1f - q) * (1f - q));
            }
            h += heap * WayDip(x, z);
            return h * Mathf.Clamp01((Reach - r) / 0.8f);
        }

        // the rim and the heaps are trodden down where the ways cross them
        private float WayDip(float x, float z)
        {
            float d = Mathf.Min(LaneAway(0, x, z), LaneAway(1, x, z));
            return Mathf.Lerp(0.45f, 1f, Mathf.SmoothStep(0f, 1f, (d - 0.35f) / 0.8f));
        }

        /// <summary>Direction the ground looks at a place.</summary>
        public Vector3 Normal(float x, float z)
        {
            const float e = 0.06f;
            return new Vector3(Height(x - e, z) - Height(x + e, z), 2f * e, Height(x, z - e) - Height(x, z + e)).normalized;
        }

        /// <summary>The ground as a mesh (disc of Reach, outer edge at height 0). The editor uses it for the collider and the nav mesh. Triangles
        /// look up.</summary>
        public void Ground(int rings, int sectors, out Vector3[] corners, out int[] triangles)
        {
            rings = Mathf.Max(3, rings);
            sectors = Mathf.Max(8, sectors);
            corners = new Vector3[1 + rings * sectors];
            triangles = new int[sectors * 3 + (rings - 1) * sectors * 6];
            corners[0] = new Vector3(0f, Height(0f, 0f), 0f);
            int t = 0;
            for (int i = 0; i < rings; i++)
            {
                float r = Reach * (i + 1f) / rings;
                for (int k = 0; k < sectors; k++)
                {
                    float a = k * Mathf.PI * 2f / sectors, x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
                    corners[1 + i * sectors + k] = new Vector3(x, Height(x, z), z);
                    int n = (k + 1) % sectors, c = 1 + i * sectors + k, d = 1 + i * sectors + n;
                    if (i == 0) { triangles[t++] = 0; triangles[t++] = d; triangles[t++] = c; continue; }
                    int c0 = c - sectors, d0 = d - sectors;
                    triangles[t++] = c0; triangles[t++] = d0; triangles[t++] = c;
                    triangles[t++] = d0; triangles[t++] = d; triangles[t++] = c;
                }
            }
        }

        // -------------------------------------------------------------------------------------------------- plan

        private float Rnd()
        {
            _state ^= _state << 13; _state ^= _state >> 17; _state ^= _state << 5;
            return (_state >> 8) * (1f / 16777216f);
        }
        private float Rnd(float a, float b) => a + (b - a) * Rnd();
        private int NextSeed() { Rnd(); return (int)(_state & 0x7fffffff); }

        /// <summary>Distance of a place from the middle line of a way.</summary>
        public float LaneAway(int lane, float x, float z)
        {
            Vector2 d = lane == 0 ? _laneX : _laneZ;
            return Mathf.Abs(-d.y * x + d.x * z - (lane == 0 ? _offX : _offZ));
        }

        private void Build(float drop)
        {
            _state = (uint)(Seed * 73856093) ^ 0x9e3779b9u;
            if (_state == 0) _state = 1;
            for (int i = 0; i < 6; i++) Rnd();
            Depth = Mathf.Min(drop, 0.2f * Radius);
            Rim = Mathf.Clamp(0.13f * Radius, 0.3f, 0.5f);
            Reach = Radius * 1.45f + 3.4f;
            _p1 = Rnd(0f, 6.28f); _p2 = Rnd(0f, 6.28f); _p3 = Rnd(0f, 6.28f);

            // two ways cross near the middle; the rubble lies in the four corners between them
            float turn = -Yaw * Mathf.Deg2Rad, skew = Rnd(-0.14f, 0.14f);
            _laneX = new Vector2(Mathf.Cos(turn), Mathf.Sin(turn));
            _laneZ = new Vector2(-Mathf.Sin(turn + skew), Mathf.Cos(turn + skew));
            _offX = Rnd(-0.12f, 0.12f) * Radius;
            _offZ = Rnd(-0.12f, 0.12f) * Radius;
            AddLane(_laneX, _offX);
            AddLane(_laneZ, _offZ);

            float far = Radius * 0.88f + 1.35f;
            Vector2 a = Corner(1f, 1f, far), b = Corner(-1f, 1f, far), c = Corner(-1f, -1f, far), d = Corner(1f, -1f, far);
            Mounds.Add(new Mound { at = a, radius = 2.3f, height = Rnd(0.32f, 0.44f) });
            Mounds.Add(new Mound { at = b, radius = 2.4f, height = Rnd(0.36f, 0.5f) });
            Mounds.Add(new Mound { at = c, radius = 2.0f, height = Rnd(0.26f, 0.38f) });
            Mounds.Add(new Mound { at = d, radius = 2.1f, height = Rnd(0.24f, 0.34f) });

            CornerOfHouse(a);
            FloorSlabs(b);
            Missile(c);
            Yard(d);
            Scatter();
        }

        private void AddLane(Vector2 d, float off)
        {
            var n = new Vector2(-d.y, d.x) * off;
            Lanes.Add(new Lane { a = new Vector3(n.x - d.x * Reach, 0f, n.y - d.y * Reach), b = new Vector3(n.x + d.x * Reach, 0f, n.y + d.y * Reach), width = LaneWidth });
        }

        // the middle of a corner between the ways, in the directions of the ways
        private Vector2 Corner(float sx, float sz, float far)
        {
            float a = Mathf.Deg2Rad * Rnd(-5f, 5f), k = 0.7071f * far;
            Vector2 p = _laneX * (sx * k * Mathf.Cos(a)) + _laneZ * (sz * k);
            return p + new Vector2(-_laneX.y, _laneX.x) * _offX * 0.5f - new Vector2(_laneZ.y, -_laneZ.x) * _offZ * 0.5f;
        }

        private float Facing(Vector2 p) => Mathf.Atan2(-p.x, -p.y) * Mathf.Rad2Deg;     // y turn that looks from p to the middle

        // turned about y first, then tipped about its own axes; the box is never deeper in the ground than embed at its lowest place
        private int Put(LR2BlastKind kind, Vector2 at, float turn, float tipX, float tipZ, Vector3 size, bool solid, float embed, bool burnt = false)
        {
            var p = new Piece
            {
                kind = kind, size = size, solid = solid, heavyBurnt = burnt, seed = NextSeed(),
                rotation = Turn(Vector3.up, turn) * Turn(Vector3.right, tipX) * Turn(Vector3.forward, tipZ)
            };
            p.position = new Vector3(at.x, 0f, at.y);
            Clear(ref p);
            Seat(ref p, embed);
            Pieces.Add(p);
            return Pieces.Count - 1;
        }

        private static Quaternion Turn(Vector3 axis, float degrees)
        {
            float h = degrees * Mathf.Deg2Rad * 0.5f, s = Mathf.Sin(h);
            return new Quaternion(axis.x * s, axis.y * s, axis.z * s, Mathf.Cos(h));
        }

        private static Vector3 CornerOf(in Piece p, int i) =>
            p.position + p.rotation * new Vector3((i & 1) == 0 ? -0.5f * p.size.x : 0.5f * p.size.x, (i & 2) == 0 ? -0.5f * p.size.y : 0.5f * p.size.y, (i & 4) == 0 ? -0.5f * p.size.z : 0.5f * p.size.z);

        /// <summary>Moves a piece out of the ways and inside the reach.</summary>
        private void Clear(ref Piece p)
        {
            if (!p.solid && p.size.y < 0.12f) return;
            float half = LaneWidth * 0.5f + 0.04f;
            for (int round = 0; round < 4; round++)
            {
                bool moved = false;
                for (int l = 0; l < 2; l++)
                {
                    Vector2 d = l == 0 ? _laneX : _laneZ, n = new Vector2(-d.y, d.x);
                    float off = l == 0 ? _offX : _offZ, mid = n.x * p.position.x + n.y * p.position.z - off, side = mid >= 0f ? 1f : -1f, near = float.MaxValue;
                    for (int i = 0; i < 8; i++)
                    {
                        Vector3 c = CornerOf(p, i);
                        near = Mathf.Min(near, side * (n.x * c.x + n.y * c.z - off));
                    }
                    if (near >= half) continue;
                    p.position += new Vector3(n.x, 0f, n.y) * (side * (half - near + 0.005f));
                    moved = true;
                }
                if (!moved) break;
            }
        }

        /// <summary>Lets a piece down until it lies on the ground, then a little deeper.</summary>
        private void Seat(ref Piece p, float embed)
        {
            p.position.y = 0f;
            float gap = float.MaxValue;
            for (int i = 0; i < 27; i++)
            {
                Vector3 c = p.position + p.rotation * new Vector3((i % 3 - 1) * 0.5f * p.size.x, (i / 3 % 3 - 1) * 0.5f * p.size.y, (i / 9 - 1) * 0.5f * p.size.z);
                gap = Mathf.Min(gap, c.y - Height(c.x, c.z));
            }
            p.position.y = -gap - embed;
            p.top = float.MinValue;
            for (int i = 0; i < 8; i++) p.top = Mathf.Max(p.top, CornerOf(p, i).y);
        }

        /// <summary>Something under a piece that leans, at a place of its lower face (-0.5 to 0.5), so that nothing hangs in the air.</summary>
        private void Under(int piece, float u, float v, float wide)
        {
            var p = Pieces[piece];
            Vector3 low = Mathf.Abs((p.rotation * Vector3.up).y) > 0.3f ? new Vector3(u * p.size.x, -0.5f * p.size.y * Mathf.Sign((p.rotation * Vector3.up).y), v * p.size.z) : new Vector3(u * p.size.x, v * p.size.y, 0f);
            Vector3 at = p.position + p.rotation * low, face = p.rotation * new Vector3(0f, low.y < 0f ? -1f : 1f, 0f);
            face.y = 0f;
            at += face * (0.5f * wide);         // under a steep plate it stands behind the plate, not through it
            float ground = Height(at.x, at.z), high = at.y - ground + 0.07f;
            if (high < 0.16f) return;
            var q = new Piece
            {
                kind = Rnd() < 0.5f ? LR2BlastKind.BrickClump : LR2BlastKind.Block, seed = NextSeed(), solid = false,
                size = new Vector3(wide * Rnd(0.9f, 1.2f), high + 0.08f, wide * Rnd(0.7f, 1f)), rotation = Turn(Vector3.up, Rnd(0f, 360f))
            };
            q.position = new Vector3(at.x, ground - 0.08f + 0.5f * q.size.y, at.z);
            q.top = q.position.y + 0.5f * q.size.y;
            Pieces.Add(q);
        }

        private Vector2 By(Vector2 at, float turn, float side, float ahead)
        {
            float a = turn * Mathf.Deg2Rad;
            return at + new Vector2(Mathf.Cos(a), -Mathf.Sin(a)) * side + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * ahead;
        }

        private void Burn(FireKind kind, Vector2 at, float height, float width, float turn, float strength, float hurts)
        {
            // fire stays off the ways, so that a way is never closed by it
            float keep = LaneWidth * 0.5f + Mathf.Max(0.15f, 0.7f * hurts);
            for (int round = 0; round < 3; round++)
                for (int l = 0; l < 2; l++)
                {
                    Vector2 d = l == 0 ? _laneX : _laneZ, n = new Vector2(-d.y, d.x);
                    float off = l == 0 ? _offX : _offZ, mid = n.x * at.x + n.y * at.y - off;
                    if (Mathf.Abs(mid) < keep) at += n * ((mid >= 0f ? keep : -keep) - mid);
                }
            Fires.Add(new Fire { kind = kind, position = new Vector3(at.x, Height(at.x, at.y), at.y), height = height, width = width, turn = turn, strength = strength, hurts = hurts, seed = NextSeed() });
        }

        // what still stands of the building: a wall end over 1.8 m, a slab that fell against it, bricks, the burning roof timber
        private void CornerOfHouse(Vector2 at)
        {
            float t = Facing(at) + Rnd(-14f, 14f);
            Vector2 back = By(at, t, 0.1f, -0.75f);
            Put(LR2BlastKind.WallPiece, back, t, Rnd(-5f, -2f), Rnd(-2f, 2f), new Vector3(Rnd(1.9f, 2.3f), Rnd(2.35f, 2.65f), 0.24f), true, 0.28f, true);
            Put(LR2BlastKind.WallPiece, By(back, t, 1.35f, 0.55f), t + 88f, Rnd(-3f, 3f), Rnd(-3f, 3f), new Vector3(1.15f, Rnd(1.15f, 1.3f), 0.24f), true, 0.2f);
            int slab = Put(LR2BlastKind.Slab, By(at, t, -0.45f, 0.35f), t + Rnd(-12f, 12f), Rnd(-31f, -24f), Rnd(-4f, 4f), new Vector3(1.5f, 0.18f, 1.9f), true, 0.12f, true);
            Under(slab, 0.1f, -0.3f, 0.6f);
            Under(slab, -0.3f, -0.2f, 0.45f);
            Put(LR2BlastKind.BrickClump, By(at, t, 1.05f, 0.75f), t + Rnd(0f, 90f), Rnd(-10f, 10f), Rnd(-9f, 9f), new Vector3(0.85f, 0.62f, 0.6f), true, 0.1f);
            Put(LR2BlastKind.Beam, By(at, t, 0.75f, 0.05f), t + Rnd(18f, 34f), Rnd(-22f, -16f), Rnd(-8f, 8f), new Vector3(0.1f, 0.2f, 2.9f), false, 0.12f, true);
            Put(LR2BlastKind.Sheet, By(at, t, -1.35f, -0.2f), t + Rnd(-40f, 40f), Rnd(-14f, 14f), Rnd(8f, 16f), new Vector3(1.4f, 0.05f, 0.9f), false, 0.05f, true);
            Burn(FireKind.Big, By(at, t, 0.35f, 0.1f), Rnd(2.1f, 2.5f), 0.95f, t, 1f, 1.15f);
            Burn(FireKind.Edge, By(at, t, -0.5f, 1.05f), Rnd(0.45f, 0.6f), 1.1f, t, 0.7f, 0.5f);
            Burn(FireKind.Edge, By(back, t, -0.3f, 0.3f), Rnd(0.6f, 0.8f), 1.2f, t, 0.8f, 0.5f);
            Burn(FireKind.Gap, By(at, t, 1.3f, 0.2f), Rnd(0.2f, 0.3f), 0.25f, 0f, 0.55f, 0f);
        }

        // two storeys of floor on top of each other, one plate on its edge over 1.8 m
        private void FloorSlabs(Vector2 at)
        {
            float t = Facing(at) + Rnd(-20f, 20f);
            int low = Put(LR2BlastKind.Slab, By(at, t, 0.25f, 0.2f), t, Rnd(-9f, -5f), Rnd(-5f, 5f), new Vector3(2.3f, 0.2f, 1.7f), true, 0.12f);
            Under(low, 0.25f, -0.35f, 0.6f);
            Under(low, -0.3f, -0.36f, 0.55f);
            int lean = Put(LR2BlastKind.Slab, By(at, t, -0.75f, -0.35f), t + Rnd(-10f, 10f), Rnd(-66f, -60f), Rnd(-5f, 5f), new Vector3(1.55f, 0.18f, 2.35f), true, 0.2f);
            Under(lean, 0f, -0.1f, 0.8f);
            Under(lean, 0.25f, 0.1f, 0.6f);
            Put(LR2BlastKind.Block, By(at, t, 0.75f, -0.55f), t + Rnd(0f, 60f), Rnd(-8f, 8f), Rnd(-8f, 8f), new Vector3(1.05f, 0.85f, 0.8f), true, 0.14f);
            Put(LR2BlastKind.Block, By(at, t, 1.35f, 0.5f), Rnd(0f, 360f), Rnd(-14f, 14f), Rnd(-14f, 14f), new Vector3(0.55f, 0.42f, 0.5f), true, 0.08f);
            Put(LR2BlastKind.Beam, By(at, t, 0.15f, -0.15f), t + Rnd(60f, 80f), Rnd(-26f, -19f), Rnd(-10f, 10f), new Vector3(0.1f, 0.2f, 3.1f), false, 0.12f);
            Put(LR2BlastKind.Sheet, By(at, t, 0.9f, 1.1f), t + Rnd(-60f, 60f), Rnd(-7f, 7f), Rnd(-9f, 9f), new Vector3(1.5f, 0.05f, 0.85f), false, 0.05f);
            Burn(FireKind.Edge, By(at, t, 0.2f, 1.15f), Rnd(0.4f, 0.55f), 1.3f, t, 0.65f, 0.5f);
            Burn(FireKind.Edge, By(at, t, 1.3f, -0.1f), Rnd(0.5f, 0.75f), 0.8f, t + 90f, 0.75f, 0.5f);
            Burn(FireKind.Gap, By(at, t, -0.55f, 0.45f), Rnd(0.22f, 0.34f), 0.28f, 0f, 0.6f, 0f);
            Burn(FireKind.Gap, By(at, t, 0.45f, -1.15f), Rnd(0.18f, 0.28f), 0.22f, 0f, 0.5f, 0f);
        }

        // the motor flew on after the warhead went off: the case with the fins came down here and the rest of the fuel burns
        private void Missile(Vector2 at)
        {
            float t = Facing(at) + 180f + Rnd(-22f, 22f);
            int tail = Put(LR2BlastKind.MissileTail, By(at, t, 0f, 0f), t, Rnd(-21f, -16f), Rnd(-30f, 30f), new Vector3(0.52f, 0.52f, 2.4f), true, 0.2f, true);
            Under(tail, 0f, 0.3f, 0.6f);
            Under(tail, 0f, 0.05f, 0.5f);
            Put(LR2BlastKind.Block, By(at, t, 1.0f, 0.35f), Rnd(0f, 360f), Rnd(-9f, 9f), Rnd(-9f, 9f), new Vector3(1.15f, 1.0f, 0.75f), true, 0.12f);
            Put(LR2BlastKind.MissileMotor, By(at, t, -0.95f, 0.75f), Rnd(0f, 360f), Rnd(12f, 24f), 0f, new Vector3(0.42f, 0.42f, 0.55f), false, 0.09f, true);
            Put(LR2BlastKind.BrickClump, By(at, t, -0.95f, -0.45f), Rnd(0f, 360f), Rnd(-12f, 12f), Rnd(-12f, 12f), new Vector3(0.75f, 0.5f, 0.6f), true, 0.1f);
            Burn(FireKind.Fuel, By(at, t, -0.05f, -1.2f), Rnd(1.5f, 1.85f), 0.75f, t, 0.9f, 1.0f);
            Burn(FireKind.Edge, By(at, t, 0.5f, -0.35f), Rnd(0.35f, 0.5f), 0.9f, t + 90f, 0.6f, 0.45f);
            Burn(FireKind.Gap, By(at, t, -0.65f, 0.35f), Rnd(0.18f, 0.28f), 0.22f, 0f, 0.55f, 0f);
        }

        // what stood outside: a trolley with a generator, tyres, the torn middle of the missile
        private void Yard(Vector2 at)
        {
            float t = Facing(at) + 90f + Rnd(-18f, 18f);
            Put(LR2BlastKind.BurntFrame, By(at, t, 0.1f, -0.35f), t, Rnd(-6f, 6f), Rnd(5f, 11f), new Vector3(1.9f, 1.0f, 0.95f), true, 0.1f, true);
            Put(LR2BlastKind.MissileBody, By(at, t, -0.35f, 0.85f), t + 90f + Rnd(-25f, 25f), Rnd(-8f, 8f), Rnd(0f, 360f), new Vector3(0.52f, 0.52f, 1.45f), true, 0.1f);
            int tyre = Put(LR2BlastKind.Tyre, By(at, t, 1.25f, 0.55f), Rnd(0f, 360f), Rnd(-6f, 6f), Rnd(-6f, 6f), new Vector3(0.66f, 0.21f, 0.66f), false, 0.04f, true);
            var under = Pieces[tyre];
            var second = under;
            second.seed = NextSeed();
            second.position += under.rotation * new Vector3(Rnd(-0.08f, 0.08f), 0.195f, Rnd(-0.08f, 0.08f));
            second.rotation = under.rotation * Turn(Vector3.up, Rnd(0f, 90f));
            second.top += 0.195f;
            Pieces.Add(second);
            Put(LR2BlastKind.Slab, By(at, t, -1.2f, -0.35f), Rnd(0f, 360f), Rnd(-14f, 14f), Rnd(-12f, 12f), new Vector3(1.0f, 0.17f, 0.8f), true, 0.06f);
            Burn(FireKind.Edge, By(at, t, 0.2f, 0.2f), Rnd(0.55f, 0.8f), 1.1f, t + 90f, 0.75f, 0.5f);
            Burn(FireKind.Gap, By(at, t, 1.25f, 0.55f), Rnd(0.3f, 0.42f), 0.35f, 0f, 0.7f, 0f);
        }

        // smaller parts thrown out all around; the low ones may lie on a way
        private void Scatter()
        {
            int n = Mathf.RoundToInt(16 + 3f * Radius);
            for (int i = 0; i < n; i++)
            {
                float a = (i + Rnd(0f, 0.9f)) * Mathf.PI * 2f / n, r = Mathf.Lerp(Radius * 0.55f, Reach - 0.7f, Mathf.Sqrt(Rnd()));
                var at = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                float k = Rnd(), turn = Rnd(0f, 360f);
                if (k < 0.42f) Put(LR2BlastKind.Block, at, turn, Rnd(-20f, 20f), Rnd(-20f, 20f), new Vector3(1f, Rnd(0.6f, 0.9f), Rnd(0.6f, 0.95f)) * Rnd(0.16f, 0.34f), false, 0.03f);
                else if (k < 0.68f) Put(LR2BlastKind.BrickClump, at, turn, Rnd(-15f, 15f), Rnd(-15f, 15f), new Vector3(Rnd(0.24f, 0.5f), Rnd(0.15f, 0.24f), Rnd(0.22f, 0.36f)), false, 0.03f);
                else if (k < 0.84f) Put(LR2BlastKind.Sheet, at, turn, Rnd(-6f, 6f), Rnd(-6f, 6f), new Vector3(Rnd(0.4f, 0.8f), 0.045f, Rnd(0.25f, 0.5f)), false, 0.02f);
                else if (k < 0.93f) Put(LR2BlastKind.Beam, at, turn, Rnd(-4f, 4f), Rnd(-90f, 90f), new Vector3(0.07f, 0.1f, Rnd(0.7f, 1.3f)), false, 0.03f);
                else Put(LR2BlastKind.MissileMotor, at, turn, Rnd(-30f, 30f), 0f, new Vector3(0.2f, 0.2f, 0.3f), false, 0.04f);
            }
        }
    }
}
