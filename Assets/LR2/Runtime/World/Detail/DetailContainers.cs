using System;
using System.Collections.Generic;
using UnityEngine;
using Faces = LR2.World.Detail.DetailKit.Faces;

namespace LR2.World.Detail
{
    /// <summary>
    /// Freight containers, 20 ft: 6.058 x 2.438 x 2.591 m. Walls with real ribs (278 mm pitch, 36 mm deep on the sides), a stamped roof,
    /// ISO corner castings with their oval holes, rails with fork pockets, two gasketed doors with locking bars, guides, cams, keepers,
    /// handles, hinges and marking plates. The frame stands 8 mm proud of the ribs, so posts and rails throw a line of shadow. Four versions
    /// of dents and wear; in one more a door leaf is gone and the hole is boarded up, so nothing solid looks open. Doors are at +x.
    /// </summary>
    internal sealed class DetailContainers : DetailFamily
    {
        public override string Id => "containers";
        public override int Budget => 119000;
        public override bool Takes(DetailHost h, DetailMap map) => h.Kind == HostKind.Container && Mathf.Abs(h.Size.x - 6.06f) < 0.2f && Mathf.Abs(h.Size.y - 2.59f) < 0.2f && Mathf.Abs(h.Size.z - 2.44f) < 0.2f;
        public override bool Replaces(DetailHost h) => true;
        /// <summary>Ribs and door bars lie behind the plane of the castings, so inside the old box.</summary>
        public override bool OwnShadow => true;

        // 1 to 4: dents. 5: door boarded up. 9 to 12: stands on another one or lies on its side, so it is seen from below.
        private const int Boarded = 5, Up = 8;
        public override int Share(DetailHost h)
        {
            int v = 1 + ((h.Seed >> 3) & 3);
            return h.Centre.y > 2.6f || h.WorldDir(Vector3.up).y < 0.9f ? Up + v : (h.Seed & 0x3ff) < 200 ? Boarded : v;
        }

        private const float Post = 0.10f, Sill = 0.155f, Head = 0.115f, Rail = 0.06f, Rib = 0.036f;
        // inside the planes of the castings: faces of posts and rails, crest of the ribs, lower flange of the side rails
        private const float Frame = 0.008f, Crest = 0.014f, Flange = 0.002f, SidePitch = 0.278f;

        /// <summary>A dent: middle and half axes on its panel, depth.</summary>
        private readonly struct Dent
        {
            private readonly float _x, _y, _rx, _ry, _deep, _crease;
            public Dent(float x, float y, float rx, float ry, float deep, float crease) { _x = x; _y = y; _rx = rx; _ry = ry; _deep = deep; _crease = crease; }
            public bool Near(float x) => Mathf.Abs(x - _x) < _rx;
            public float X => _x;
            public float Y => _y;
            public float Rx => _rx;
            public float Ry => _ry;
            public float At(float x, float y)
            {
                float u = (x - _x) / _rx, v = (y - _y) / _ry, d = u * u + v * v;
                if (d >= 1f) return 0f;
                // steel folds: a crease through the middle, not a smooth bowl
                float k = 1f - Mathf.Sqrt(d), soft = k * k * (3f - 2f * k), fold = Mathf.Max(0f, 1f - Mathf.Abs(u * _crease + v) * 3f) * k;
                return _deep * Mathf.Min(1f, soft * 0.75f + fold * 0.7f);
            }
        }

        private static Dent[] Dents(ref DetailRng r, int n, float halfX, float halfY, float deep)
        {
            var d = new Dent[n];
            for (int i = 0; i < n; i++)
            {
                float rx = r.Range(0.35f, 0.95f), ry = r.Range(0.3f, 0.8f);
                d[i] = new Dent(r.Range(-1f, 1f) * (halfX - 0.3f), r.Range(-0.85f, 0.6f) * halfY, rx, Mathf.Min(ry, halfY), deep * r.Range(0.45f, 1f), r.Range(-1.2f, 1.2f));
            }
            return d;
        }

        public override void Draw(DetailHost h, DetailMap map, DetailSink s)
        {
            int key = 1;
            for (int k = 1; k < 16; k++) if (DetailRng.Hash(k, 77) == h.Seed) key = k;
            bool up = key > Up, boarded = key == Boarded;
            // which of the four kinds of wear
            int worn = boarded ? 0 : up ? key - Up : key;
            var r = new DetailRng(h.Seed, 5);
            var wear = new DetailRng(h.Seed, 11);
            float X = h.Size.x * 0.5f, Y = h.Size.y * 0.5f, Z = h.Size.z * 0.5f;
            Vector3 vx = Vector3.right, vy = Vector3.up, vz = Vector3.forward;
            // the old look is the shadow: this one casts its own, because its ribs lie inside the old box
            s.Begin(DetailMat.Host, shadow: true);

            // one bottom rail is kinked on one side, one top rail bowed near a casting on the other
            int kinked = wear.Int(0, 2);
            float kinkX = wear.Chance(0.5f) ? wear.Range(-0.55f, 0.55f) : wear.Range(1.6f, 2.35f) * (wear.Chance(0.5f) ? 1f : -1f);
            float bowX = (X - 0.55f) * (wear.Chance(0.5f) ? 1f : -1f);
            for (int i = 0; i < 2; i++)
            {
                float g = i * 2 - 1;
                s.At = DetailSink.Matrix(new Vector3(0f, 0f, g * Z), vx, vy, vz * g);
                var found = Dents(ref r, r.Int(1, 4), X - 0.5f, Y - 0.2f, 0.075f);
                var dents = new Dent[found.Length + 1];
                Array.Copy(found, dents, found.Length);
                // one low down, by a fork pocket or a post, where the loader hits
                float low = wear.Chance(0.6f) ? (wear.Chance(0.5f) ? -1.025f : 1.025f) + wear.Range(-0.3f, 0.3f) : (X - 0.55f) * (wear.Chance(0.5f) ? 1f : -1f);
                dents[found.Length] = new Dent(low, wear.Range(-0.8f, -0.62f) * Y, wear.Range(0.28f, 0.45f), wear.Range(0.2f, 0.32f), wear.Range(0.04f, 0.065f), wear.Range(-0.6f, 0.6f));
                Side(s, X, Y, dents, found, up, h.Seed + 7 + i, i == kinked ? kinkX : float.NaN, i == kinked ? float.NaN : bowX);
                if (r.Chance(0.6f)) Patch(s, X, new Vector2(r.Range(-2.2f, 2.2f), r.Range(-0.7f, 0.3f)), new Vector2(r.Range(0.3f, 0.6f), r.Range(0.25f, 0.5f)), dents);   // a plate welded over a hole
            }
            // the closed end: deeper, narrower ribs
            s.At = DetailSink.Matrix(new Vector3(-X, 0f, 0f), vz, vy, -vx);
            var back = Dents(ref r, r.Int(1, 3), Z - 0.3f, Y - 0.2f, 0.07f);
            Ribs(s, -Z + Post, Z - Post, -Y + 0.10f, Y - 0.10f, -Crest, 0.25f, 0.046f, 0.44f, 0.072f, back, 0, 0, 3);
            // from far off eight shallow ribs read the same
            Ribs(s, -Z + Post, Z - Post, -Y + 0.10f, Y - 0.10f, -Crest, 0.28f, 0.036f, 0.28f, 0.2f, back, 0, 3);
            const float endDeep = 0.062f, endZ = -Frame - endDeep * 0.5f;
            DetailKit.Box(s, new Vector3(0f, -Y + Sill * 0.5f, endZ), new Vector3(2f * Z - 0.32f, Sill - 0.004f, endDeep), 0.004f, Faces.Ends | (up ? Faces.None : Faces.Bottom | Faces.Back));
            DetailKit.Box(s, new Vector3(0f, Y - 0.048f - Rail * 0.5f, endZ), new Vector3(2f * Z - 0.32f, Rail, endDeep), 0.004f, Faces.Ends);
            // the pressed cap over the top rail, set back from it
            for (int l = 0; l < s.Levels; l++)
                if (s.Level(l) && s.Error(l) < 0.012f) DetailKit.One(s, l, new Vector3(0f, Y - 0.028f, endZ - 0.002f), new Vector3(2f * Z - 0.32f, 0.04f, 0.05f), Quaternion.identity, Faces.Ends | Faces.Bottom);
            // the roof
            s.At = DetailSink.Matrix(new Vector3(0f, Y, 0f), vx, vz, vy);
            var top = Dents(ref r, r.Int(1, 4), X - 0.6f, Z - 0.1f, 0.055f);
            Roof(s, X, Z, top, worn == 4 ? new Dent(wear.Range(-1.6f, 1.6f), wear.Range(-0.45f, 0.45f), 0.25f, 0.175f, 0.04f, 0.5f) : default);

            for (int c = 0; c < 8; c++)
            {
                float gx = (c & 1) * 2 - 1, gy = (c & 2) - 1, gz = (c >> 2) * 2 - 1;
                s.At = DetailSink.Matrix(new Vector3(gx * X, gy * Y, gz * Z), vx * gx, vy * gy, vz * gz);
                Casting(s, gy > 0f, up);
                if (gy < 0f) continue;
                // the post under it; the ones beside the doors are wider
                float wx = gx > 0f ? 0.10f : 0.09f, wz = gx > 0f ? 0.088f : Post;
                DetailKit.Box(s, new Vector3(-Frame - wx * 0.5f, -Y, -Frame - wz * 0.5f), new Vector3(wx, Y * 2f - 0.216f, wz), 0.008f, Faces.Top | Faces.Bottom | Faces.None);
                // the door seat: a step on the door side of the door posts
                if (gx > 0f) Seat(s, -Frame - 0.01f, -Frame - wz, -Y * 2f + 0.119f, -0.119f);
            }
            s.At = DetailSink.Matrix(new Vector3(X, 0f, 0f), vz, vy, vx);
            float wide = 2f * (Z - 0.096f);
            float between = 2f * (Z - 0.162f);
            DetailKit.Box(s, new Vector3(0f, -Y + Sill * 0.5f, -Frame - 0.044f), new Vector3(between, Sill - 0.004f, 0.088f), 0.004f, Faces.Ends | (up ? Faces.None : Faces.Bottom | Faces.Back));
            DetailKit.Box(s, new Vector3(0f, Y - Frame - Head * 0.5f + 0.004f, -Frame - 0.044f), new Vector3(between, Head - 0.004f, 0.088f), 0.004f, Faces.Ends);
            // the ends of the sill over the bottom castings
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l) || l > 2) continue;
                for (int m = -1; m < 2; m += 2)
                {
                    float u0 = m * (Z - 0.162f), u1 = m * (Z - 0.092f), v0 = -Y + 0.118f, v1 = -Y + Sill - 0.002f;
                    s.Quad(new Vector3(u0, v0, -Frame), new Vector3(u1, v0, -Frame), new Vector3(u1, v1, -Frame), new Vector3(u0, v1, -Frame), Vector3.forward);
                    s.Quad(new Vector3(u0, v1, -Frame), new Vector3(u1, v1, -Frame), new Vector3(u1, v1, -0.07f), new Vector3(u0, v1, -0.07f), Vector3.up);
                }
            }
            int sag = worn == 3 ? wear.Int(0, 2) : -1;
            for (int i = 0; i < 2; i++)
            {
                s.At = DetailSink.Matrix(new Vector3(X, 0f, 0f), vz * (i * 2 - 1), vy, vx);
                if (boarded && i == 0) Boards(s, -Y + Sill, Y - Head - 0.004f, wide * 0.5f, h.Seed); else Leaf(s, -Y + Sill, Y - Head - 0.004f, wide * 0.5f, ref r, i == 1, sag == i);
            }
            s.At = Matrix4x4.identity;
            if (up) Under(s, X, Y, Z);
            // small things on the doors and sides: gone from 36 m on
            s.Begin(DetailMat.DarkMetal, shadow: true, endsAt: 30f);
            var bent = worn == 2 ? wear.Int(0, 2) : -1;
            for (int i = 0; i < 2; i++)
            {
                s.At = DetailSink.Matrix(new Vector3(X, 0f, 0f), vz * (i * 2 - 1), vy, vx);
                Small(s, -Y + Sill, Y - Head - 0.004f, wide * 0.5f, !(boarded && i == 0), i == 0, bent == i);
            }
            for (int i = 0; i < 2; i++)
            {
                float g = i * 2 - 1;
                s.At = DetailSink.Matrix(new Vector3(0f, 0f, g * Z), vx, vy, vz * g);
                Vent(s, -g * (X - 0.45f), Y - 0.24f);
            }
            s.At = Matrix4x4.identity;
            s.End();
        }

        // ------------------------------------------------------------------------------------------------ walls

        /// <summary>One long side, seen from outside: z is out, 0 at the face of the castings. <paramref name="kinkX"/>: where the lower rail is
        /// pushed in; <paramref name="bowX"/>: where the upper rail is bowed (not a number: straight).</summary>
        private static void Side(DetailSink s, float X, float Y, Dent[] dents, Dent[] far, bool up, int wobble, float kinkX, float bowX)
        {
            // further off only the large dents are kept
            Ribs(s, -X + 0.085f, X - 0.09f, -Y + Sill - 0.002f, Y - Rail + 0.01f, -Crest, SidePitch, Rib, 0.26f, 0.245f, dents, wobble, 0, 2);
            Ribs(s, -X + 0.085f, X - 0.09f, -Y + Sill - 0.002f, Y - Rail + 0.01f, -Crest, SidePitch, Rib, 0.26f, 0.245f, far, wobble, 2);
            float a = X - 0.178f, ry = Y - Frame - Rail * 0.5f, rz = -Frame - Rail * 0.5f;
            if (float.IsNaN(bowX)) DetailKit.Box(s, new Vector3(0f, ry, rz), new Vector3(2f * a, Rail, Rail), 0.005f, Faces.Ends);
            else Bowed(s, a, ry, rz, bowX);
            // lower rail with the two fork pockets
            const float mid = 1.025f, half = 0.18f, tall = 0.115f, deep = -0.30f, dip = 0.15f;
            float y0 = -Y + 0.004f, y1 = -Y + Sill, p0 = y0 + 0.022f, p1 = p0 + tall;
            Vector3 n = Vector3.forward;
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                bool fine = l <= 1;
                float z = -Frame;
                bool kink = fine && !float.IsNaN(kinkX);
                float Push(float x) => kink ? 0.015f * Mathf.Max(0f, 1f - Mathf.Abs(x - kinkX) / dip) : 0f;
                // the web of the rail, broken where it is kinked
                void Face(float x0, float v0, float x1, float v1)
                {
                    float x = x0;
                    for (int k = 0; k <= 3; k++)
                    {
                        float next = k == 3 || !kink ? x1 : Mathf.Clamp(kinkX + (k - 1) * dip, x0, x1);
                        if (next - x > 0.002f) s.Quad(new Vector3(x, v0, z - Push(x)), new Vector3(next, v0, z - Push(next)), new Vector3(next, v1, z - Push(next)), new Vector3(x, v1, z - Push(x)), n);
                        x = Mathf.Max(x, next);
                    }
                }
                // the ledge on top, its edge goes in with the kink; and the ends over the castings
                {
                    float x = -a;
                    for (int k = 0; k <= 3; k++)
                    {
                        float next = k == 3 || !kink ? a : Mathf.Clamp(kinkX + (k - 1) * dip, -a, a);
                        if (next - x > 0.002f) s.Quad(new Vector3(x, y1, z - Push(x)), new Vector3(next, y1, z - Push(next)), new Vector3(next, y1, z - 0.05f), new Vector3(x, y1, z - 0.05f), Vector3.up);
                        x = Mathf.Max(x, next);
                    }
                    if (fine)
                        for (int m = -1; m < 2; m += 2) s.Quad(new Vector3(m * a, -Y + 0.118f, z), new Vector3(m * a, -Y + 0.118f, z - 0.05f), new Vector3(m * a, y1, z - 0.05f), new Vector3(m * a, y1, z), new Vector3(m, 0f, 0f));
                }
                // the side wall above the bottom castings, out to the posts
                if (l <= 2)
                {
                    Quad(-a, -X + 0.092f, -Y + 0.118f);
                    Quad(X - 0.102f, a, -Y + 0.118f);
                    void Quad(float u0, float u1, float v0) => s.Quad(new Vector3(u0, v0, z), new Vector3(u1, v0, z), new Vector3(u1, y1, z), new Vector3(u0, y1, z), n);
                }
                if (l > 2)
                {
                    Face(-a, y0, a, y1);
                    if (l > 3) continue;
                    s.Mat(DetailMat.DarkMetal);
                    for (int k = -1; k < 2; k += 2) s.Quad(new Vector3(k * mid - half, p0, z + 0.004f), new Vector3(k * mid + half, p0, z + 0.004f), new Vector3(k * mid + half, p1, z + 0.004f), new Vector3(k * mid - half, p1, z + 0.004f), n);
                    s.Mat(DetailMat.Host);
                    continue;
                }
                if (up)
                {
                    s.Quad(new Vector3(-a, y0, z), new Vector3(a, y0, z), new Vector3(a, y0, z - 0.05f), new Vector3(-a, y0, z - 0.05f), Vector3.down);
                    // the back of the rail, open where the pockets go through it
                    void Inner(float x0, float x1, float top) => s.Quad(new Vector3(x0, y0, z - 0.05f), new Vector3(x1, y0, z - 0.05f), new Vector3(x1, top, z - 0.05f), new Vector3(x0, top, z - 0.05f), Vector3.back);
                    Inner(-a, -mid - half, y1); Inner(-mid + half, mid - half, y1); Inner(mid + half, a, y1);
                    Inner(-mid - half, -mid + half, p0); Inner(mid - half, mid + half, p0);
                }
                Face(-a, y0, -mid - half, y1); Face(-mid + half, y0, mid - half, y1); Face(mid + half, y0, a, y1);
                // the lower flange of the rail stands proud of the web
                if (fine)
                {
                    float x = -a;
                    for (int k = 0; k <= 3; k++)
                    {
                        float next = k == 3 || !kink ? a : Mathf.Clamp(kinkX + (k - 1) * dip, -a, a);
                        float f0 = -Flange - Push(x), f1 = -Flange - Push(next), fy = y0 + 0.014f;
                        if (next - x > 0.002f)
                        {
                            s.Quad(new Vector3(x, y0, f0), new Vector3(next, y0, f1), new Vector3(next, fy, f1), new Vector3(x, fy, f0), n);
                            s.Quad(new Vector3(x, fy, f0), new Vector3(next, fy, f1), new Vector3(next, fy, z - Push(next)), new Vector3(x, fy, z - Push(x)), Vector3.up);
                            if (up) s.Quad(new Vector3(x, y0, f0), new Vector3(next, y0, f1), new Vector3(next, y0, z - Push(next)), new Vector3(x, y0, z - Push(x)), Vector3.down);
                        }
                        x = Mathf.Max(x, next);
                    }
                }
                for (int k = -1; k < 2; k += 2)
                {
                    float x0 = k * mid - half, x1 = k * mid + half;
                    Face(x0, y0, x1, p0); Face(x0, p1, x1, y1);
                    // the walls of the pocket run out to the front of the lip
                    bool lipped = s.Error(l) < 0.003f;
                    const float lz = -Flange;
                    float mouth = lipped ? lz : z;
                    s.Quad(new Vector3(x0, p0, mouth), new Vector3(x0, p1, mouth), new Vector3(x0, p1, deep), new Vector3(x0, p0, deep), Vector3.right);
                    s.Quad(new Vector3(x1, p0, mouth), new Vector3(x1, p1, mouth), new Vector3(x1, p1, deep), new Vector3(x1, p0, deep), Vector3.left);
                    s.Quad(new Vector3(x0, p0, mouth), new Vector3(x1, p0, mouth), new Vector3(x1, p0, deep), new Vector3(x0, p0, deep), Vector3.up);
                    // the thick lip round the mouth
                    if (lipped)
                    {
                        float o0 = x0 - 0.02f, o1 = x1 + 0.02f, q0 = p0 - 0.012f, q1 = p1 + 0.012f;
                        s.Quad(new Vector3(o0, p1, lz), new Vector3(o1, p1, lz), new Vector3(o1, q1, lz), new Vector3(o0, q1, lz), n);
                        s.Quad(new Vector3(o0, q0, lz), new Vector3(o1, q0, lz), new Vector3(o1, p0, lz), new Vector3(o0, p0, lz), n);
                        s.Quad(new Vector3(o0, p0, lz), new Vector3(x0, p0, lz), new Vector3(x0, p1, lz), new Vector3(o0, p1, lz), n);
                        s.Quad(new Vector3(x1, p0, lz), new Vector3(o1, p0, lz), new Vector3(o1, p1, lz), new Vector3(x1, p1, lz), n);
                        s.Quad(new Vector3(o0, q1, lz), new Vector3(o1, q1, lz), new Vector3(o1, q1, z), new Vector3(o0, q1, z), Vector3.up);
                        s.Quad(new Vector3(x0, p1, lz), new Vector3(x1, p1, lz), new Vector3(x1, p1, z), new Vector3(x0, p1, z), Vector3.down);
                        s.Quad(new Vector3(o0, q0, lz), new Vector3(o0, q1, lz), new Vector3(o0, q1, z), new Vector3(o0, q0, z), Vector3.left);
                        s.Quad(new Vector3(o1, q0, lz), new Vector3(o1, q1, lz), new Vector3(o1, q1, z), new Vector3(o1, q0, z), Vector3.right);
                        if (up) s.Quad(new Vector3(o0, q0, lz), new Vector3(o1, q0, lz), new Vector3(o1, q0, z), new Vector3(o0, q0, z), Vector3.down);
                    }
                    if (up)
                    {
                        s.Quad(new Vector3(x0, p1, z), new Vector3(x1, p1, z), new Vector3(x1, p1, deep), new Vector3(x0, p1, deep), Vector3.down);
                        continue;
                    }
                    s.Mat(DetailMat.DarkMetal);
                    s.Quad(new Vector3(x0, p0, deep), new Vector3(x1, p0, deep), new Vector3(x1, p1, deep), new Vector3(x0, p1, deep), n);
                    s.Mat(DetailMat.Host);
                }
            }
        }

        /// <summary>The upper side rail where something has pushed it in: a bar with cut edges, bent at one place.</summary>
        private static void Bowed(DetailSink s, float a, float y, float z, float at)
        {
            const float h = Rail * 0.5f, c = 0.005f;
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                if (s.Error(l) > 0.006f) { DetailKit.One(s, l, new Vector3(0f, y, z), new Vector3(2f * a, Rail, Rail), Quaternion.identity, Faces.Ends); continue; }
                // the section: up and out, anticlockwise
                Vector2[] p = { new Vector2(h - c, -h), new Vector2(h, -h + c), new Vector2(h, h - c), new Vector2(h - c, h), new Vector2(-h + c, h), new Vector2(-h, h - c), new Vector2(-h, -h + c), new Vector2(-h + c, -h) };
                Vector3 Point(int station, Vector2 q) => new Vector3(station == 0 ? -a : station == 1 ? at : a, y + q.y - (station == 1 ? 0.003f : 0f), z + q.x - (station == 1 ? 0.008f : 0f));
                for (int k = 0; k < p.Length; k++)
                {
                    Vector2 q = p[k], r = p[(k + 1) % p.Length], g = r - q;
                    var n = new Vector3(0f, -g.x, g.y);
                    for (int i = 0; i < 2; i++) s.Quad(Point(i, q), Point(i + 1, q), Point(i + 1, r), Point(i, r), n);
                }
            }
        }

        /// <summary>A plate welded over a hole in a long side: pressed to the same ribs as the wall, 5 mm proud, with its bead round it. It
        /// moves along the wall until it lies clear of the dents.</summary>
        private static void Patch(DetailSink s, float X, Vector2 c, Vector2 size, Dent[] dents)
        {
            float x = size.x * 0.5f, y = size.y * 0.5f;
            bool free = false;
            for (int i = 0; i < 6 && !free; i++)
            {
                float at = Mathf.Repeat(c.x + 2.2f + i * 0.73f, 4.4f) - 2.2f;
                free = true;
                foreach (var d in dents) free &= Mathf.Abs(at - d.X) > d.Rx + x || Mathf.Abs(c.y - d.Y) > d.Ry + y;
                if (free) c.x = at;
            }
            if (!free) return;
            // the same lines as the ribs of the side
            float x0 = -X + 0.085f, x1 = X - 0.09f;
            float pitch = (x1 - x0) / Mathf.RoundToInt((x1 - x0) / SidePitch);
            const float flank = 0.245f, flat = 0.26f, valley = 1f - flat - flank * 2f, proud = 0.005f, bead = 0.014f;
            // the foot of the bead goes into the sheet: the ribs stand out a little unevenly
            const float sunk = 0.004f;
            float Height(float u)
            {
                float f = Mathf.Repeat((u - x0) / pitch - valley * 0.5f, 1f);
                float down = f < flank ? 1f - f / flank : f < flank + flat ? 0f : f < flank * 2f + flat ? (f - flank - flat) / flank : 1f;
                return -Crest - Rib * down;
            }
            var xs = new List<float> { c.x - x };
            for (int i = 0; x0 + i * pitch < c.x + x; i++)
                for (int k = 0; k < 4; k++)
                {
                    float u = x0 + (i + valley * 0.5f + (k == 0 ? 0f : k == 1 ? flank : k == 2 ? flank + flat : flank * 2f + flat)) * pitch;
                    if (u > c.x - x + 0.01f && u < c.x + x - 0.01f) xs.Add(u);
                }
            xs.Add(c.x + x);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l) || s.Error(l) > 0.006f) continue;
                bool near = s.Error(l) < 0.003f;
                float lo = c.y - y, hi = c.y + y;
                for (int i = 0; i + 1 < xs.Count; i++)
                {
                    float a = xs[i], b = xs[i + 1], za = Height(a), zb = Height(b);
                    Vector3 n = new Vector3(za - zb, 0f, b - a).normalized;
                    s.Quad(new Vector3(a, lo, za + proud), new Vector3(b, lo, zb + proud), new Vector3(b, hi, zb + proud), new Vector3(a, hi, za + proud), n);
                    if (!near) continue;
                    for (int m = -1; m < 2; m += 2)
                    {
                        float e = c.y + m * y, o = e + m * bead;
                        s.Quad(new Vector3(a, e, za + proud), new Vector3(b, e, zb + proud), new Vector3(b, o, zb - sunk), new Vector3(a, o, za - sunk), new Vector3(n.x, m * 0.4f, n.z));
                    }
                }
                if (!near) continue;
                for (int m = -1; m < 2; m += 2)
                {
                    float e = c.x + m * x, o = e + m * bead, ze = Height(e), zo = Height(o);
                    s.Quad(new Vector3(e, lo, ze + proud), new Vector3(e, hi, ze + proud), new Vector3(o, hi + bead, zo - sunk), new Vector3(o, lo - bead, zo - sunk), new Vector3(m * (ze + proud - zo), 0f, bead).normalized);
                    // the corners of the bead
                    for (int k = -1; k < 2; k += 2)
                    {
                        float v = c.y + k * y, w = v + k * bead;
                        s.Tri(new Vector3(e, v, ze + proud), new Vector3(e, w, ze - sunk), new Vector3(o, w, zo - sunk), Vector3.forward);
                    }
                }
            }
        }

        /// <summary>Ventilator near the top of a side: a shallow hood with two dark slots.</summary>
        private static void Vent(DetailSink s, float x, float y)
        {
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                s.Mat(DetailMat.Host);
                DetailKit.One(s, l, new Vector3(x, y, -0.030f), new Vector3(0.20f, 0.08f, 0.044f), Quaternion.identity, Faces.Back);
                if (s.Error(l) > 0.006f) continue;
                s.Mat(DetailMat.DarkMetal);
                for (int k = 0; k < 2; k++)
                {
                    float v = y - 0.022f + k * 0.03f;
                    s.Quad(new Vector3(x - 0.08f, v, -0.0065f), new Vector3(x + 0.08f, v, -0.0065f), new Vector3(x + 0.08f, v + 0.01f, -0.0065f), new Vector3(x - 0.08f, v + 0.01f, -0.0065f), Vector3.forward);
                }
            }
            s.Mat(DetailMat.DarkMetal);
        }

        /// <summary>The step on a door post that the door closes against; x of the post is out, z towards the doors.</summary>
        private static void Seat(DetailSink s, float face, float inner, float y0, float y1)
        {
            float x = face, z = inner - 0.02f;
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l) || s.Error(l) > 0.006f) continue;
                s.Quad(new Vector3(x, y0, inner + 0.002f), new Vector3(x, y0, z), new Vector3(x, y1, z), new Vector3(x, y1, inner + 0.002f), Vector3.right);
                s.Quad(new Vector3(x, y0, z), new Vector3(x - 0.03f, y0, z), new Vector3(x - 0.03f, y1, z), new Vector3(x, y1, z), Vector3.back);
            }
        }

        /// <summary>The roof: x along the box, y across it, z up (0 at the top of the castings). Near: a flat deck with five stamped panels of
        /// five beads each and the plates beside the castings. Further off: plain ribs across.</summary>
        private static void Roof(DetailSink s, float X, float Z, Dent[] dents, Dent deckDent)
        {
            Ribs(s, -X + 0.06f, X - 0.09f, -Z + 0.05f, Z - 0.05f, -Frame, 0.418f, 0.02f, 0.3f, 0.1f, dents, 0, 2);
            const float deck = -0.026f, high = -0.008f, wide = 0.05f, foot = 0.075f, slope = 0.06f;
            float x0 = -X + 0.06f, x1 = X - 0.09f, z0 = -Z + 0.05f, z1 = Z - 0.05f, end = Z - 0.17f;
            bool dented = deckDent.Rx > 0f;
            float Sink(float x, float y) => dented ? deckDent.At(x, y) : 0f;
            var xs = Lines(x0, x1, deckDent.X, deckDent.Rx);
            var ys = Lines(z0, z1, deckDent.Y, deckDent.Ry);
            var stations = new List<float>(12);
            for (int l = 0; l < s.Levels && l < 2; l++)
            {
                if (!s.Level(l)) continue;
                // the deck, finer only where it is dented
                Vector3 N(float x, float y)
                {
                    const float d = 0.02f;
                    return new Vector3((Sink(x + d, y) - Sink(x - d, y)) / (2f * d), (Sink(x, y + d) - Sink(x, y - d)) / (2f * d), 1f);
                }
                int V(float x, float y) => s.V(new Vector3(x, y, deck - Sink(x, y)), N(x, y), new Vector2(x, y));
                for (int i = 0; i + 1 < xs.Count; i++)
                    for (int j = 0; j + 1 < ys.Count; j++) s.Q(V(xs[i], ys[j]), V(xs[i + 1], ys[j]), V(xs[i + 1], ys[j + 1]), V(xs[i], ys[j + 1]));
                for (int p = 0; p < 5; p++)
                    for (int k = 0; k < 5; k++)
                    {
                        float c = -2.85f + p * 1.14f + 0.152f + k * 0.209f;
                        stations.Clear();
                        stations.Add(-end + slope);
                        if (dented && Mathf.Abs(c - deckDent.X) < deckDent.Rx + foot)
                            for (int m = -2; m <= 2; m++) { float y = deckDent.Y + deckDent.Ry * m * 0.5f; if (y > -end + slope + 0.02f && y < end - slope - 0.02f) stations.Add(y); }
                        stations.Add(end - slope);
                        float Top(float y) => high - Sink(c, y);
                        float Low(float x, float y) => deck - Sink(x, y);
                        for (int m = 0; m + 1 < stations.Count; m++)
                        {
                            float a = stations[m], b = stations[m + 1];
                            s.Quad(new Vector3(c - wide, a, Top(a)), new Vector3(c + wide, a, Top(a)), new Vector3(c + wide, b, Top(b)), new Vector3(c - wide, b, Top(b)), Vector3.forward);
                            float ya = m == 0 ? -end : a, yb = m + 2 == stations.Count ? end : b;
                            for (int side = -1; side < 2; side += 2)
                                s.Quad(new Vector3(c + side * wide, a, Top(a)), new Vector3(c + side * wide, b, Top(b)), new Vector3(c + side * foot, yb, Low(c + side * foot, yb)), new Vector3(c + side * foot, ya, Low(c + side * foot, ya)), new Vector3(side * 0.6f, 0f, 1f));
                        }
                        for (int side = -1; side < 2; side += 2)
                        {
                            float y = side * (end - slope), ye = side * end;
                            s.Quad(new Vector3(c - wide, y, Top(y)), new Vector3(c + wide, y, Top(y)), new Vector3(c + foot, ye, Low(c + foot, ye)), new Vector3(c - foot, ye, Low(c - foot, ye)), new Vector3(0f, side * 0.3f, 1f));
                        }
                    }
                // the plates beside the top castings
                for (int i = 0; i < 4; i++)
                {
                    float gx = (i & 1) * 2 - 1, gy = (i >> 1) * 2 - 1;
                    float a = gx * (X - 0.178f), b = gx * (X - 0.478f), c = gy * (Z - 0.06f), d = gy * (Z - 0.31f);
                    const float z = deck + 0.003f;
                    s.Quad(new Vector3(a, c, z), new Vector3(b, c, z), new Vector3(b, d, z), new Vector3(a, d, z), Vector3.forward);
                }
            }
            static List<float> Lines(float from, float to, float c, float r)
            {
                var list = new List<float> { from };
                if (r > 0f) for (int m = -2; m <= 2; m++) { float v = c + r * m * 0.5f; if (v > from + 0.02f && v < to - 0.02f) list.Add(v); }
                list.Add(to);
                return list;
            }
        }

        /// <summary>Corrugated wall with dents: x to the side, ribs along y, out to +z; <paramref name="crest"/> is the plane of the ribs, they are
        /// <paramref name="depth"/> deep. Dents go inwards only, so the outline never grows.</summary>
        private static void Ribs(DetailSink s, float x0, float x1, float y0, float y1, float crest, float pitch, float depth, float flat, float flank, Dent[] dents, int wobble = 0, int from = 0, int to = 9)
        {
            int ribs = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / pitch));
            pitch = (x1 - x0) / ribs;
            const int Rows = 24;
            var lines = new List<Vector3[]>(ribs * 4 + 2);
            for (int l = from; l < s.Levels && l < to; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l);
                lines.Clear();
                if (depth < e * 0.8f) { Line(x0, 0.5f); if (dents.Length > 0 && e < 0.03f) for (int i = 2; i < ribs; i += 2) Line(x0 + i * pitch, 0.5f); Line(x1, 0.5f); }
                else if (depth * Mathf.Max(flat, 1f - flat - flank * 2f) < e) { Line(x0, 1f); for (int i = 0; i < ribs; i++) { Line(x0 + (i + 0.5f) * pitch, 0f); Line(x0 + (i + 1f) * pitch, 1f); } }
                else
                {
                    float valley = 1f - flat - flank * 2f;
                    Line(x0, 1f);
                    for (int i = 0; i < ribs; i++)
                    {
                        float x = x0 + (i + valley * 0.5f) * pitch;
                        // no two ribs stand out quite the same
                        float give = wobble != 0 && e < 0.006f ? (DetailRng.Hash(i, wobble) & 1023) * (0.003f / 1023f) : 0f;
                        Line(x, 1f); Line(x + flank * pitch, 0f, give); Line(x + (flank + flat) * pitch, 0f, give); Line(x + (flank * 2f + flat) * pitch, 1f);
                    }
                    Line(x1, 1f);
                }
                for (int i = 0; i + 1 < lines.Count; i++) DetailLoft.Strip(s, lines[i], lines[i + 1], 1, Vector3.forward, true);

                void Line(float x, float down, float give = 0f)
                {
                    float z = crest - depth * down - give;
                    bool near = false;
                    foreach (var d in dents) near |= d.Near(x);
                    if (!near) { lines.Add(new[] { new Vector3(x, y0, z), new Vector3(x, y1, z) }); return; }
                    var p = new Vector3[Rows + 1];
                    for (int k = 0; k <= Rows; k++)
                    {
                        float y = Mathf.Lerp(y0, y1, k / (float)Rows), sum = 0f;
                        foreach (var d in dents) sum = Mathf.Max(sum, d.At(x, y));
                        // the frame round the sheet holds it
                        float hold = Mathf.Clamp01(Mathf.Min(Mathf.Min(x - x0, x1 - x), Mathf.Min(y - y0, y1 - y)) / 0.18f);
                        // a rib that is hit is pressed flat before the sheet behind it moves
                        p[k] = new Vector3(x, y, z - sum * hold * (1f - 0.35f * down));
                    }
                    lines.Add(DetailLoft.Thin(p, Mathf.Max(0.013f, e * 0.8f)));
                }
            }
        }

        // ------------------------------------------------------------------------------------------------ corner castings

        // the oval holes of ISO 1161, metres, anticlockwise from the right: in the top, in the long side, and in the end of a top casting
        private static readonly Vector2[] s_topHole = Mm(62.25f, 0f, 59.5f, 16f, 53.5f, 31.75f, -53.5f, 31.75f, -59.5f, 16f, -62.25f, 0f, -59.5f, -16f, -53.5f, -31.75f, 53.5f, -31.75f, 59.5f, -16f);
        private static readonly Vector2[] s_sideHole = Mm(25.5f, 14.25f, 18f, 32f, 0f, 39.75f, -18f, 32f, -25.5f, 14.25f, -25.5f, -14.25f, -18f, -32f, 0f, -39.75f, 18f, -32f, 25.5f, -14.25f);
        private static readonly Vector2[] s_endHole = Array.ConvertAll(s_sideHole, p => new Vector2(p.x * (31.75f / 25.5f), p.y * (38f / 39.75f)));
        private static Vector2[] Mm(params float[] v) { var p = new Vector2[v.Length / 2]; for (int i = 0; i < p.Length; i++) p[i] = new Vector2(v[i * 2], v[i * 2 + 1]) * 0.001f; return p; }
        // the same holes with six corners, for the flat dark shape further off
        private static readonly Vector2[] s_topFlat = Pick(s_topHole, 0, 2, 3, 5, 7, 8), s_sideFlat = Pick(s_sideHole, 0, 2, 4, 5, 7, 9), s_endFlat = Pick(s_endHole, 0, 2, 4, 5, 7, 9);
        private static Vector2[] Pick(Vector2[] p, params int[] k) => Array.ConvertAll(k, i => p[i]);

        /// <summary>ISO 1161: 178 x 118 x 162 mm. The origin is the outer corner; it fills the space towards minus on all axes.</summary>
        private static void Casting(DetailSink s, bool top, bool up)
        {
            const float a = 0.178f, b = 0.118f, c = 0.162f, cut = 0.008f;
            // where the holes sit: from the end face, from the side face, from the top (or the bottom) face
            const float fromEnd = 0.1015f, fromSide = 0.089f;
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l), k = cut > e * 0.7f ? cut : 0f;
                bool holes = e < 0.014f, y = top || up;
                float ky = y ? k : 0f;
                Vector3 X1 = Vector3.right, Y1 = Vector3.up, Z1 = Vector3.forward;
                // the end, the long side, the top
                Face(X1, Z1, Y1, new Vector3(0f, top ? -0.071f : -0.068f, -fromSide), -c, -k, -b, -ky, top ? s_endHole : s_sideHole, top ? s_endFlat : s_sideFlat);
                Face(Z1, X1, Y1, new Vector3(-fromEnd, -0.068f, 0f), -a, -k, -b, -ky, s_sideHole, s_sideFlat);
                if (y) Face(Y1, X1, Z1, new Vector3(-fromEnd, 0f, -fromSide), -a, -k, -c, -k, s_topHole, s_topFlat);
                // the sides that look at the posts and rails stand out by a few millimetres; their corners are cut like the edges
                if (e < 0.006f)
                {
                    float inner = up && !top ? c : 0.05f;
                    Flat(Vector3.left, new Vector3(-a, -ky, 0f), new Vector3(-a, -b, 0f), new Vector3(-a, -b, -inner), new Vector3(-a, 0f, -inner), new Vector3(-a, 0f, -ky));
                    if (up && !top) s.Quad(new Vector3(0f, 0f, -c), new Vector3(-a, 0f, -c), new Vector3(-a, -b, -c), new Vector3(0f, -b, -c), Vector3.back);
                    Flat(Vector3.down, new Vector3(-k, -b, 0f), new Vector3(-a, -b, 0f), new Vector3(-a, -b, -c), new Vector3(0f, -b, -c), new Vector3(0f, -b, -k));
                }
                if (top && holes)
                {
                    Flat(Vector3.left, new Vector3(-a, -ky, 0f), new Vector3(-a, -0.03f, 0f), new Vector3(-a, -0.03f, -c), new Vector3(-a, 0f, -c), new Vector3(-a, 0f, -ky));
                    Flat(Vector3.back, new Vector3(-k, 0f, -c), new Vector3(-a, 0f, -c), new Vector3(-a, -0.03f, -c), new Vector3(0f, -0.03f, -c), new Vector3(0f, -k, -c));
                }
                // and the side towards the end rails and the door frame, which stand back from the end
                if (e < 0.006f && !(up && !top))
                {
                    float from = top && holes ? -0.03f : -ky;
                    s.Quad(new Vector3(0f, from, -c), new Vector3(-0.03f, from, -c), new Vector3(-0.03f, -b, -c), new Vector3(0f, -b, -c), Vector3.back);
                }
                // five corners, two of them the same where nothing is cut
                void Flat(Vector3 n, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 p4)
                {
                    s.Quad(p0, p1, p2, p3, n);
                    if ((p4 - p0).sqrMagnitude > 1e-8f && (p4 - p3).sqrMagnitude > 1e-8f) s.Tri(p0, p3, p4, n);
                }
                if (k <= 0f) continue;
                Edge(new Vector3(0f, -b, -k), new Vector3(0f, -ky, -k), new Vector3(-k, -ky, 0f), new Vector3(-k, -b, 0f), X1, X1, Z1, Z1);
                if (!y) continue;
                Edge(new Vector3(-a, -k, 0f), new Vector3(-k, -k, 0f), new Vector3(-k, 0f, -k), new Vector3(-a, 0f, -k), Z1, Z1, Y1, Y1);
                Edge(new Vector3(0f, -k, -c), new Vector3(0f, -k, -k), new Vector3(-k, 0f, -k), new Vector3(-k, 0f, -c), X1, X1, Y1, Y1);
                s.T(s.V(new Vector3(0f, -k, -k), X1, default), s.V(new Vector3(-k, 0f, -k), Y1, default), s.V(new Vector3(-k, -k, 0f), Z1, default));

                void Edge(Vector3 p, Vector3 q, Vector3 r, Vector3 t, Vector3 np, Vector3 nq, Vector3 nr, Vector3 nt)
                    => s.Q(s.V(p, np, new Vector2(p.x + p.z, p.y)), s.V(q, nq, new Vector2(q.x + q.z, q.y)), s.V(r, nr, new Vector2(r.x + r.z, r.y)), s.V(t, nt, new Vector2(t.x + t.z, t.y)));

                // one face with its hole at h (u, v from there): the rectangle u0..u1, v0..v1 is in casting metres along u and v
                void Face(Vector3 n, Vector3 u, Vector3 v, Vector3 h, float u0, float u1, float v0, float v1, Vector2[] hole, Vector2[] flat)
                {
                    float hu = Vector3.Dot(h, u), hv = Vector3.Dot(h, v);
                    u0 -= hu; u1 -= hu; v0 -= hv; v1 -= hv;
                    int V(Vector2 p, float depth) => s.V(h + u * p.x + v * p.y + n * depth, n, p);
                    Vector2 Corner(int m) => new Vector2(m == 0 || m == 3 ? u1 : u0, m < 2 ? v1 : v0);
                    int C(int m) => V(Corner(m), 0f);
                    bool deep = e < 0.003f;
                    if (!holes || !deep)
                    {
                        s.Q(C(0), C(1), C(2), C(3));
                        if (!holes) return;
                        // the hole as a dark shape on the face
                        s.Mat(DetailMat.DarkMetal);
                        int first = V(flat[0], 0.0015f);
                        for (int m = 1; m + 1 < flat.Length; m++) s.T(first, V(flat[m], 0.0015f), V(flat[m + 1], 0.0015f));
                        s.Mat(DetailMat.Host);
                        return;
                    }
                    int count = hole.Length;
                    // the face round the hole: every edge of the hole goes to the corner on its side
                    int Side(int m) { Vector2 q = hole[m] + hole[(m + 1) % count]; return q.y >= 0f ? (q.x >= 0f ? 0 : 1) : (q.x < 0f ? 2 : 3); }
                    for (int m = 0; m < count; m++)
                    {
                        int here = Side(m), before = Side((m + count - 1) % count);
                        s.T(C(here), V(hole[m], 0f), V(hole[(m + 1) % count], 0f));
                        for (int q = before; q != here; q = (q + 1) % 4) s.T(C(q), V(hole[m], 0f), C((q + 1) % 4));
                    }
                    const float depthIn = -0.024f;
                    for (int m = 0; m < count; m++)
                    {
                        Vector2 p = hole[m], q = hole[(m + 1) % count], g = q - p;
                        Vector3 inward = u * -g.y + v * g.x;
                        Vector3 W(Vector2 o, float d) => h + u * o.x + v * o.y + n * d;
                        s.Quad(W(p, 0f), W(q, 0f), W(q, depthIn), W(p, depthIn), inward);
                    }
                    s.Mat(DetailMat.DarkMetal);
                    int back = V(hole[0], depthIn);
                    for (int m = 1; m + 1 < count; m++) s.T(back, V(hole[m], depthIn), V(hole[m + 1], depthIn));
                    s.Mat(DetailMat.Host);
                }
            }
        }

        // ------------------------------------------------------------------------------------------------ doors

        private const float DoorFace = -0.030f, DoorBack = -0.066f, BarZ = -0.008f;

        /// <summary>One door leaf: x from the middle of the door to the post, y up, z out, 0 at the face of the castings.</summary>
        private static void Leaf(DetailSink s, float y0, float y1, float wide, ref DetailRng r, bool lap, bool sags)
        {
            const float face = DoorFace, back = DoorBack, frame = 0.075f, stile = 0.10f;
            float a = 0.006f, b = wide - 0.012f, v0 = y0 + 0.008f, v1 = y1 - 0.008f;
            Behind(s, y0, y1, wide);
            // the panel: ribs lie flat, one above the other; drawn turned, so that x of the wall is up
            var keep = s.At;
            s.At = keep * DetailSink.Matrix(Vector3.zero, Vector3.up, Vector3.right, Vector3.forward);
            var dents = r.Chance(0.75f) ? Dents(ref r, 1, 0.9f, 0.4f, 0.03f) : Array.Empty<Dent>();
            Ribs(s, v0 + frame * 0.9f, v1 - frame * 0.9f, a + 0.02f, b - 0.02f, face - 0.002f, 0.43f, 0.028f, 0.62f, 0.07f, dents);
            s.At = keep;
            float my = (v0 + v1) * 0.5f, mx = (a + b) * 0.5f, z = (face + back) * 0.5f, t = face - back;
            DetailKit.Box(s, new Vector3(a + stile * 0.5f, my, z), new Vector3(stile, v1 - v0, t), 0.004f, Faces.Back | Faces.Top | Faces.Bottom);
            DetailKit.Box(s, new Vector3(b - stile * 0.5f, my, z), new Vector3(stile, v1 - v0, t), 0.004f, Faces.Back | Faces.Top | Faces.Bottom);
            DetailKit.Box(s, new Vector3(mx, v0 + frame * 0.5f, z), new Vector3(b - a - stile * 2f + 0.01f, frame, t), 0f, Faces.Back | Faces.Ends);
            DetailKit.Box(s, new Vector3(mx, v1 - frame * 0.5f, z), new Vector3(b - a - stile * 2f + 0.01f, frame, t), 0f, Faces.Back | Faces.Ends);
            // the right leaf closes over the left one
            if (lap)
                for (int l = 0; l < s.Levels; l++)
                    if (s.Level(l) && s.Error(l) < 0.006f) DetailKit.One(s, l, new Vector3(a - 0.009f, my, face + 0.0035f), new Vector3(0.03f, v1 - v0 - 0.01f, 0.007f), Quaternion.identity, Faces.Back | Faces.Top | Faces.Bottom);
            // the rubber seal round the leaf
            s.Mat(DetailMat.DarkMetal);
            Gasket(s, a, b, v0, v1, sags);
            // two locking bars, 34 mm
            for (int i = 0; i < 2; i++)
            {
                float x = i == 0 ? BarA : BarB, turn = r.Range(1f, 4f) * (r.Chance(0.5f) ? 1f : -1f);
                DetailKit.Rod(s, new Vector3(x, y0 - 0.05f, BarZ), new Vector3(x, y1 + 0.045f, BarZ), 0.017f, false, 8);
                // handle; never quite level
                float hy = y0 + (i == 0 ? HandA : HandB), way = i == 0 ? 1f : -1f;
                Handle(s, x, hy, way, turn);
            }
            s.Mat(DetailMat.Host);
        }

        private const float HandleLong = 0.50f, HandleZ = 0.007f;

        /// <summary>Flat bar from a locking bar to its catch, the grip end bent out.</summary>
        private static void Handle(DetailSink s, float x, float y, float way, float turn)
        {
            float sin = Mathf.Sin(turn * Mathf.Deg2Rad), cos = Mathf.Cos(turn * Mathf.Deg2Rad);
            Vector3 At(float along, float z) => new Vector3(x + way * along * cos, y + way * along * sin, z);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                if (s.Error(l) > 0.006f)
                {
                    if (s.Error(l) < 0.037f) DetailKit.One(s, l, At(HandleLong * 0.5f, 0.016f), new Vector3(HandleLong, 0.034f, 0.011f), Quaternion.AngleAxis(turn, Vector3.forward), Faces.None);
                    continue;
                }
                Vector3 across = new Vector3(-sin, cos, 0f) * 0.02f, thick = Vector3.forward * 0.005f;
                Vector3[] path = { At(0f, HandleZ), At(HandleLong - 0.11f, HandleZ), At(HandleLong, HandleZ + 0.013f) };
                for (int i = 0; i < 2; i++)
                {
                    Vector3 p = path[i], q = path[i + 1], along = (q - p).normalized, out_ = Vector3.Cross(across, along).normalized;
                    if (out_.z < 0f) out_ = -out_;
                    s.Quad(p - across + thick, p + across + thick, q + across + thick, q - across + thick, out_);
                    s.Quad(p + across + thick, p + across - thick, q + across - thick, q + across + thick, across);
                    s.Quad(p - across + thick, p - across - thick, q - across - thick, q - across + thick, -across);
                    s.Quad(p - across - thick, p + across - thick, q + across - thick, q - across - thick, -out_);
                }
                Vector3 last = path[2], dir = (last - path[1]).normalized;
                s.Quad(last - across + thick, last + across + thick, last + across - thick, last - across - thick, dir);
            }
        }

        /// <summary>The rubber seal: a dark line 8 mm wide at the very edge of a leaf, over the gap.</summary>
        private static void Gasket(DetailSink s, float a, float b, float v0, float v1, bool sags)
        {
            const float z = DoorFace + 0.001f, over = 0.006f, on = 0.002f;
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l) || s.Error(l) > 0.006f) continue;
                void Run(float x0, float y0, float x1, float y1) => s.Quad(new Vector3(x0, y0, z), new Vector3(x1, y0, z), new Vector3(x1, y1, z), new Vector3(x0, y1, z), Vector3.forward);
                Run(a - over, v0, a + on, v1);
                Run(b - on, v0, b + over, v1);
                Run(a, v1 - on, b, v1 + over);
                if (!sags) Run(a, v0 - over, b, v0 + on);
                else
                {
                    // a run that has come out of its groove at the hinge corner
                    Run(a, v0 - over, b - 0.22f, v0 + on);
                    s.Quad(new Vector3(b - 0.22f, v0 - over, z), new Vector3(b, v0 - 0.022f, z), new Vector3(b, v0 - 0.012f, z), new Vector3(b - 0.22f, v0 + on, z), Vector3.forward);
                }
            }
        }

        /// <summary>The dark gap and seal behind a leaf.</summary>
        private static void Behind(DetailSink s, float y0, float y1, float wide)
        {
            s.Mat(DetailMat.DarkMetal);
            for (int l = 0; l < s.Levels; l++)
                if (s.Level(l) && l < 4) s.Quad(new Vector3(0f, y0 - 0.01f, -0.068f), new Vector3(wide + 0.01f, y0 - 0.01f, -0.068f), new Vector3(wide + 0.01f, y1 + 0.01f, -0.068f), new Vector3(0f, y1 + 0.01f, -0.068f), Vector3.forward);
            s.Mat(DetailMat.Host);
        }

        private const float BarA = 0.22f, BarB = 0.86f, HandA = 0.80f, HandB = 1.07f;

        /// <summary>Guides, cams, keepers, hubs and catches of the locking bars, hinges and the marking plates.</summary>
        private static void Small(DetailSink s, float y0, float y1, float wide, bool leaf, bool plates, bool bent)
        {
            float v0 = y0 + 0.008f, v1 = y1 - 0.008f;
            var tongue = new Vector2[6];
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l);
                bool near = e < 0.003f;
                s.Mat(DetailMat.DarkMetal);
                for (int i = 0; i < 2 && leaf; i++)
                {
                    float x = i == 0 ? BarA : BarB, hy = y0 + (i == 0 ? HandA : HandB), way = i == 0 ? 1f : -1f;
                    s.Mat(DetailMat.Host);
                    for (int k = 0; k < 4; k++)
                    {
                        float y = Mathf.Lerp(v0 + 0.16f, v1 - 0.16f, k / 3f);
                        if (!near) { DetailKit.One(s, l, new Vector3(x, y, -0.007f), new Vector3(0.078f, 0.05f, 0.044f), Quaternion.identity, Faces.Back); continue; }
                        // base plate on the door and a half ring over the bar
                        DetailKit.One(s, l, new Vector3(x, y, -0.026f), new Vector3(0.10f, 0.056f, 0.008f), Quaternion.identity, Faces.Back);
                        Saddle(s, x, y, 2);
                    }
                    s.Mat(DetailMat.DarkMetal);
                    // cams on the ends of the bar, hooked behind keepers on the header and the sill
                    for (int k = 0; k < 2; k++)
                    {
                        float y = k == 0 ? y0 - 0.045f : y1 + 0.04f, to = k == 0 ? 1f : -1f;
                        if (!near)
                        {
                            DetailKit.One(s, l, new Vector3(x + 0.012f, y, 0.006f), new Vector3(0.062f, 0.036f, 0.034f), Quaternion.identity, Faces.Back);
                            DetailKit.One(s, l, new Vector3(x + 0.04f, y - to * 0.004f, -0.004f), new Vector3(0.07f, 0.05f, 0.02f), Quaternion.identity, Faces.Back);
                            continue;
                        }
                        DetailKit.One(s, l, new Vector3(x, y, BarZ), new Vector3(0.044f, 0.028f, 0.042f), Quaternion.identity, Faces.Back);
                        // the hooked tongue
                        tongue[0] = new Vector2(x, y - 0.012f * to); tongue[1] = new Vector2(x + 0.086f, y - 0.012f * to);
                        tongue[2] = new Vector2(x + 0.086f, y + 0.03f * to); tongue[3] = new Vector2(x + 0.058f, y + 0.03f * to);
                        tongue[4] = new Vector2(x + 0.058f, y + 0.011f * to); tongue[5] = new Vector2(x, y + 0.011f * to);
                        Plate(s, tongue, 0.004f, 0.022f);
                        // the keeper is painted over with the door: two cheeks round the slot
                        s.Mat(DetailMat.Host);
                        DetailKit.One(s, l, new Vector3(x - 0.04f, y, 0.006f), new Vector3(0.028f, 0.058f, 0.028f), Quaternion.identity, Faces.Back);
                        DetailKit.One(s, l, new Vector3(x + 0.062f, y - to * 0.006f, -0.001f), new Vector3(0.036f, 0.05f, 0.014f), Quaternion.identity, Faces.Back);
                        s.Mat(DetailMat.DarkMetal);
                    }
                    // the hub of the handle
                    DetailKit.One(s, l, new Vector3(x, hy, BarZ), new Vector3(0.05f, 0.08f, 0.044f), Quaternion.identity, Faces.Back);
                    // the catch that holds the far end of the handle: a painted plate and a staple over the bar
                    float cx = x + way * 0.45f;
                    Quaternion q = bent && i == 1 ? Quaternion.AngleAxis(8f, Vector3.forward) : Quaternion.identity;
                    s.Mat(DetailMat.Host);
                    DetailKit.One(s, l, new Vector3(cx, hy, -0.028f), new Vector3(0.06f, 0.09f, 0.008f), q, Faces.Back);
                    s.Mat(DetailMat.DarkMetal);
                    if (!near) { if (e < 0.012f) DetailKit.One(s, l, new Vector3(cx, hy, 0.004f), new Vector3(0.016f, 0.05f, 0.026f), q, Faces.Back); continue; }
                    Staple(s, new Vector3(cx, hy, 0f), q);
                }
                // hinges: barrel on the post edge with a lug above and below, a strap across onto the leaf
                for (int k = 0; k < 4; k++)
                {
                    float y = Mathf.Lerp(v0 + 0.13f, v1 - 0.13f, k / 3f), x = wide - 0.002f, z = -0.004f;
                    s.Mat(DetailMat.Host);
                    if (near)
                    {
                        Cylinder(s, new Vector3(x, y - 0.05f, z), new Vector3(x, y + 0.05f, z), 0.015f, 6, 0);
                        for (int m = -1; m < 2; m += 2) DetailKit.One(s, l, new Vector3(x, y + m * 0.0585f, z), new Vector3(0.036f, 0.017f, 0.036f), Quaternion.AngleAxis(45f, Vector3.up), Faces.None);
                        if (leaf) Strap(s, wide, y);
                    }
                    else
                    {
                        Cylinder(s, new Vector3(wide - 0.004f, y - 0.05f, z), new Vector3(wide - 0.004f, y + 0.05f, z), 0.013f, 4);
                        if (leaf) DetailKit.One(s, l, new Vector3(wide - 0.07f, y, -0.021f), new Vector3(0.13f, 0.062f, 0.018f), Quaternion.identity, Faces.Back | Faces.Right);
                    }
                }
                if (!plates || !leaf) continue;
                // the plates with the numbers, on the left leaf: each on the flat of a rib, 10 mm proud of it
                s.Mat(DetailMat.Host);
                float grow = e > 0.006f ? 0.02f : 0f;
                DetailKit.One(s, l, new Vector3(0.54f, 0.45f, -0.028f), new Vector3(0.28f + grow, 0.18f + grow, 0.012f), Quaternion.identity, Faces.Back);
                DetailKit.One(s, l, new Vector3(0.53f, 0.02f, -0.028f), new Vector3(0.16f + grow, 0.10f, 0.012f), Quaternion.identity, Faces.Back);
                // stamped lettering: short words in heavy rows
                if (near)
                {
                    s.Mat(DetailMat.DarkMetal);
                    Word(0.425f, 0.470f, 0.480f); Word(0.485f, 0.505f, 0.480f); Word(0.530f, 0.650f, 0.480f);
                    Word(0.425f, 0.525f, 0.435f); Word(0.550f, 0.595f, 0.435f);
                    Word(0.425f, 0.450f, 0.390f); Word(0.465f, 0.490f, 0.390f); Word(0.520f, 0.610f, 0.390f);
                    Word(0.470f, 0.530f, 0.030f); Word(0.545f, 0.590f, 0.030f);
                    Word(0.470f, 0.495f, -0.005f); Word(0.515f, 0.580f, -0.005f);
                    Edge(0.54f, 0.45f, 0.14f, 0.09f); Edge(0.53f, 0.02f, 0.08f, 0.05f);
                }
                // the pressed edge of a plate, a dark line round its face
                void Edge(float cx, float cy, float hx, float hy)
                {
                    const float w = 0.006f;
                    Bar(cx - hx, cx + hx, cy - hy, cy - hy + w); Bar(cx - hx, cx + hx, cy + hy - w, cy + hy);
                    Bar(cx - hx, cx - hx + w, cy - hy + w, cy + hy - w); Bar(cx + hx - w, cx + hx, cy - hy + w, cy + hy - w);
                }
                void Bar(float x0, float x1, float y0, float y1) => s.Quad(new Vector3(x0, y0, -0.0215f), new Vector3(x1, y0, -0.0215f), new Vector3(x1, y1, -0.0215f), new Vector3(x0, y1, -0.0215f), Vector3.forward);
                void Word(float x0, float x1, float y) => s.Quad(new Vector3(x0, y, -0.021f), new Vector3(x1, y, -0.021f), new Vector3(x1, y + 0.022f, -0.021f), new Vector3(x0, y + 0.022f, -0.021f), Vector3.forward);
            }
        }

        /// <summary>A hinge strap, tapered, on the face of the leaf; its outer end steps out over the door seat to the barrel.</summary>
        private static void Strap(DetailSink s, float wide, float y)
        {
            const float z0 = DoorFace, z1 = DoorFace + 0.01f, z2 = -0.002f, h = 0.03f, tip = 0.014f;
            float x0 = wide - 0.16f, x1 = wide - 0.044f, x2 = wide - 0.030f, x3 = wide - 0.006f;
            s.Quad(new Vector3(x0, y - tip, z1), new Vector3(x1, y - h, z1), new Vector3(x1, y + h, z1), new Vector3(x0, y + tip, z1), Vector3.forward);
            s.Quad(new Vector3(x0, y - tip, z0), new Vector3(x0, y + tip, z0), new Vector3(x0, y + tip, z1), new Vector3(x0, y - tip, z1), Vector3.left);
            for (int m = -1; m < 2; m += 2)
            {
                Vector3 up = new Vector3(0f, m, 0f);
                s.Quad(new Vector3(x0, y + m * tip, z0), new Vector3(x1, y + m * h, z0), new Vector3(x1, y + m * h, z1), new Vector3(x0, y + m * tip, z1), up);
                // the side of the knuckle
                s.Quad(new Vector3(x1, y + m * h, z0), new Vector3(x3, y + m * h, z0), new Vector3(x3, y + m * h, z2), new Vector3(x2, y + m * h, z2), up);
            }
            s.Quad(new Vector3(x1, y - h, z1), new Vector3(x2, y - h, z2), new Vector3(x2, y + h, z2), new Vector3(x1, y + h, z1), new Vector3(x1 - x2 + (z1 - z2), 0f, x2 - x1).normalized);
            s.Quad(new Vector3(x2, y - h, z2), new Vector3(x3, y - h, z2), new Vector3(x3, y + h, z2), new Vector3(x2, y + h, z2), Vector3.forward);
        }

        /// <summary>A narrow loop of flat steel from the catch plate over the end of a handle: the handle fills it.</summary>
        private static void Staple(DetailSink s, Vector3 c, Quaternion q)
        {
            const float z0 = -0.024f, z1 = 0.026f, y = 0.028f, w = 0.008f;
            void Face(Vector3 n, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3) => s.Quad(c + q * p0, c + q * p1, c + q * p2, c + q * p3, q * n);
            Face(Vector3.forward, new Vector3(-w, -y, z1), new Vector3(w, -y, z1), new Vector3(w, y, z1), new Vector3(-w, y, z1));
            for (int m = -1; m < 2; m += 2)
            {
                Face(new Vector3(0f, m, 0f), new Vector3(-w, m * y, z0), new Vector3(w, m * y, z0), new Vector3(w, m * y, z1), new Vector3(-w, m * y, z1));
                Face(new Vector3(m, 0f, 0f), new Vector3(m * w, -y, z0), new Vector3(m * w, y, z0), new Vector3(m * w, y, z1), new Vector3(m * w, -y, z1));
            }
        }

        /// <summary>A flat shape in x and y from z0 to z1, seen from +z: its face and its edges, no back.</summary>
        private static void Plate(DetailSink s, Vector2[] p, float z0, float z1)
        {
            float area = 0f;
            for (int i = 0; i < p.Length; i++) { Vector2 o = p[(i + 1) % p.Length]; area += p[i].x * o.y - o.x * p[i].y; }
            var q = (Vector2[])p.Clone();
            // anticlockwise, so that the edges face out
            if (area < 0f) Array.Reverse(q);
            var t = DetailKit.Triangulate(q);
            for (int i = 0; i < t.Count; i += 3)
                s.T(V(t[i]), V(t[i + 1]), V(t[i + 2]));
            int V(int k) => s.V(new Vector3(q[k].x, q[k].y, z1), Vector3.forward, q[k]);
            for (int i = 0; i < q.Length; i++)
            {
                Vector2 a = q[i], b = q[(i + 1) % q.Length], g = b - a;
                s.Quad(new Vector3(a.x, a.y, z0), new Vector3(b.x, b.y, z0), new Vector3(b.x, b.y, z1), new Vector3(a.x, a.y, z1), new Vector3(g.y, -g.x, 0f));
            }
        }

        /// <summary>A round bar along y from a up to b. <paramref name="ends"/>: 1 closes the lower end, 2 the upper, 3 both.</summary>
        private static void Cylinder(DetailSink s, Vector3 a, Vector3 b, float radius, int sides, int ends = 3)
        {
            for (int k = 0; k < sides; k++)
            {
                float w0 = (k + 0.5f) * Mathf.PI * 2f / sides, w1 = (k + 1.5f) * Mathf.PI * 2f / sides;
                Vector3 n0 = new Vector3(Mathf.Sin(w0), 0f, Mathf.Cos(w0)), n1 = new Vector3(Mathf.Sin(w1), 0f, Mathf.Cos(w1));
                s.Q(s.V(a + n0 * radius, n0, new Vector2(w0 * radius, a.y)), s.V(a + n1 * radius, n1, new Vector2(w1 * radius, a.y)),
                    s.V(b + n1 * radius, n1, new Vector2(w1 * radius, b.y)), s.V(b + n0 * radius, n0, new Vector2(w0 * radius, b.y)));
            }
            for (int end = 0; end < 2; end++)
            {
                if ((ends & (1 << end)) == 0) continue;
                Vector3 c = end == 0 ? a : b, n = end == 0 ? Vector3.down : Vector3.up;
                int P(int k) { float w = (k + 0.5f) * Mathf.PI * 2f / sides; Vector3 o = new Vector3(Mathf.Sin(w), 0f, Mathf.Cos(w)) * radius; return s.V(c + o, n, new Vector2(o.x, o.z)); }
                for (int k = 1; k + 1 < sides; k++) s.T(P(0), P(k), P(k + 1));
            }
        }

        /// <summary>The half ring of a bar guide: from the plate, over the bar, back to the plate.</summary>
        private static void Saddle(DetailSink s, float x, float y, int parts)
        {
            const float out_ = 0.027f, foot = -0.022f, tall = 0.02f;
            Vector2 P(int i)
            {
                if (i == 0) return new Vector2(x + out_, foot);
                if (i == parts + 2) return new Vector2(x - out_, foot);
                float w = Mathf.PI * (i - 1) / parts;
                return new Vector2(x + Mathf.Cos(w) * out_, BarZ + Mathf.Sin(w) * out_);
            }
            int n = parts + 3;
            for (int i = 0; i + 1 < n; i++)
            {
                Vector2 a = P(i), b = P(i + 1), g = b - a;
                s.Quad(new Vector3(a.x, y - tall, a.y), new Vector3(b.x, y - tall, b.y), new Vector3(b.x, y + tall, b.y), new Vector3(a.x, y + tall, a.y), new Vector3(g.y, 0f, -g.x));
            }
            for (int m = -1; m < 2; m += 2)
            {
                int V(int i) { Vector2 p = P(i); return s.V(new Vector3(p.x, y + m * tall, p.y), new Vector3(0f, m, 0f), p); }
                for (int i = 1; i + 1 < n; i++) s.T(V(0), V(i), V(i + 1));
            }
        }

        /// <summary>The head of a small bolt: four faces to a point.</summary>
        private static void Stud(DetailSink s, Vector3 at, float half)
        {
            Vector3 tip = at + Vector3.forward * (half * 0.8f);
            for (int k = 0; k < 4; k++)
            {
                float w0 = k * Mathf.PI * 0.5f + 0.4f, w1 = w0 + Mathf.PI * 0.5f, wm = w0 + Mathf.PI * 0.25f;
                s.Tri(at + new Vector3(Mathf.Cos(w0), Mathf.Sin(w0), 0f) * half, at + new Vector3(Mathf.Cos(w1), Mathf.Sin(w1), 0f) * half, tip, new Vector3(Mathf.Cos(wm), Mathf.Sin(wm), 1f));
            }
        }

        /// <summary>The leaf is gone: sawn boards and two uprights close the hole.</summary>
        private static void Boards(DetailSink s, float y0, float y1, float wide, int seed)
        {
            Behind(s, y0, y1, wide);
            s.Mat(DetailMat.Wood);
            var r = new DetailRng(seed, 31);
            float y = y0 + 0.004f;
            int n = 0, split = r.Int(3, 8), short1 = r.Int(0, 4), short2 = r.Int(6, 10);
            var rows = new List<float>(14);
            while (y < y1 - 0.06f && n < 14)
            {
                float w = Mathf.Min(r.Range(0.17f, 0.25f), y1 - y - 0.004f), tilt = r.Bell() * 0.006f, gap = r.Range(0.004f, 0.014f);
                float z = -0.040f + r.Range(-0.004f, 0.004f), end = r.Range(0f, 0.02f), rough = 0.004f;
                if (n == short1 || n == short2) { end = r.Range(0.035f, 0.06f); rough = 0.045f; }
                float mid = y + w * 0.5f, far = wide - 0.006f - end;
                if (n == split)
                {
                    // split from the outer end: two halves that part a little
                    float half = (w - gap) * 0.5f;
                    DetailKit.Board(s, new Vector3(0.004f, mid - half * 0.5f - tilt, z), new Vector3(far, mid - half * 0.5f + tilt - 0.004f, z), half, 0.024f, Vector3.forward, seed + 50 + n, 0.004f, 0f);
                    DetailKit.Board(s, new Vector3(0.004f, mid + half * 0.5f - tilt, z), new Vector3(far - 0.03f, mid + half * 0.5f + tilt + 0.006f, z - 0.003f), half - 0.002f, 0.024f, Vector3.forward, seed + 150 + n, 0.04f, 0f);
                }
                else DetailKit.Board(s, new Vector3(0.004f, mid - tilt, z), new Vector3(far, mid + tilt, z), w - gap, 0.024f, Vector3.forward, seed + 50 + n, rough, 0f);
                rows.Add(mid);
                y += w; n++;
            }
            float uz = -0.014f;
            var feet = new float[2]; var heads = new float[2];
            for (int i = 0; i < 2; i++)
            {
                feet[i] = 0.16f + i * 0.74f + r.Range(-0.02f, 0.02f); heads[i] = 0.18f + i * 0.71f + r.Range(-0.03f, 0.03f);
                DetailKit.Board(s, new Vector3(feet[i], y0 + 0.05f + i * 0.05f, uz), new Vector3(heads[i], y1 - 0.06f, uz), 0.10f, 0.024f, Vector3.forward, seed + 90 + i, 0.02f, 0.002f);
            }
            // nail heads where the uprights cross the boards
            s.Mat(DetailMat.DarkMetal);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l) || s.Error(l) > 0.003f) continue;
                for (int i = 0; i < 2; i++)
                    foreach (float row in rows)
                    {
                        float t = Mathf.InverseLerp(y0 + 0.05f + i * 0.05f, y1 - 0.06f, row), x = Mathf.Lerp(feet[i], heads[i], t);
                        if (t <= 0.02f || t >= 0.98f) continue;
                        Stud(s, new Vector3(x + r.Range(-0.025f, 0.025f), row + r.Range(-0.02f, 0.02f), uz + 0.012f), 0.007f);
                    }
            }
            s.Mat(DetailMat.Host);
        }

        /// <summary>From below: the painted floor, the cross members with their flanges and the two fork tunnels.</summary>
        private static void Under(DetailSink s, float X, float Y, float Z)
        {
            s.Mat(DetailMat.Host);
            const float mid = 1.025f, half = 0.18f;
            float x = X - 0.05f, z = Z - 0.05f, y = -Y + 0.038f, foot = -Y + 0.008f;
            // the walls of the tunnels hang just below the floor; inside they run between the mouths in the side rails
            float low = -Y + 0.022f, rail = Z - 0.058f;
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                void Flat(float x0, float x1, float v, float w) => s.Quad(new Vector3(x0, v, -w), new Vector3(x1, v, -w), new Vector3(x1, v, w), new Vector3(x0, v, w), Vector3.down);
                Flat(-x, -mid - half, y, z); Flat(-mid + half, mid - half, y, z); Flat(mid + half, x, y, z);
                for (int k = -1; k < 2; k += 2)
                {
                    float x0 = k * mid - half - 0.004f, x1 = k * mid + half + 0.004f;
                    Flat(x0, x1, low, rail);
                    if (l <= 2)
                    {
                        // the inside of the tunnel between the two stretches that the sides draw
                        float u0 = k * mid - half, u1 = k * mid + half, p0 = -Y + 0.026f, p1 = -Y + 0.141f, w = Z - 0.30f;
                        s.Mat(DetailMat.DarkMetal);
                        s.Quad(new Vector3(u0, p0, -w), new Vector3(u1, p0, -w), new Vector3(u1, p0, w), new Vector3(u0, p0, w), Vector3.up);
                        s.Quad(new Vector3(u0, p1, -w), new Vector3(u1, p1, -w), new Vector3(u1, p1, w), new Vector3(u0, p1, w), Vector3.down);
                        s.Quad(new Vector3(u0, p0, -w), new Vector3(u0, p0, w), new Vector3(u0, p1, w), new Vector3(u0, p1, -w), Vector3.right);
                        s.Quad(new Vector3(u1, p0, -w), new Vector3(u1, p0, w), new Vector3(u1, p1, w), new Vector3(u1, p1, -w), Vector3.left);
                        s.Mat(DetailMat.Host);
                        s.Quad(new Vector3(x0, low, -rail), new Vector3(x0, low, rail), new Vector3(x0, y, rail), new Vector3(x0, y, -rail), Vector3.left);
                        s.Quad(new Vector3(x1, low, -rail), new Vector3(x1, low, rail), new Vector3(x1, y, rail), new Vector3(x1, y, -rail), Vector3.right);
                    }
                }
                for (int i = 0; i < 13; i++)
                {
                    float m = Mathf.Lerp(-x + 0.2f, x - 0.2f, i / 12f);
                    if (Mathf.Abs(Mathf.Abs(m) - mid) < half + 0.06f) continue;
                    Flat(m - 0.05f, m + 0.05f, foot, z);
                    if (l > 2) continue;
                    for (int e = -1; e < 2; e += 2)
                        s.Quad(new Vector3(m + e * 0.006f, foot, -z), new Vector3(m + e * 0.006f, foot, z), new Vector3(m + e * 0.006f, y, z), new Vector3(m + e * 0.006f, y, -z), new Vector3(e, 0f, 0f));
                }
            }
        }
    }
}
