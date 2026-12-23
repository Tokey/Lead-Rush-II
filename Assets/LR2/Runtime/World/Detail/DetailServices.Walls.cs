using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    internal sealed partial class DetailServices
    {
        /// <summary>One face of a building wall while it is drawn: x along it to the right of who looks at it, y up from the foot, z out of it.</summary>
        private sealed class Face
        {
            public readonly DetailWall W; public readonly DetailMap Map; public readonly DetailSink S; public readonly DetailHouse C;
            public readonly bool Out, Long;
            /// <summary>Middle and half length of the free face, floor in front of it, underside of the roof.</summary>
            public readonly float Mid, Half, Floor, Under;
            /// <summary>Top of an upper floor that reaches this face from inside, else the floor.</summary>
            public readonly float Upper;
            private readonly Matrix4x4 _to;
            private readonly List<Rect> _used = new List<Rect>(), _posts = new List<Rect>();

            public Face(DetailWall w, DetailHouse c, DetailMap map, DetailSink s, bool outside)
            {
                W = w; C = c; Map = map; S = s; Out = outside;
                _to = w.ToWorld * (outside ? DetailSink.Matrix(V(0f, 0f, w.Thick * 0.5f), X, Y, Z) : DetailSink.Matrix(V(w.Length, 0f, -w.Thick * 0.5f), -X, Y, -Z));
                Vector3 n = c.LocalDir(w.Outward);
                Long = Mathf.Abs(n.z) > 0.7f;
                Half = Long ? (outside ? c.Ox : c.Hx) : (outside ? c.Oz : c.Hz);
                Mid = At(new Vector3(n.x * c.Ox, 0f, n.z * c.Oz));
                float foot = w.World(0f, 0f, 0f).y;
                Under = c.Under - foot;
                Upper = Floor = (outside ? map.FloorAt(World(Mid, 0.3f, 0.5f)) : c.Floor) - foot;
                if (!outside) for (int i = -4; i <= 4; i++) Upper = Mathf.Max(Upper, map.FloorAt(World(Mid + Half * 0.23f * i, Under - 1.5f, 0.3f)) - foot);
            }
            public Vector3 World(float x, float y, float z) => _to.MultiplyPoint3x4(V(x, y, z));
            /// <summary>x of a point of the house on this face.</summary>
            public float At(Vector3 house) { float x = C.On(W, house).x; return Out ? x : W.Length - x; }
            private Rect Line(Rect r) => Out ? r : Rect.MinMaxRect(W.Length - r.xMax, r.yMin, W.Length - r.xMin, r.yMax);
            public void Use(Rect r) => _used.Add(r);
            /// <summary>Post of the frame: what runs further out than 10 cm passes it.</summary>
            public void Post(Rect r) => _posts.Add(r);

            /// <summary>Is there bare wall, clear of openings with their lintels and shutters, of what was drawn before and of things in front?</summary>
            public bool Free(Rect r, float deep, bool take = true, float gap = 0.05f)
            {
                if (r.xMin < Mid - Half + 0.03f || r.xMax > Mid + Half - 0.03f || r.yMax > Under - 0.02f || !W.Free(Line(r), 0.04f)) return false;
                Rect q = Line(r);
                foreach (var o in W.Openings)
                {
                    float over = o.Kind == OpeningKind.Gate ? 0.75f : 0.32f;
                    if (q.xMax > o.Rect.xMin - 0.24f && q.xMin < o.Rect.xMax + 0.24f && q.yMax > o.Rect.yMin - 0.24f && q.yMin < o.Rect.yMax + over) return false;
                }
                foreach (var u in _used) if (r.xMax > u.xMin - gap && r.xMin < u.xMax + gap && r.yMax > u.yMin - gap && r.yMin < u.yMax + gap) return false;
                if (deep < 0.2f) foreach (var u in _posts) if (r.xMax > u.xMin && r.xMin < u.xMax && r.yMax > u.yMin && r.yMin < u.yMax) return false;
                // what stands out more than 6 cm needs headroom, also over stairs and upper floors
                if (deep > 0.11f)
                    for (int i = 0; i < 3; i++)
                    {
                        Vector3 p = World(Mathf.Lerp(r.xMin, r.xMax, i * 0.5f), r.yMin, Mathf.Min(deep, 0.25f));
                        float room = p.y - Map.FloorAt(p);
                        if (room > 0.12f && room < 2.21f) return false;
                    }
                Vector3 a = World(r.xMin, r.yMin, 0.03f), b = World(r.xMax, r.yMax, deep + 0.03f);
                if (Map.Blocked(new Bounds((a + b) * 0.5f, V(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y), Mathf.Abs(a.z - b.z))))) return false;
                if (take) _used.Add(r);
                return true;
            }

            /// <summary>A free place of this size, tried at random between the two heights; false if there is none.</summary>
            public bool Find(ref DetailRng rng, float wide, float high, float y0, float y1, float deep, out Vector2 at, int tries = 14)
            {
                for (int i = 0; i < tries; i++)
                {
                    at = P(Mid + rng.Range(-1f, 1f) * (Half - wide * 0.5f - 0.3f), rng.Range(y0, y1));
                    if (Free(Around(at, wide, high), deep)) return true;
                }
                at = default;
                return false;
            }

            /// <summary>Begins a piece that the wall holds with this area.</summary>
            public void Begin(DetailMat mat, Rect r, float endsAt = 0f, bool shadow = false)
            {
                S.Begin(mat, shadow, endsAt, !Out);
                W.Fix(S, Line(r));
            }
        }
        private static Rect Around(Vector2 c, float w, float h) => Rect.MinMaxRect(c.x - w * 0.5f, c.y - h * 0.5f, c.x + w * 0.5f, c.y + h * 0.5f);

        /// <summary>Both faces of one side of a building.</summary>
        private static void Side(DetailWall w, DetailMap map, DetailSink s)
        {
            var c = DetailHouse.Of(map, w.Building);
            if (c == null || w.Length < 3f) return;
            int no = w.Building.Walls.IndexOf(w);
            for (int side = 0; side < 2; side++)
            {
                var f = new Face(w, c, map, s, side == 0);
                var rng = new DetailRng(c.Seed, 40 + no * 2 + side);
                s.AtWorld(w.ToWorld * (f.Out ? DetailSink.Matrix(V(0f, 0f, w.Thick * 0.5f), X, Y, Z) : DetailSink.Matrix(V(w.Length, 0f, -w.Thick * 0.5f), -X, Y, -Z)));
                Vector3 n = c.LocalDir(w.Outward);
                int k = n.z > 0f ? 1 : -1;
                if (f.Long && f.Out) foreach (float x in DetailRoofs.PipesAt(c, map, k)) { float a = f.At(V(x, 0f, k * c.Oz)); f.Use(Rect.MinMaxRect(a - 0.14f, 0f, a + 0.14f, 99f)); }
                if (f.Long && !f.Out && c.Steel) foreach (float x in DetailRoofs.Frames(c, map)) { float a = f.At(V(x, 0f, k * c.Hz)); f.Post(Rect.MinMaxRect(a - 0.2f, 0f, a + 0.2f, f.Under - 0.9f)); f.Use(Rect.MinMaxRect(a - 0.12f, f.Under - 1f, a + 0.12f, 99f)); }
                // lamps on this wall and their cables
                foreach (var lamp in map.Hosts)
                {
                    if (!WallLamp(lamp)) continue;
                    Vector3 p = DetailSink.Inverse(s.Host.ToWorld * s.At).MultiplyPoint3x4(lamp.Centre);
                    if (p.z < 0f || p.z > 0.4f || p.x < 0f || p.x > w.Length) continue;
                    f.Use(Rect.MinMaxRect(p.x - 0.55f, 0f, p.x + 0.55f, p.y + 0.25f));
                }
                if (c.Steel) { if (f.Out) HallOut(f, ref rng); else HallIn(f, ref rng, k); }
                else if (f.Out) HouseOut(f, ref rng, no); else HouseIn(f, ref rng, no);
            }
        }

        // ------------------------------------------------------------------------------------------------ halls

        private static void HallIn(Face f, ref DetailRng rng, int k)
        {
            // over the heads of those who stand on an upper floor
            float tray = Mathf.Max(f.Under - 1.18f, f.Upper + 2.28f);
            bool two = f.Upper > f.Floor + 2.5f;
            if (f.Long && k == ((f.C.Seed & 1) * 2 - 1))
            {
                Tray(f, tray, 0.2f, 0.2f, two, ref rng);
                if (f.Find(ref rng, 0.62f, 1.0f, f.Floor + 1.35f, f.Floor + 1.5f, 0.1f, out var b, 24)) Cabinet(f, b, tray, ref rng);
            }
            else if (f.Long) Lines(f, two ? f.Upper - 0.42f : f.Under - 1.3f, ref rng);
            else
            {
                float y = Mathf.Max(f.Under - 1.55f, f.Upper + 2.66f);
                if (f.Free(Around(P(f.Mid, y), 0.8f, 0.8f), 0.2f)) Fan(f, P(f.Mid, y), 0.72f, ref rng);
                for (int i = 0; i < 2; i++) if (f.Find(ref rng, 0.9f, 0.6f, f.Under - 1.9f, f.Under - 1.3f, 0.1f, out var l)) Vent(f, l, P(0.84f, 0.54f));
            }
            // sockets, and signs beside the doors
            for (int i = 0; i < 2; i++) if (f.Find(ref rng, 0.2f, 1.7f, f.Floor + 1.25f, f.Floor + 1.3f, 0.1f, out var p)) Outlet(f, P(p.x, f.Floor + 1.15f), f.Floor + 2.1f, i, ref rng, true);
            Signs(f, 2, ref rng);
        }

        private static void HallOut(Face f, ref DetailRng rng)
        {
            if (!f.Long)
            {
                float y = f.Under - 1.3f;
                for (int i = 0; i < 2; i++) if (f.Find(ref rng, 1.0f, 0.7f, f.Under - 1.7f, y, 0.1f, out var l)) Vent(f, l, P(0.94f, 0.64f));
                if (rng.Chance(0.6f) && f.Find(ref rng, 0.4f, f.Under - 2.6f, (f.Under + 2.4f) * 0.5f, (f.Under + 2.4f) * 0.5f + 0.01f, 0.8f, out var p, 24)) Flue(f, p.x, 2.7f);
            }
            else for (int i = 0; i < 2; i++) if (f.Find(ref rng, 0.6f, 0.45f, f.Under - 1.8f, f.Under - 0.9f, 0.1f, out var l)) Vent(f, l, P(0.54f, 0.4f));
            if (f.Find(ref rng, 0.34f, 2.4f, f.Floor + 1.9f, f.Floor + 1.95f, 0.1f, out var b)) Riser(f, b.x, f.Floor + 1.1f, f.Floor + 3.1f, ref rng);
            Signs(f, 2, ref rng);
        }

        /// <summary>Cable ladder on brackets with four cables, along the wall; a length hangs askew.</summary>
        private static void Tray(Face f, float y, float wide, float off, bool tight, ref DetailRng rng)
        {
            var s = f.S;
            float x0 = f.Mid - f.Half + 0.5f, x1 = f.Mid + f.Half - 0.5f, z0 = off - wide * 0.5f, z1 = off + wide * 0.5f;
            int n = Mathf.Max(1, Mathf.CeilToInt((x1 - x0) / 1.5f)), slack = rng.Int(1, Mathf.Max(2, n - 1));
            var wear = new DetailRng(f.C.Seed, 911 + (f.Out ? 1 : 0));
            bool before = false;
            for (int i = 0; i < n; i++)
            {
                float a = Mathf.Lerp(x0, x1, i / (float)n), b = Mathf.Lerp(x0, x1, (i + 1f) / n), m = (a + b) * 0.5f;
                bool gone = wear.Chance(0.125f), cross = wear.Chance(0.33f);
                bool free = f.Free(Rect.MinMaxRect(a + 0.06f, y - 0.05f, b - 0.06f, y + 0.12f), z1, false, 0f);
                if (!free) { before = false; continue; }
                f.Use(Rect.MinMaxRect(a, y - 0.08f, b, y + 0.12f));
                f.Begin(DetailMat.Paint, Rect.MinMaxRect(a + 0.1f, y - 0.1f, b - 0.1f, y + 0.1f));
                // side rails, flanges inward
                DetailKit.Bar(s, DetailSection.U(0.06f, 0.018f, 0.0025f, 0.0025f), V(a, y + 0.03f, z1), V(b, y + 0.03f, z1), Y);
                DetailKit.Bar(s, DetailSection.U(0.06f, 0.018f, 0.0025f, 0.0025f), V(b, y + 0.03f, z0), V(a, y + 0.03f, z0), Y);
                // slotted channel rungs
                for (int j = 0; j < 5; j++)
                {
                    float x = a + (b - a) * (j + 0.5f) / 5f;
                    if (gone && j == 1) continue;
                    Vector3 c = V(x, y + 0.017f, off);
                    Quaternion q = Quaternion.identity;
                    if (gone && j == 3) { q = Quaternion.AngleAxis(24f, X); c = V(x, y + 0.017f, z0) + q * V(0f, 0f, wide * 0.5f); }
                    for (int l = 0; l < s.Levels; l++)
                    {
                        if (s.Error(l) > 0.03f) continue;
                        if (l >= 2) { DetailKit.One(s, l, c - q * V(0f, 0.005f, 0f), V(0.03f, 0.012f, wide), q, DetailKit.Faces.Front | DetailKit.Faces.Back); continue; }
                        // no top, the ladder hangs over head height; the askew rung shows its top from further off
                        DetailKit.One(s, l, c, V(0.03f, 0.002f, wide), q, gone && j == 3 ? DetailKit.Faces.Front | DetailKit.Faces.Back : DetailKit.Faces.Front | DetailKit.Faces.Back | DetailKit.Faces.Top);
                        for (int e = -1; e <= 1; e += 2) DetailKit.One(s, l, c + q * V(e * 0.014f, -0.0085f, 0f), V(0.002f, 0.015f, wide), q, DetailKit.Faces.Front | DetailKit.Faces.Back | DetailKit.Faces.Top);
                    }
                }
                // splice plates over the joint
                if (before)
                    for (int e = -1; e <= 1; e += 2)
                    {
                        float z = off + e * (wide * 0.5f + 0.0103f);
                        Fine(s, V(a, y + 0.03f, z), V(0.2f, 0.044f, 0.003f), Quaternion.identity, e > 0 ? DetailKit.Faces.Back : DetailKit.Faces.Front);
                        if (e > 0) for (int k = -1; k <= 1; k += 2) Screw(s, V(a + k * 0.065f, y + 0.03f, z + 0.0015f), Z, 0.014f);
                    }
                // bracket: channel on the wall, gusset, arm, bolts, clamps
                DetailKit.Box(s, V(m, y - 0.035f, 0.011f), V(0.041f, 0.27f, 0.022f), 0.002f, DetailKit.Faces.Back);
                DetailKit.Slab(s, new[] { P(0f, 0f), P(0f, -0.09f), P(0.03f, -0.09f), P(z1 + 0.02f, -0.02f), P(z1 + 0.02f, 0f) }, 0.005f, V(m, y, 0f), Quaternion.LookRotation(-X, Y), 0f);
                DetailKit.Box(s, V(m, y - 0.0025f, (z1 + 0.02f) * 0.5f), V(0.036f, 0.005f, z1 + 0.02f), 0f);
                Screw(s, V(m, y + 0.06f, 0.022f), Z, 0.021f);
                Screw(s, V(m, y - 0.13f, 0.022f), Z, 0.021f);
                Fine(s, V(m, y + 0.003f, z1 + 0.012f), V(0.03f, 0.014f, 0.004f), Quaternion.identity);
                // slots in the web of the front rail
                s.Mat(DetailMat.DarkMetal);
                if (s.Level(0))
                    for (float x = a + 0.05f; x < b - 0.02f; x += 0.1f)
                    {
                        if (before && x < a + 0.11f) continue;
                        s.Quad(V(x - 0.013f, y + 0.024f, z1 + 0.0095f), V(x + 0.013f, y + 0.024f, z1 + 0.0095f), V(x + 0.013f, y + 0.036f, z1 + 0.0095f), V(x - 0.013f, y + 0.036f, z1 + 0.0095f), Z);
                    }
                float[] r = { 0.016f, 0.012f, 0.01f, 0.0075f };
                var over = new List<Vector3>();
                float cz = z0 + 0.022f;
                for (int j = 0; j < r.Length; j++)
                {
                    cz += r[j];
                    float way = Mathf.Sin(j * 2.4f + f.C.Seed % 7) * 0.006f, hang = i == slack && j == 3 && !tight ? 0.34f : 0f;
                    var path = new[] { V(a - 0.01f, y + 0.018f + r[j], cz), V(Mathf.Lerp(a, b, 0.3f), y + 0.018f + r[j] - hang * 0.75f, cz + way + (hang > 0f ? 0.075f : 0f)), V(Mathf.Lerp(a, b, 0.6f), y + 0.018f + r[j] - hang, cz - way + (hang > 0f ? 0.085f : 0f)), V(b + 0.01f, y + 0.018f + r[j], cz) };
                    DetailKit.Tube(s, path, r[j], 0f, !before, 5);
                    if (!(i == slack && j == 3 && !tight)) over.Add(V(0f, y + 0.021f + r[j] * 2f, cz));
                    cz += r[j] + 0.007f;
                }
                if (cross) DetailKit.Tube(s, new[] { V(a - 0.01f, y + 0.023f, z0 + 0.03f), V(Mathf.Lerp(a, b, 0.25f), y + 0.05f, z0 + 0.045f), V(Mathf.Lerp(a, b, 0.75f), y + 0.052f, z1 - 0.045f), V(b + 0.01f, y + 0.023f, z1 - 0.03f) }, 0.005f, 0f, !before, 5);
                // cable ties round the bundle at two rungs
                s.Mat(DetailMat.Paint);
                for (int k = 0; k < 2; k++)
                {
                    float x = a + (b - a) * (k == 0 ? 0.3f : 0.7f);
                    var tie = new List<Vector3> { V(x, y + 0.019f, over[0].z - 0.012f) };
                    foreach (var p in over) tie.Add(V(x, p.y, p.z));
                    tie.Add(V(x, y + 0.019f, over[over.Count - 1].z + 0.012f));
                    DetailKit.Tube(s, tie, 0.003f, 0f, false, 3);
                }
                s.End();
                before = true;
            }
        }

        /// <summary>Two service lines on brackets, with flanges, a valve and drops to the wall.</summary>
        private static void Lines(Face f, float y, ref DetailRng rng)
        {
            var s = f.S;
            float x0 = f.Mid - f.Half + 0.35f, x1 = f.Mid + f.Half - 0.35f;
            int n = Mathf.Max(2, Mathf.CeilToInt((x1 - x0) / 2f)), valve = rng.Int(1, n), broken = rng.Int(1, n);
            const float R = 0.057f, r = 0.024f, z = 0.19f, zs = 0.13f;
            float low = y - 0.24f;
            for (int i = 0; i < n; i++)
            {
                float a = Mathf.Lerp(x0, x1, i / (float)n), b = Mathf.Lerp(x0, x1, (i + 1f) / n), m = (a + b) * 0.5f;
                if (!f.Free(Rect.MinMaxRect(a + 0.06f, low - 0.05f, b - 0.06f, y + 0.1f), 0.28f, false, 0f)) continue;
                f.Use(Rect.MinMaxRect(a, low - 0.1f, b, y + 0.12f));
                var hold = Rect.MinMaxRect(a + 0.15f, low - 0.1f, b - 0.15f, y + 0.12f);
                f.Begin(DetailMat.Rust, hold);
                DetailKit.Rod(s, V(a, y, z), V(b, y, z), R, true, 12);
                if (i > 0 && (i & 1) == 0) for (int e = -1; e <= 1; e += 2) Collar(s, V(a + e * 0.001f + (e < 0 ? -0.016f : 0f), y, z), X, 0.1f, 0.016f, 4, e);
                if (i == 0 || i == n - 1) { float o = i == 0 ? a : b; Collar(s, V(o - (i == 0 ? 0.0f : 0.016f), y, z), X, 0.1f, 0.016f, 6, i == 0 ? 1 : -1); }
                s.End();
                if (i != broken)
                {
                    f.Begin(DetailMat.Paint, hold);
                    DetailKit.Rod(s, V(a, low, zs), V(b, low, zs), r, true, 9);
                    DetailKit.Lathe(s, V(m + 0.4f, low, zs), X, new[] { P(r, 0f), P(r + 0.006f, 0.001f), P(r + 0.006f, 0.05f), P(r, 0.051f) }, 10);
                    s.End();
                }
                // bracket: channel, two arms, bows over the lines
                f.Begin(DetailMat.DarkMetal, hold);
                DetailKit.Box(s, V(m, (y + low) * 0.5f - 0.03f, 0.012f), V(0.05f, 0.46f, 0.024f), 0.002f, DetailKit.Faces.Back);
                DetailKit.Bar(s, DetailSection.L(0.04f, 0.04f, 0.005f), V(m, y - R - 0.041f, 0.02f), V(m, y - R - 0.041f, z + 0.09f), Y);
                DetailKit.Bar(s, DetailSection.L(0.03f, 0.03f, 0.004f), V(m, low - r - 0.031f, 0.02f), V(m, low - r - 0.031f, zs + 0.05f), Y);
                DetailKit.Tube(s, new[] { V(m, y - R - 0.03f, z - R - 0.005f), V(m, y + R * 0.4f, z - R - 0.005f), V(m, y + R + 0.005f, z - R * 0.4f), V(m, y + R + 0.005f, z + R * 0.4f), V(m, y + R * 0.4f, z + R + 0.005f), V(m, y - R - 0.03f, z + R + 0.005f) }, 0.005f, 0f, false, 4);
                Screw(s, V(m, y + 0.1f, 0.024f), Z, 0.0245f); Screw(s, V(m, low - 0.12f, 0.024f), Z, 0.0245f);
                if (i == valve)
                {
                    float v = a + (b - a) * 0.26f;
                    Collar(s, V(v - 0.12f, y, z), X, 0.1f, 0.018f, 4, -1); Collar(s, V(v + 0.102f, y, z), X, 0.1f, 0.018f, 4, 1);
                    DetailKit.Lathe(s, V(v - 0.105f, y, z), X, new[] { P(0.06f, 0f), P(0.068f, 0.05f), P(0.09f, 0.08f), P(0.09f, 0.13f), P(0.068f, 0.16f), P(0.06f, 0.21f) }, 16);
                    DetailKit.Lathe(s, V(v, y, z), -Y, new[] { P(0.055f, 0f), P(0.055f, 0.13f), P(0.075f, 0.135f), P(0.075f, 0.155f), P(0.03f, 0.165f), P(0.022f, 0.23f), P(0.011f, 0.24f), P(0.011f, 0.31f), P(0f, 0.31f) }, 14);
                    Wheel(s, V(v, y - 0.285f, z), 0.11f);
                }
                s.End();
                // drop of the small line into the wall
                if (i == (valve + 1) % n && i != broken && f.Free(Rect.MinMaxRect(m + 0.35f, 2.5f, m + 0.5f, low - 0.12f), 0.2f))
                {
                    f.Begin(DetailMat.Paint, Rect.MinMaxRect(m + 0.35f, Mathf.Max(2.5f, low - 1.3f), m + 0.5f, low - 0.12f));
                    float d = Mathf.Max(2.5f, low - 1.2f);
                    DetailKit.Tube(s, new[] { V(m + 0.425f, low, zs), V(m + 0.425f, d, zs), V(m + 0.425f, d, -0.03f) }, r * 0.8f, 0.05f, false, 12);
                    DetailKit.Drum(s, V(m + 0.425f, d, 0.001f), Z, 0.045f, 0.006f, 0.002f, 14, false);
                    s.End();
                }
            }
        }

        /// <summary>Flange with screw heads on the side that shows (-1, 1) or on both (0), a fifth of the triangles of the one in the kit.</summary>
        private static void Collar(DetailSink s, Vector3 at, Vector3 axis, float r, float thick, int bolts, int face = 0)
        {
            DetailKit.Lathe(s, at, axis, new[] { P(r * 0.55f, 0f), P(r - 0.002f, 0f), P(r, 0.002f), P(r, thick - 0.002f), P(r - 0.002f, thick), P(r * 0.55f, thick) }, 12);
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? X : Y), v = Vector3.Cross(axis, u);
            for (int i = 0; i < bolts; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / bolts; Vector3 p = at + (u * Mathf.Cos(a) + v * Mathf.Sin(a)) * (r * 0.79f);
                if (face <= 0) Screw(s, p, -axis, 0.024f);
                if (face >= 0) Screw(s, p + axis * thick, axis, 0.024f);
            }
        }

        /// <summary>Hand wheel that looks down: rim, spokes, hub.</summary>
        private static void Wheel(DetailSink s, Vector3 c, float r)
        {
            var p = new Vector3[12];
            for (int i = 0; i < 12; i++) { float a = i * Mathf.PI / 6f; p[i] = c + V(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r); }
            DetailKit.Tube(s, p, 0.009f, 0f, false, 7, true);
            for (int i = 0; i < 3; i++) { float a = i * Mathf.PI / 3f + 0.3f; Vector3 d = V(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r); DetailKit.Rod(s, c - d, c + d, 0.0055f, false, 5); }
            DetailKit.Drum(s, c - Y * 0.012f, Y, 0.022f, 0.024f, 0.003f, 10);
        }

        /// <summary>Plain box at the two near levels only: everything small that must not cost anything further off.</summary>
        private static void Fine(DetailSink s, Vector3 c, Vector3 size, Quaternion q, DetailKit.Faces skip = DetailKit.Faces.Back)
        {
            for (int l = 0; l < 2 && l < s.Levels; l++) DetailKit.One(s, l, c, size, q, skip);
        }

        /// <summary>Raised flat bar round a rectangle, outer size w by h, from z0 to z1.</summary>
        private static void Rim(DetailSink s, float x, float y, float w, float h, float bar, float z0, float z1)
        {
            float z = (z0 + z1) * 0.5f, d = z1 - z0;
            for (int e = -1; e <= 1; e += 2)
            {
                Fine(s, V(x, y + e * (h - bar) * 0.5f, z), V(w, bar, d), Quaternion.identity);
                // its ends butt against the two level bars
                Fine(s, V(x + e * (w - bar) * 0.5f, y, z), V(bar, h - bar * 2f, d), Quaternion.identity, DetailKit.Faces.Back | DetailKit.Faces.Top | DetailKit.Faces.Bottom);
            }
        }

        /// <summary>Switch cabinet on wall lugs, with a set back door, and conduits through glands up to the tray.</summary>
        private static void Cabinet(Face f, Vector2 at, float top, ref DetailRng rng)
        {
            var s = f.S;
            const float w = 0.56f, h = 0.84f;
            var wear = new DetailRng(f.C.Seed, 300 + (int)(at.x * 17f));
            bool two = wear.Chance(0.5f), lean = wear.Chance(0.4f);
            float x = at.x, y = at.y, up = y + h * 0.5f;
            f.Begin(DetailMat.Paint, Around(at, w + 0.02f, h + 0.06f));
            // lugs
            for (int e = -1; e <= 1; e += 2)
                for (int k = -1; k <= 1; k += 2)
                    DetailKit.Box(s, V(x + e * 0.235f, y + k * (h * 0.5f + 0.011f), 0.004f), V(0.038f, 0.034f, 0.004f), 0f, DetailKit.Faces.Back);
            DetailKit.Box(s, V(x, y, 0.023f), V(w, h, 0.034f), 0.004f);
            // drip hood over the front
            DetailKit.Box(s, V(x, up + 0.0015f, 0.045f), V(w + 0.02f, 0.004f, 0.023f), 0f);
            Fine(s, V(x, up - 0.0045f, 0.055f), V(w + 0.02f, 0.01f, 0.003f), Quaternion.identity);
            // door, 3 mm off the box
            Quaternion lay = lean ? Quaternion.AngleAxis(0.5f, Z) : Quaternion.identity;
            DetailKit.Box(s, V(x, y, 0.0465f), V(w - 0.028f, h - 0.028f, 0.007f), lay, 0.002f);
            Rim(s, x, y, w - 0.06f, h - 0.06f, 0.012f, 0.0495f, 0.053f);
            // pressed vent slots: hoods
            for (int i = 0; i < 7; i++) Fine(s, V(x, y - 0.215f - i * 0.02f, 0.0525f), V(0.226f, 0.0065f, 0.004f), Quaternion.AngleAxis(-25f, X));
            // label plate and breaker window
            Fine(s, V(x, y + 0.29f, 0.0508f), V(0.13f, 0.062f, 0.002f), Quaternion.identity);
            Rim(s, x, y - 0.075f, 0.19f, 0.096f, 0.012f, 0.05f, 0.056f);
            s.Mat(DetailMat.DarkMetal);
            // gasket seen in the gap
            Fine(s, V(x, y, 0.0415f), V(w - 0.036f, h - 0.036f, 0.0032f), Quaternion.identity, DetailKit.Faces.Back | DetailKit.Faces.Front);
            for (int i = 0; i < 7; i++) Fine(s, V(x, y - 0.22f - i * 0.02f, 0.0505f), V(0.22f, 0.007f, 0.001f), Quaternion.identity, DetailKit.Faces.All & ~DetailKit.Faces.Front);
            Fine(s, V(x, y - 0.075f, 0.0503f), V(0.168f, 0.074f, 0.0012f), Quaternion.identity, DetailKit.Faces.All & ~DetailKit.Faces.Front);
            for (int e = -1; e <= 1; e += 2) DetailKit.Hinge(s, V(x - w * 0.5f + 0.008f, y + e * 0.29f, 0.049f), Y, Z, 0.07f, 0.009f, 0f);
            // quarter turn locks
            for (int i = 0; i < (two ? 2 : 1); i++)
            {
                Vector3 l = V(x + 0.222f, i == 0 ? y : y - 0.3f, 0.05f);
                DetailKit.Drum(s, l, Z, 0.018f, 0.004f, 0.001f, 12, false);
                s.Mat(DetailMat.Paint);
                DetailKit.Drum(s, l + Z * 0.004f, Z, 0.011f, 0.003f, 0.0005f, 10, false);
                s.Mat(DetailMat.DarkMetal);
                Fine(s, l + Z * 0.0072f, V(0.004f, 0.016f, 0.0014f), Quaternion.AngleAxis(i == 0 ? 0f : 8f, Z));
            }
            // text on the label, breakers in the window
            for (int i = 0; i < 2; i++) Fine(s, V(x - 0.008f * i, y + 0.3f - i * 0.02f, 0.0521f), V(0.09f - 0.02f * i, 0.008f, 0.0006f), Quaternion.identity, DetailKit.Faces.All & ~DetailKit.Faces.Front);
            s.Mat(DetailMat.Paint);
            for (int e = -1; e <= 1; e += 2) Screw(s, V(x + e * 0.055f, y + 0.29f, 0.0515f), Z, 0.007f);
            for (int i = 0; i < 6; i++) Fine(s, V(x - 0.065f + i * 0.026f, y - 0.075f + (wear.Chance(0.2f) ? -0.006f : 0.004f), 0.0525f), V(0.016f, 0.026f, 0.004f), Quaternion.identity);
            // warning mark on the door
            Warn(s, V(x, y + 0.13f, 0.05f), lay, 0.15f, 0.011f, 0f, true);
            // glands and couplers for the conduits
            s.Mat(DetailMat.Paint);
            for (int i = 0; i < 4; i++)
            {
                Vector3 g = V(x - 0.18f + i * 0.12f, up, 0.0165f);
                DetailKit.Drum(s, g, Y, 0.0165f, 0.008f, 0.001f, 6, false);
                DetailKit.Drum(s, g + Y * 0.008f, Y, 0.0150f, 0.026f, 0.002f, 8, false);
            }
            // earth lead into the wall
            s.Mat(DetailMat.DarkMetal);
            float ex = x - 0.235f, ey = y - h * 0.5f;
            DetailKit.Tube(s, new[] { V(ex, ey + 0.004f, 0.022f), V(ex, ey - 0.07f, 0.02f), V(ex + 0.02f, ey - 0.12f, 0.012f), V(ex + 0.02f, ey - 0.125f, -0.004f) }, 0.004f, 0.012f, false, 5);
            s.End();
            for (int i = 0; i < 4; i++)
                Up(f, x - 0.18f + i * 0.12f, up + 0.02f, top - 0.02f, 0.0125f, i == 3 && rng.Chance(0.5f), true);
        }

        /// <summary>Upright conduit in lengths of 1.7 m, with couplers and saddles; a torn one shows its wires.</summary>
        private static void Up(Face f, float x, float y0, float y1, float r, bool torn = false, bool into = false)
        {
            var s = f.S;
            float z = r + 0.004f;
            int n = Mathf.Max(1, Mathf.CeilToInt((y1 - y0) / 1.7f));
            for (int i = 0; i < n; i++)
            {
                float a = Mathf.Lerp(y0, y1, i / (float)n), b = Mathf.Lerp(y0, y1, (i + 1f) / n), full = a;
                bool cut = torn && i == n - 1;
                if (cut) a += (b - a) * 0.4f;
                f.Begin(DetailMat.Paint, Rect.MinMaxRect(x - 0.05f, cut ? full - 0.02f : a, x + 0.05f, b));
                var path = new List<Vector3> { V(x, a, z), V(x, b, z) };
                // the top bends into the wall, of a torn one too
                bool wall = into && i == n - 1;
                if (wall) path.Add(V(x, b, -0.02f));
                DetailKit.Tube(s, path, r, wall ? r * 1.5f : 0f, !wall || cut, 8);
                if (i > 0 && !cut) Coupler(s, V(x, a, z), Y, r);
                if (wall)
                {
                    DetailKit.Drum(s, V(x, b, 0f), Z, r + 0.011f, 0.008f, 0.002f, 10, false);
                    for (int e = -1; e <= 1; e += 2) Screw(s, V(x + e * (r + 0.006f), b, 0.008f), Z, 0.008f);
                }
                float len = b - a;
                if (len < 0.8f) Saddle(s, V(x, (a + b) * 0.5f, 0f), Y, r, z);
                else
                {
                    Saddle(s, V(x, a + len * 0.25f, 0f), Y, r, z);
                    Clip(s, V(x, a + len * 0.78f, 0f), r, z);
                }
                Screw(s, V(x - r - 0.011f, len < 0.8f ? (a + b) * 0.5f : a + len * 0.25f, 0.0025f), Z, 0.009f);
                Screw(s, V(x + r + 0.011f, len < 0.8f ? (a + b) * 0.5f : a + len * 0.25f, 0.0025f), Z, 0.009f);
                if (cut)
                {
                    // the bore, and wires that hang out of it
                    s.Mat(DetailMat.DarkMetal);
                    DetailKit.Drum(s, V(x, a, z), -Y, r * 0.72f, 0.0015f, 0f, 8, false);
                    for (int k = -1; k <= 1; k++)
                    {
                        float len2 = 0.11f + 0.035f * k * k + (k > 0 ? 0.015f : 0f);
                        DetailKit.Tube(s, new[] { V(x + k * r * 0.4f, a + 0.01f, z), V(x + k * 0.016f, a - len2 * 0.45f, z + 0.012f + 0.004f * k), V(x + k * 0.042f, a - len2 * 0.8f, z + 0.022f - 0.008f * k), V(x + k * 0.05f + 0.012f, a - len2, z + 0.02f) }, 0.0028f, 0f, true, 3);
                    }
                }
                s.End();
            }
        }

        /// <summary>Sleeve with cut rims over a joint of the conduit, 45 mm long.</summary>
        private static void Coupler(DetailSink s, Vector3 c, Vector3 axis, float r) =>
            DetailKit.Lathe(s, c - axis * 0.0225f, axis, new[] { P(r, 0f), P(r + 0.0035f, 0.004f), P(r + 0.0035f, 0.041f), P(r, 0.045f) }, 8);

        /// <summary>The second saddle of a length: a plain strap, near only.</summary>
        private static void Clip(DetailSink s, Vector3 wall, float r, float z)
        {
            float d = z + r + 0.0025f;
            Fine(s, wall + Z * (d - 0.00125f), V(r * 2f + 0.005f, 0.018f, 0.0025f), Quaternion.identity);
            for (int e = -1; e <= 1; e += 2) Fine(s, wall + V(e * (r + 0.00125f), 0f, d * 0.5f), V(0.0025f, 0.018f, d - 0.003f), Quaternion.identity, DetailKit.Faces.Back | DetailKit.Faces.Front);
            Fine(s, wall + Z * 0.00125f, V(r * 2f + 0.036f, 0.022f, 0.0025f), Quaternion.identity);
        }

        /// <summary>Lightning mark of sheet on a plate that faces +z, its middle 1.5 mm behind the front.</summary>
        private static void Bolt(DetailSink s, Vector3 c, float h, Quaternion q) =>
            DetailKit.Slab(s, new[] { P(0.10f * h, 0.5f * h), P(-0.24f * h, -0.06f * h), P(-0.02f * h, -0.06f * h), P(-0.12f * h, -0.5f * h), P(0.24f * h, 0.10f * h), P(0.03f * h, 0.10f * h), P(0.22f * h, 0.5f * h) }, 0.003f, c, q, 0f, true);

        /// <summary>Corners of an equilateral triangle of this height, its box round <c>0, 0</c>, shrunk by d from each side.</summary>
        private static Vector2[] Triangle(float side, float d)
        {
            float h = side * 0.8660254f, cy = -h / 6f, k = (h / 3f - d) / (h / 3f);
            return new[] { P(-side * 0.5f * k, cy - h / 3f * k), P(side * 0.5f * k, cy - h / 3f * k), P(0f, cy + h * 2f / 3f * k) };
        }

        /// <summary>Black band and mark of a warning triangle, 1 mm proud of the face at <paramref name="c"/>.</summary>
        private static void Warn(DetailSink s, Vector3 c, Quaternion q, float side, float band, float inset, bool bolt)
        {
            s.Mat(DetailMat.DarkMetal);
            Vector2[] o = Triangle(side, inset), i = Triangle(side, inset + band);
            float cy = -side * 0.8660254f / 6f, m = side / 0.315f;
            for (int k = 0; k < 3; k++)
                DetailKit.Slab(s, new[] { o[k], o[(k + 1) % 3], i[(k + 1) % 3], i[k] }, 0.001f, c + q * V(0f, 0f, 0.0005f), q, 0f, true);
            if (bolt) { Bolt(s, c + q * V(0f, cy + 0.012f * m, -0.0004f), 0.13f * m, q); return; }
            DetailKit.Slab(s, new[] { P(-0.008f * m, cy - 0.01f * m), P(0.008f * m, cy - 0.01f * m), P(0.015f * m, cy + 0.082f * m), P(-0.015f * m, cy + 0.082f * m) }, 0.001f, c + q * V(0f, 0f, 0.0005f), q, 0f, true);
            var dot = new Vector2[8];
            for (int k = 0; k < 8; k++) { float a = (k + 0.5f) * Mathf.PI / 4f; dot[k] = P(Mathf.Cos(a) * 0.014f * m, cy - 0.036f * m + Mathf.Sin(a) * 0.014f * m); }
            DetailKit.Slab(s, dot, 0.001f, c + q * V(0f, 0f, 0.0005f), q, 0f, true);
        }

        // ------------------------------------------------------------------------------------------------ vents, fans, signs

        /// <summary>Louvre with a screwed flange, deep frame, drip lips on sloping blades, sill and wires behind.</summary>
        private static void Vent(Face f, Vector2 at, Vector2 size)
        {
            var s = f.S;
            float x = at.x, y = at.y, w = size.x, h = size.y;
            var wear = new DetailRng(f.C.Seed, 500 + (int)(x * 13f) + (int)(y * 71f));
            int n = Mathf.Max(3, Mathf.RoundToInt((h - 0.06f) / 0.055f));
            int bent = wear.Chance(0.33f) ? wear.Int(0, n) : -1, gone = wear.Chance(0.08f) ? wear.Int(0, n) : -1;
            float wi = w - 0.076f, hi = h - 0.076f;
            f.Begin(DetailMat.Paint, Around(at, w + 0.02f, h + 0.026f));
            // flange and the deep frame, near only; a flat board in their place further off
            Rim(s, x, y, w, h, 0.03f, 0f, 0.006f);
            Rim(s, x, y, w - 0.056f, h - 0.056f, 0.012f, 0.004f, 0.048f);
            Quaternion tilt = Quaternion.AngleAxis(-45f, X);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                if (l >= 2) DetailKit.One(s, l, V(x, y, 0.001f), V(w, h, 0.001f), Quaternion.identity, DetailKit.Faces.All & ~DetailKit.Faces.Front);
                if (s.Error(l) > 0.047f) continue;
                int m = l < 2 ? n : l == 2 ? (n + 1) / 2 : Mathf.Min(3, (n + 1) / 2);
                float step = hi / m;
                for (int i = 0; i < m; i++)
                {
                    float by = y - hi * 0.5f + step * (i + 0.5f);
                    if (l < 2 && i == gone) continue;
                    if (l < 2 && i == bent)
                    {
                        for (int e = -1; e <= 1; e += 2)
                        {
                            Quaternion q = Quaternion.AngleAxis(e * Mathf.Atan(0.02f / (wi * 0.5f)) * Mathf.Rad2Deg, Z) * tilt;
                            DetailKit.One(s, l, V(x + e * wi * 0.25f, by - 0.01f, 0.028f), V(wi * 0.5f, 0.05f, 0.0025f), q, DetailKit.Faces.Ends);
                        }
                        continue;
                    }
                    DetailKit.One(s, l, V(x, by, 0.028f), V(wi, l < 2 ? 0.05f : Mathf.Min(step * 1.1f, 0.055f), 0.0025f), tilt, l < 2 ? DetailKit.Faces.Ends | DetailKit.Faces.Top : DetailKit.Faces.Ends | DetailKit.Faces.Bottom | DetailKit.Faces.Back);
                    if (l < 2) s.Quad(V(x - wi * 0.5f, by - 0.026f, 0.0466f), V(x + wi * 0.5f, by - 0.026f, 0.0466f), V(x + wi * 0.5f, by - 0.017f, 0.0466f), V(x - wi * 0.5f, by - 0.017f, 0.0466f), Z);
                }
            }
            // sill with a turned down edge
            DetailKit.Box(s, V(x, y - h * 0.5f - 0.002f, 0.032f), V(w + 0.02f, 0.004f, 0.052f), 0f, DetailKit.Faces.Back);
            Fine(s, V(x, y - h * 0.5f - 0.008f, 0.0564f), V(w + 0.02f, 0.012f, 0.003f), Quaternion.identity);
            for (int i = 0; i < 4; i++) Screw(s, V(x + ((i & 1) * 2 - 1) * (w * 0.5f - 0.014f), y + ((i >> 1) * 2 - 1) * (h * 0.5f - 0.014f), 0.006f), Z, 0.012f);
            s.Mat(DetailMat.DarkMetal);
            DetailKit.Box(s, V(x, y, 0.003f), V(w - 0.062f, h - 0.062f, 0.004f), 0f, DetailKit.Faces.All & ~DetailKit.Faces.Front);
            if (w >= 0.5f && s.Level(0))
                for (float wx = -wi * 0.5f + 0.06f; wx < wi * 0.5f - 0.02f; wx += 0.06f)
                    s.Quad(V(x + wx - 0.0015f, y - hi * 0.5f, 0.008f), V(x + wx + 0.0015f, y - hi * 0.5f, 0.008f), V(x + wx + 0.0015f, y + hi * 0.5f, 0.008f), V(x + wx - 0.0015f, y + hi * 0.5f, 0.008f), Z);
            s.End();
        }

        /// <summary>Extractor fan: square plate, ring, hub, five blades, wire guard. The back is closed.</summary>
        private static void Fan(Face f, Vector2 at, float d, ref DetailRng rng)
        {
            var s = f.S;
            float r = d * 0.42f, turn = rng.Range(0f, 1.2f);
            Vector3 c = V(at.x, at.y, 0f);
            f.Begin(DetailMat.Paint, Around(at, d, d));
            DetailKit.Box(s, c + Z * 0.004f, V(d, d, 0.008f), 0.001f, DetailKit.Faces.Back);
            DetailKit.Lathe(s, c + Z * 0.008f, Z, new[] { P(r + 0.03f, 0f), P(r + 0.004f, 0.02f), P(r + 0.004f, 0.13f), P(r + 0.012f, 0.134f), P(r, 0.134f), P(r - 0.002f, 0.005f), P(0f, 0.005f) }, 24);
            for (int i = 0; i < 4; i++) DetailKit.Bolt(s, c + V(((i & 1) * 2 - 1) * (d * 0.5f - 0.04f), ((i >> 1) * 2 - 1) * (d * 0.5f - 0.04f), 0.008f), Z, 0.012f, true, 0.006f);
            Rotor(s, c + Z * 0.075f, r, 5, turn);
            s.End();
        }

        /// <summary>Blades with a hub, and the wire guard 5 cm in front of them.</summary>
        private static void Rotor(DetailSink s, Vector3 c, float r, int blades, float turn)
        {
            s.Mat(DetailMat.DarkMetal);
            DetailKit.Lathe(s, c - Z * 0.03f, Z, new[] { P(r * 0.26f, 0f), P(r * 0.26f, 0.045f), P(r * 0.18f, 0.06f), P(0f, 0.062f) }, 14);
            for (int i = 0; i < blades; i++)
            {
                Quaternion q = Quaternion.AngleAxis(turn * Mathf.Rad2Deg + i * 360f / blades, Z) * Quaternion.AngleAxis(24f, Y);
                DetailKit.Slab(s, new[] { P(-0.10f * r, 0.18f * r), P(0.10f * r, 0.18f * r), P(0.27f * r, 0.82f * r), P(0.14f * r, 0.95f * r), P(-0.20f * r, 0.93f * r), P(-0.24f * r, 0.75f * r) }, 0.003f, c, q, 0f);
            }
            float z = 0.055f;
            for (int j = 1; j <= 3; j++)
            {
                float a = r * (0.02f + 0.33f * j); var p = new Vector3[12];
                for (int i = 0; i < 12; i++) p[i] = c + V(Mathf.Cos(i * Mathf.PI / 6f) * a, Mathf.Sin(i * Mathf.PI / 6f) * a, z);
                DetailKit.Tube(s, p, 0.002f, 0f, false, 4, true);
            }
            for (int i = 0; i < 3; i++) { float a = i * Mathf.PI / 3f; Vector3 d = V(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f); DetailKit.Rod(s, c - d + Z * (z + 0.003f), c + d + Z * (z + 0.003f), 0.0025f, false, 4); }
        }

        /// <summary>Painted plates on spacers, no words: warning triangle, exit arrow, notice. Some are bent, shot through or hang.</summary>
        private static void Signs(Face f, int most, ref DetailRng rng)
        {
            var s = f.S;
            for (int i = 0; i < most; i++)
            {
                int kind = rng.Int(0, 3);
                Vector2 size = kind == 0 ? P(0.315f, 0.273f) : kind == 1 ? P(0.42f, 0.2f) : P(0.26f, 0.36f);
                if (!f.Find(ref rng, size.x + 0.04f, size.y + 0.04f, f.Floor + 1.6f, f.Floor + 1.95f, 0.1f, out var at)) continue;
                var wear = new DetailRng(f.C.Seed, 700 + (int)(at.x * 37f) + (int)(at.y * 91f));
                bool bent = wear.Chance(0.34f), shot = wear.Chance(0.17f), loose = wear.Chance(0.125f), bolt = wear.Chance(0.5f);
                float w = size.x * 0.5f, h = size.y * 0.5f;
                Vector2[] screw = kind == 0 ? new[] { P(0f, 0.09f), P(0f, -0.114f) }
                    : kind == 1 ? new[] { P(-w + 0.022f, h - 0.022f), P(w - 0.022f, h - 0.022f) } : new[] { P(0f, h - 0.022f), P(0f, -h + 0.024f) };
                Quaternion tilt = Quaternion.AngleAxis(wear.Range(-2f, 2f), Z);
                Vector3 c = V(at.x, at.y, 0.009f);
                if (loose)
                {
                    tilt = Quaternion.AngleAxis(wear.Range(8f, 22f) * (wear.Chance(0.5f) ? 1f : -1f), Z);
                    Vector3 pivot = c + V(screw[0].x, screw[0].y, 0f);
                    c = pivot - tilt * V(screw[0].x, screw[0].y, 0f);
                }
                f.Begin(DetailMat.Paint, Around(at, size.x + 0.02f, size.y + 0.02f), 60f);
                // plate, one corner off where it is bent
                var full = kind == 0 ? new[] { P(-w, -h), P(w, -h), P(0f, h) } : new[] { P(-w, -h), P(w, -h), P(w, h), P(-w, h) };
                float round = kind == 0 ? 0.014f : 0.008f, fold = kind == 0 ? 0.026f : 0.02f;
                var plate = new List<Vector2>();
                Vector2 fa = default, fb = default, tip = default;
                for (int k = 0; k < full.Length; k++)
                {
                    Vector2 p = full[k], prev = full[(k + full.Length - 1) % full.Length], next = full[(k + 1) % full.Length];
                    float cut = bent && k == 1 ? fold : round;
                    Vector2 u = p + (prev - p).normalized * cut, v = p + (next - p).normalized * cut;
                    plate.Add(u); plate.Add(v);
                    if (bent && k == 1) { fa = u; fb = v; tip = p + ((prev - p).normalized + (next - p).normalized) * 0.006f; }
                }
                DetailKit.Slab(s, plate, 0.002f, c, tilt, 0f, true);
                if (bent)
                {
                    Vector3 a = c + tilt * V(fa.x, fa.y, 0f), b = c + tilt * V(fb.x, fb.y, 0f), t = c + tilt * V(tip.x, tip.y, 0.009f);
                    Vector3 nn = Vector3.Cross(b - a, t - a).normalized;
                    if (Vector3.Dot(nn, Z) < 0f) nn = -nn;
                    for (int l = 0; l < s.Levels; l++)
                    {
                        if (l > 2 || !s.Level(l)) continue;
                        s.Tri(a + nn * 0.001f, b + nn * 0.001f, t + nn * 0.001f, nn);
                        Edge(a, t, b); Edge(b, t, a);
                        void Edge(Vector3 p, Vector3 q, Vector3 other)
                        {
                            Vector3 side = Vector3.Cross(q - p, nn).normalized;
                            if (Vector3.Dot(side, other - p) > 0f) side = -side;
                            s.Quad(p + nn * 0.001f, q + nn * 0.001f, q - nn * 0.001f, p - nn * 0.001f, side);
                        }
                    }
                }
                // spacers and screws
                for (int k = 0; k < 2; k++)
                {
                    if (loose && k == 1) continue;
                    Vector3 p = c + tilt * V(screw[k].x, screw[k].y, 0f);
                    DetailKit.Drum(s, V(p.x, p.y, 0f), Z, 0.007f, p.z - 0.001f, 0f, 6, false);
                    Screw(s, p + Z * 0.001f, Z, 0.016f);
                }
                Vector3 face = c + tilt * V(0f, 0f, 0.001f), mid = face + tilt * V(0f, 0f, 0.0005f);
                float turn = at.x > f.Mid ? 1f : -1f;
                s.Mat(DetailMat.DarkMetal);
                Vector2[] Box2(float x0, float y0, float x1, float y1) => new[] { P(x0, y0), P(x1, y0), P(x1, y1), P(x0, y1) };
                void Mark(Vector2[] o) => DetailKit.Slab(s, o, 0.001f, mid, tilt, 0f, true);
                void Border(float bar, float inset)
                {
                    float ix = w - inset, iy = h - inset;
                    Mark(Box2(-ix, iy - bar, ix, iy)); Mark(Box2(-ix, -iy, ix, -iy + bar));
                    Mark(Box2(-ix, -iy + bar, -ix + bar, iy - bar)); Mark(Box2(ix - bar, -iy + bar, ix, iy - bar));
                }
                if (kind == 0) Warn(s, face, tilt, 0.315f, 0.02f, 0.012f, bolt);
                else if (kind == 1)
                {
                    Border(0.009f, 0.009f);
                    var arrow = new[] { P(-0.18f, -0.025f), P(-0.02f, -0.025f), P(-0.02f, -0.062f), P(0.075f, 0f), P(-0.02f, 0.062f), P(-0.02f, 0.025f), P(-0.18f, 0.025f) };
                    for (int k = 0; k < arrow.Length; k++) arrow[k].x *= turn;
                    Mark(arrow);
                    // the doorway ahead of the arrow
                    float d0 = turn > 0f ? 0.092f : -0.176f, d1 = d0 + 0.084f;
                    Mark(Box2(d0, 0.058f, d1, 0.07f)); Mark(Box2(d0, -0.07f, d0 + 0.012f, 0.058f)); Mark(Box2(d1 - 0.012f, -0.07f, d1, 0.058f));
                }
                else
                {
                    Border(0.008f, 0.01f);
                    Warn(s, face + tilt * V(0f, 0.068f, 0f), tilt, 0.17f, 0.012f, 0f, true);
                    for (int k = 0; k < 3; k++) { float half = k == 0 ? 0.09f : k == 1 ? 0.075f : 0.082f, by = -0.038f - k * 0.034f; Mark(Box2(-0.09f, by - 0.016f, -0.09f + half * 2f, by)); }
                }
                if (shot)
                    for (int k = 0; k < 2; k++)
                    {
                        Vector3 p = face + tilt * V(wear.Range(-0.45f, 0.45f) * w, -h * wear.Range(0.2f, 0.65f), 0f);
                        s.Mat(DetailMat.DarkMetal);
                        DetailKit.Drum(s, p, Z, 0.0055f, 0.0016f, 0f, 6, false);
                        s.Mat(DetailMat.Paint);
                        DetailKit.Lathe(s, p, Z, new[] { P(0.012f, 0f), P(0.0085f, 0.003f), P(0.0055f, 0.001f) }, 7);
                    }
                s.End();
            }
        }

        // ------------------------------------------------------------------------------------------------ small electrics

        /// <summary>Socket or switch in a surface box, conduit up from it.</summary>
        private static void Outlet(Face f, Vector2 at, float top, int kind, ref DetailRng rng, bool into = false)
        {
            var s = f.S;
            Vector3 c = V(at.x, at.y, 0f);
            var wear = new DetailRng(f.C.Seed, 800 + (int)(at.x * 53f) + (int)(at.y * 29f));
            bool loose = wear.Chance(0.2f);
            Quaternion q = loose ? Quaternion.AngleAxis(4f, Z) : Quaternion.identity;
            f.Begin(DetailMat.Paint, Around(at, 0.12f, 0.14f), 60f);
            DetailKit.Box(s, c + Z * 0.016f, V(0.08f, 0.08f, 0.032f), 0f, DetailKit.Faces.Back);
            DetailKit.Box(s, c + Z * 0.036f, V(0.088f, 0.088f, 0.008f), q, 0.002f);
            if ((kind & 1) == 0)
            {
                Rim(s, c.x, c.y, 0.052f, 0.068f, 0.005f, 0.0395f, 0.044f);
                for (int e = -1; e <= 1; e += 2) Fine(s, c + V(0f, e * 0.0145f, 0.0425f), V(0.038f, 0.028f, 0.006f), Quaternion.AngleAxis(e * 6f, X));
            }
            else DetailKit.Lathe(s, c + Z * 0.039f, Z, new[] { P(0.031f, 0f), P(0.031f, 0.007f), P(0.025f, 0.007f), P(0.0235f, 0.002f), P(0f, 0.002f) }, 12);
            DetailKit.Drum(s, c + Y * 0.04f, Y, 0.0135f, 0.012f, 0.0015f, 8, false);
            Screw(s, c + q * V(-0.033f, 0f, 0.04f), Z, 0.007f);
            if (!loose) Screw(s, c + V(0.033f, 0f, 0.04f), Z, 0.007f);
            s.Mat(DetailMat.DarkMetal);
            // gap between box and plate
            Fine(s, c + Z * 0.031f, V(0.076f, 0.076f, 0.0022f), Quaternion.identity, DetailKit.Faces.Back | DetailKit.Faces.Front);
            if ((kind & 1) != 0)
            {
                for (int e = -1; e <= 1; e += 2) DetailKit.Drum(s, c + V(e * 0.0095f, 0f, 0.0408f), Z, 0.0036f, 0.0006f, 0f, 8, false);
                for (int e = -1; e <= 1; e += 2) Fine(s, c + V(0f, e * 0.019f, 0.0425f), V(0.005f, 0.009f, 0.003f), Quaternion.identity);
            }
            s.End();
            if (top > at.y + 0.15f) Up(f, at.x, at.y + 0.048f, top, 0.0105f, rng.Chance(0.15f), into);
        }

        /// <summary>Meter board, or a fused isolator, with a conduit up into the wall and one down to the ground.</summary>
        private static void Riser(Face f, float x, float y, float top, ref DetailRng rng)
        {
            var s = f.S;
            var wear = new DetailRng(f.C.Seed, 900 + (int)(x * 41f));
            bool isolator = wear.Chance(0.5f);
            f.Begin(DetailMat.Paint, Around(P(x, y), 0.26f, 0.36f));
            // back board
            DetailKit.Box(s, V(x, y, 0.003f), V(0.24f, 0.34f, 0.006f), 0.0015f, DetailKit.Faces.Back);
            for (int i = 0; i < 4; i++) Screw(s, V(x + ((i & 1) * 2 - 1) * 0.106f, y + ((i >> 1) * 2 - 1) * 0.156f, 0.006f), Z, 0.012f);
            if (isolator)
            {
                DetailKit.Box(s, V(x - 0.008f, y - 0.005f, 0.022f), V(0.19f, 0.31f, 0.032f), 0.004f, DetailKit.Faces.Back);
                DetailKit.Box(s, V(x - 0.008f, y - 0.005f, 0.0445f), V(0.176f, 0.296f, 0.007f), 0.002f);
                Rim(s, x - 0.008f, y - 0.005f, 0.15f, 0.27f, 0.009f, 0.048f, 0.051f);
                s.Mat(DetailMat.DarkMetal);
                Fine(s, V(x - 0.008f, y - 0.005f, 0.0395f), V(0.172f, 0.292f, 0.0035f), Quaternion.identity, DetailKit.Faces.Back | DetailKit.Faces.Front);
                // side lever on its boss, and the hasp
                DetailKit.Drum(s, V(x + 0.087f, y + 0.03f, 0.028f), X, 0.022f, 0.016f, 0.002f, 10, false);
                DetailKit.Box(s, V(x + 0.108f, y + 0.065f, 0.042f), V(0.012f, 0.095f, 0.018f), Quaternion.AngleAxis(-8f, Z), 0.003f);
                DetailKit.Box(s, V(x + 0.115f, y + 0.116f, 0.042f), V(0.022f, 0.026f, 0.024f), 0.005f);
                Fine(s, V(x + 0.068f, y - 0.09f, 0.052f), V(0.02f, 0.014f, 0.004f), Quaternion.identity);
                DetailKit.Tube(s, new[] { V(x + 0.068f, y - 0.094f, 0.053f), V(x + 0.068f, y - 0.112f, 0.054f), V(x + 0.08f, y - 0.112f, 0.054f), V(x + 0.078f, y - 0.092f, 0.053f) }, 0.0025f, 0.006f, false, 4);
                for (int e = -1; e <= 1; e += 2) DetailKit.Hinge(s, V(x - 0.095f, y - 0.005f + e * 0.1f, 0.046f), Y, Z, 0.05f, 0.008f, 0f);
                Warn(s, V(x - 0.008f, y + 0.02f, 0.048f), Quaternion.identity, 0.11f, 0.008f, 0f, true);
            }
            else
            {
                // meter with its window, and the sealed cover over the terminals
                DetailKit.Box(s, V(x, y + 0.042f, 0.025f), V(0.18f, 0.216f, 0.038f), 0.008f, DetailKit.Faces.Back);
                DetailKit.Box(s, V(x, y - 0.115f, 0.028f), V(0.19f, 0.09f, 0.044f), 0.006f, DetailKit.Faces.Back);
                Rim(s, x, y + 0.075f, 0.14f, 0.068f, 0.01f, 0.044f, 0.052f);
                for (int i = 0; i < 5; i++) Fine(s, V(x - 0.04f + i * 0.02f, y + 0.075f + wear.Range(-0.003f, 0.003f), 0.0465f), V(0.015f, 0.028f, 0.003f), Quaternion.identity);
                s.Mat(DetailMat.DarkMetal);
                Fine(s, V(x, y + 0.075f, 0.0448f), V(0.12f, 0.048f, 0.0016f), Quaternion.identity);
                Fine(s, V(x, y + 0.012f, 0.0445f), V(0.09f, 0.007f, 0.0012f), Quaternion.identity);
                for (int i = 0; i < 3; i++) Fine(s, V(x - 0.03f * (i & 1), y - 0.008f - i * 0.013f, 0.0445f), V(0.07f - 0.012f * i, 0.006f, 0.0008f), Quaternion.identity);
                for (int e = -1; e <= 1; e += 2)
                {
                    Screw(s, V(x + e * 0.072f, y - 0.146f, 0.05f), Z, 0.012f);
                    DetailKit.Tube(s, new[] { V(x + e * 0.072f, y - 0.146f, 0.052f), V(x + e * 0.05f, y - 0.162f, 0.052f), V(x + e * 0.058f, y - 0.147f, 0.0515f) }, 0.0012f, 0f, false, 3);
                }
                Warn(s, V(x, y - 0.11f, 0.05f), Quaternion.identity, 0.07f, 0.006f, 0f, true);
            }
            s.Mat(DetailMat.Paint);
            float head = y + 0.15f, foot = y - 0.16f;
            for (int e = -1; e <= 1; e += 2) DetailKit.Drum(s, V(x + e * 0.05f, head, 0.0165f), Y, 0.0165f, 0.011f, 0.001f, 6, false);
            DetailKit.Drum(s, V(x, foot, 0.0215f), -Y, 0.021f, 0.012f, 0.001f, 6, false);
            s.End();
            Up(f, x - 0.05f, head + 0.008f, top, 0.0125f);
            Up(f, x + 0.05f, head + 0.008f, top - rng.Range(0.2f, 0.7f), 0.0125f, false, true);
            Up(f, x, f.Floor, foot - 0.008f, 0.0155f);
            // the longer one goes into the wall
            f.Begin(DetailMat.DarkMetal, Around(P(x - 0.05f, top), 0.12f, 0.12f), 60f);
            WallBox(s, V(x - 0.05f, top + 0.035f, 0f), 0.07f, 0.08f, DetailMat.DarkMetal);
            s.End();
        }

        /// <summary>Surface box with a lid that stands 2 mm off it on a dark seal, and four screws.</summary>
        private static void WallBox(DetailSink s, Vector3 at, float w, float h, DetailMat paint)
        {
            DetailKit.Box(s, at + Z * 0.019f, V(w, h, 0.038f), 0.002f, DetailKit.Faces.Back);
            DetailKit.Box(s, at + Z * 0.0445f, V(w + 0.005f, h + 0.005f, 0.009f), 0.002f);
            s.Mat(DetailMat.DarkMetal);
            Fine(s, at + Z * 0.039f, V(w - 0.006f, h - 0.006f, 0.0022f), Quaternion.identity, DetailKit.Faces.Back | DetailKit.Faces.Front);
            for (int i = 0; i < 4; i++) Fine(s, at + V(((i & 1) * 2 - 1) * (w * 0.5f - 0.012f), ((i >> 1) * 2 - 1) * (h * 0.5f - 0.012f), 0.0492f), V(0.014f, 0.014f, 0.0006f), Quaternion.identity);
            s.Mat(paint);
            for (int i = 0; i < 4; i++) Screw(s, at + V(((i & 1) * 2 - 1) * (w * 0.5f - 0.012f), ((i >> 1) * 2 - 1) * (h * 0.5f - 0.012f), 0.0496f), Z, 0.009f);
        }

        /// <summary>Round box with a lid on two screws.</summary>
        private static void RoundBox(DetailSink s, Vector3 at)
        {
            DetailKit.Lathe(s, at, Z, new[] { P(0.0325f, 0f), P(0.0325f, 0.031f), P(0.029f, 0.031f), P(0.029f, 0.033f), P(0.034f, 0.033f), P(0.034f, 0.039f), P(0.031f, 0.041f), P(0f, 0.041f) }, 16);
            for (int e = -1; e <= 1; e += 2) Screw(s, at + V(e * 0.022f, 0f, 0.041f), Z, 0.009f);
        }

        /// <summary>A box left open: walls, terminal block, wire ends, and the lid that hangs on one screw.</summary>
        private static void OpenBox(DetailSink s, Vector3 at, float w, float h, float turn)
        {
            DetailKit.Box(s, at + Z * 0.002f, V(w, h, 0.004f), 0f, DetailKit.Faces.Back);
            for (int e = -1; e <= 1; e += 2)
            {
                DetailKit.Box(s, at + V(0f, e * (h - 0.004f) * 0.5f, 0.021f), V(w, 0.004f, 0.034f), 0f, DetailKit.Faces.Back);
                DetailKit.Box(s, at + V(e * (w - 0.004f) * 0.5f, 0f, 0.021f), V(0.004f, h - 0.008f, 0.034f), 0f, DetailKit.Faces.Back);
                Screw(s, at + V(e * 0.022f, -0.004f, 0.018f), Z, 0.009f);
            }
            s.Mat(DetailMat.DarkMetal);
            // the dark inside, the block and the wires
            Fine(s, at + Z * 0.0045f, V(w - 0.008f, h - 0.008f, 0.001f), Quaternion.identity);
            s.Mat(DetailMat.Paint);
            Fine(s, at + V(0f, -0.004f, 0.012f), V(0.066f, 0.022f, 0.014f), Quaternion.identity);
            s.Mat(DetailMat.DarkMetal);
            for (int k = 0; k < 4; k++)
            {
                float u = (k - 1.5f) * 0.017f, up = (k & 1) == 0 ? 1f : -1f;
                DetailKit.Tube(s, new[] { at + V(u, -0.004f, 0.017f), at + V(u * 1.5f, -0.004f + up * 0.024f, 0.036f), at + V(u * 2.1f + 0.006f, -0.004f + up * 0.038f, 0.05f - 0.006f * k) }, 0.0028f, 0.012f, true, 4);
            }
            s.Mat(DetailMat.Paint);
            Vector3 pivot = at + V(-w * 0.5f + 0.012f, -h * 0.5f + 0.012f, 0f);
            Quaternion q = Quaternion.AngleAxis(turn, Z);
            Vector3 mid = pivot + q * V(0.012f, -0.052f, 0f);
            DetailKit.Box(s, V(mid.x, mid.y, 0.0505f), V(w, h, 0.007f), q, 0.002f);
            Screw(s, V(pivot.x, pivot.y, 0.054f), Z, 0.01f);
        }

        /// <summary>Row of conduits along the wall under the roof with boxes; returns where the boxes are.</summary>
        private static List<float> Row(Face f, float y, int count, float r)
        {
            var at = new List<float>();
            float x0 = f.Mid - f.Half + 0.25f, x1 = f.Mid + f.Half - 0.25f, z = r + 0.004f, gap = r * 2f + 0.022f;
            int n = Mathf.Max(1, Mathf.CeilToInt((x1 - x0) / 2.1f));
            var wear = new DetailRng(f.C.Seed, 600 + (int)(x1 * 19f) + (f.Out ? 1 : 0));
            bool before = false;
            // one box in six stands open: only where a box surely is, so that the conduits can end at its walls
            int key = f.C.Seed * 31 + (int)(x1 * 19f) + (f.Out ? 1 : 0);
            bool Open(int k) => k > 0 && k < n && (k & 1) == 0 && new DetailRng(key, 650 + k).Chance(0.35f);
            for (int i = 0; i <= n; i++)
            {
                float a = Mathf.Lerp(x0, x1, i / (float)n), b = Mathf.Lerp(x0, x1, (i + 1f) / n);
                bool free = i < n && f.Free(Rect.MinMaxRect(a, y - 0.03f, b, y + gap * (count - 1) + 0.03f), 0.08f, false);
                bool boxed = free != before || free && i % 2 == 0;
                if (free)
                {
                    var hold = Rect.MinMaxRect(a, y - 0.03f, b, y + gap * count);
                    f.Begin(DetailMat.Paint, hold);
                    for (int j = 0; j < count; j++) DetailKit.Rod(f.S, V(a + (Open(i) ? 0.058f : 0f), y + j * gap, z), V(b - (Open(i + 1) ? 0.058f : 0f), y + j * gap, z), r, false, 8);
                    if (!boxed) for (int j = 0; j < count; j++) Coupler(f.S, V(a, y + j * gap, z), X, r);
                    // strap over all of them, on a backing strip
                    float lo = y - r - 0.003f, hi = y + gap * (count - 1) + r + 0.003f, m = (a + b) * 0.5f, d = r * 2f + 0.007f;
                    DetailKit.Slab(f.S, new[] { P(0f, lo - 0.02f), P(0.0025f, lo - 0.02f), P(0.0025f, lo - 0.0025f), P(d, lo - 0.0025f), P(d, hi + 0.0025f), P(0.0025f, hi + 0.0025f), P(0.0025f, hi + 0.02f), P(0f, hi + 0.02f) }, 0.02f, V(m, 0f, 0f), Quaternion.LookRotation(-X, Y), 0f);
                    Screw(f.S, V(m, lo - 0.012f, 0.0025f), Z, 0.009f); Screw(f.S, V(m, hi + 0.012f, 0.0025f), Z, 0.009f);
                    f.S.End();
                }
                if (boxed)
                {
                    float cy = y + gap * (count - 1) * 0.5f;
                    Vector3 c = V(a, cy, 0f);
                    bool open = Open(i), round = wear.Chance(0.3f) && !open;
                    float turn = wear.Range(-55f, -15f);
                    var hold = Around(P(a, cy - (open ? 0.05f : 0f)), 0.17f, open ? 0.25f : 0.14f);
                    f.Begin(DetailMat.Paint, hold, round ? 60f : 0f);
                    float half = round ? 0.0325f : 0.06f;
                    if (open) OpenBox(f.S, c, 0.12f, 0.12f, turn);
                    else if (round) RoundBox(f.S, c);
                    else WallBox(f.S, c, 0.12f, 0.12f, DetailMat.Paint);
                    // a gland where a conduit goes in
                    f.S.Mat(DetailMat.Paint);
                    for (int e = -1; e <= 1; e += 2)
                    {
                        bool there = e < 0 ? before : free;
                        if (!there) continue;
                        for (int j = 0; j < count; j++)
                        {
                            Vector3 g = V(a + e * (round ? 0.024f : half - 0.001f), y + j * gap, z);
                            DetailKit.Drum(f.S, g, X * e, r + 0.0055f, 0.014f, 0f, 6, false);
                        }
                    }
                    f.S.End();
                    at.Add(a);
                }
                before = free;
            }
            f.Use(Rect.MinMaxRect(x0 - 0.1f, y - 0.1f, x1 + 0.1f, y + 0.12f));
            return at;
        }

        // ------------------------------------------------------------------------------------------------ houses

        private static void HouseIn(Face f, ref DetailRng rng, int no)
        {
            float y = f.Under - 0.56f;
            var boxes = Row(f, y, f.Long ? 2 : 1, 0.0105f);
            int drops = 0;
            foreach (float x in boxes)
            {
                if (drops >= 2 || !f.Free(Rect.MinMaxRect(x - 0.08f, f.Floor + 0.35f, x + 0.08f, y - 0.17f), 0.1f)) continue;
                int count = f.Long ? 2 : 1;
                float foot = y + 0.043f * (count - 1) * 0.5f - 0.072f;
                f.Begin(DetailMat.Paint, Around(P(x, foot), 0.08f, 0.08f), 60f);
                DetailKit.Drum(f.S, V(x, foot + 0.012f, 0.0165f), -Y, 0.015f, 0.012f, 0.001f, 6, false);
                f.S.End();
                Outlet(f, P(x, f.Floor + ((drops + no & 1) == 0 ? 1.15f : 0.42f)), foot, drops + no, ref rng);
                drops++;
            }
            if (no == 0 || no == 2) if (f.Find(ref rng, 0.3f, 0.36f, f.Floor + 2.35f, f.Floor + 2.5f, 0.1f, out var v, 20)) Vent(f, v, P(0.3f, 0.3f));
            Signs(f, 1, ref rng);
        }

        private static void HouseOut(Face f, ref DetailRng rng, int no)
        {
            int pick = (f.C.Seed >> 3 & 3);
            if (no == pick && f.Find(ref rng, 0.95f, 0.85f, f.Floor + 2.85f, f.Floor + 2.95f, 0.5f, out var a, 30)) Cooler(f, a, ref rng);
            if (no == ((pick + 1) & 3)) Aerial(f, ref rng);
            if (no == ((pick + 2) & 3) && f.Find(ref rng, 0.7f, 0.7f, f.Under - 0.75f, f.Under - 0.6f, 0.6f, out var d, 30)) Dish(f, d, ref rng);
            for (int i = 0; i < 2; i++) if (f.Find(ref rng, 0.34f, 0.34f, f.Under - 0.75f, f.Under - 0.35f, 0.1f, out var l)) Vent(f, l, P(0.3f, 0.3f));
            if ((no & 1) == (pick & 1) && f.Find(ref rng, 0.34f, 2.4f, f.Floor + 1.45f, f.Floor + 1.5f, 0.1f, out var b, 20)) Riser(f, b.x, f.Floor + 1.1f, f.Floor + 2.5f, ref rng);
            Signs(f, 1, ref rng);
        }

        /// <summary>Outdoor part of an air conditioner on two brackets, over the heads: grille with fan, fins at the side, lines into the wall.</summary>
        private static void Cooler(Face f, Vector2 at, ref DetailRng rng)
        {
            var s = f.S;
            const float w = 0.82f, h = 0.56f, d = 0.29f, back = 0.07f;
            Vector3 c = V(at.x, at.y + 0.08f, back + d * 0.5f);
            f.Begin(DetailMat.Paint, Around(at, 0.8f, 0.7f), 0f, true);
            DetailKit.Box(s, c, V(w, h, d), 0.012f);
            DetailKit.Box(s, c + V(0f, h * 0.5f + 0.006f, 0f), V(w + 0.02f, 0.014f, d + 0.02f));
            Vector3 fan = c + V(-0.12f, 0f, d * 0.5f);
            DetailKit.Lathe(s, fan, Z, new[] { P(0.245f, 0f), P(0.245f, 0.014f), P(0.225f, 0.02f), P(0.215f, 0.014f), P(0.21f, 0.002f), P(0f, 0.002f) }, 18);
            for (int i = 0; i < 9; i++) DetailKit.Box(s, c + V(0.285f, -0.18f + i * 0.045f, d * 0.5f + 0.003f), V(0.17f, 0.012f, 0.006f), 0f, DetailKit.Faces.Back);
            s.Mat(DetailMat.DarkMetal);
            for (int j = 1; j <= 3; j++)
            {
                float r = 0.068f * j; var p = new Vector3[12];
                for (int i = 0; i < 12; i++) p[i] = fan + V(Mathf.Cos(i * Mathf.PI / 6f) * r, Mathf.Sin(i * Mathf.PI / 6f) * r, 0.018f);
                DetailKit.Tube(s, p, 0.0022f, 0f, false, 4, true);
            }
            for (int i = 0; i < 4; i++) { float t = i * Mathf.PI / 4f; Vector3 o = V(Mathf.Cos(t) * 0.23f, Mathf.Sin(t) * 0.23f, 0f); DetailKit.Rod(s, fan - o + Z * 0.021f, fan + o + Z * 0.021f, 0.0025f, false, 4); }
            for (int i = 0; i < 4; i++) DetailKit.Slab(s, new[] { P(-0.02f, 0.03f), P(0.02f, 0.03f), P(0.06f, 0.17f), P(-0.05f, 0.19f) }, 0.002f, fan + Z * 0.008f, Quaternion.AngleAxis(i * 90f + 20f, Z), 0f, true);
            // brackets
            for (int e = -1; e <= 1; e += 2)
            {
                float x = at.x + e * 0.28f, y = c.y - h * 0.5f;
                DetailKit.Bar(s, DetailSection.L(0.04f, 0.04f, 0.004f), V(x, y - 0.041f, 0.004f), V(x, y - 0.041f, back + d + 0.03f), Y);
                DetailKit.Bar(s, DetailSection.Bar(0.04f, 0.005f, 0f), V(x, y - 0.26f, 0.004f), V(x, y - 0.045f, back + d * 0.8f), Y);
                DetailKit.Box(s, V(x, y - 0.13f, 0.004f), V(0.045f, 0.34f, 0.008f), 0.001f, DetailKit.Faces.Back);
                Screw(s, V(x, y - 0.27f, 0.008f), Z, 0.021f); Screw(s, V(x, y + 0.02f, 0.008f), Z, 0.021f);
            }
            s.Mat(DetailMat.DarkMetal);
            for (int i = 0; i < 2; i++) DetailKit.Tube(s, new[] { V(at.x + 0.36f, c.y - 0.16f + i * 0.05f, back + 0.1f), V(at.x + 0.47f + i * 0.02f, c.y - 0.16f + i * 0.05f, back + 0.09f), V(at.x + 0.47f + i * 0.02f, c.y - 0.34f, 0.04f), V(at.x + 0.40f, c.y - 0.36f - i * 0.05f, -0.02f) }, 0.012f - i * 0.003f, 0.05f, false, 8);
            s.End();
        }

        /// <summary>Mast on two brackets at a corner, past the edge of the roof, with a directional aerial and a whip.</summary>
        private static void Aerial(Face f, ref DetailRng rng)
        {
            var s = f.S;
            float over = (f.Long ? f.C.Ez - f.C.Oz : f.C.Ex - f.C.Ox), z = Mathf.Max(0.1f, over + 0.1f), side = rng.Chance(0.5f) ? 1f : -1f, x = float.NaN, y0 = f.Under - 0.95f, y1 = f.Under - 0.15f;
            // higher over the roof than a soldier
            float top = f.Under + 2.95f;
            for (int i = 0; i < 12 && float.IsNaN(x); i++)
            {
                float t = f.Mid + side * (f.Half - 0.55f - i * 0.25f);
                // nothing in the way of the mast above the brackets either, such as a balcony deck
                Vector3 a = f.World(t - 0.04f, y1, z - 0.04f), b = f.World(t + 0.04f, top + 0.75f, z + 0.04f);
                if (f.Map.Blocked(new Bounds((a + b) * 0.5f, V(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y), Mathf.Abs(a.z - b.z))))) continue;
                if (f.Free(Rect.MinMaxRect(t - 0.12f, y0 - 0.1f, t + 0.12f, y1), z + 0.1f)) x = t;
            }
            if (float.IsNaN(x)) return;
            var hold = Rect.MinMaxRect(x - 0.1f, y0, x + 0.1f, y1);
            f.Begin(DetailMat.Paint, hold);
            DetailKit.Rod(s, V(x, y0 - 0.06f, z), V(x, top, z), 0.0215f, true, 10);
            for (int k = 0; k < 2; k++)
            {
                float y = k == 0 ? y0 + 0.06f : y1 - 0.08f;
                DetailKit.Box(s, V(x, y, 0.004f), V(0.14f, 0.09f, 0.008f), 0.001f, DetailKit.Faces.Back);
                DetailKit.Box(s, V(x, y, z * 0.5f), V(0.03f, 0.03f, z), 0.002f, DetailKit.Faces.Front | DetailKit.Faces.Back);
                DetailKit.Lathe(s, V(x, y - 0.02f, z), Y, new[] { P(0.0215f, 0f), P(0.029f, 0f), P(0.029f, 0.04f), P(0.0215f, 0.04f) }, 12);
                for (int e = -1; e <= 1; e += 2) Screw(s, V(x + e * 0.05f, y, 0.008f), Z, 0.021f);
                // diagonal flat from under the plate to the clamp
                Vector3 from = V(x, y - 0.16f, 0.004f), to = V(x, y - 0.018f, z - 0.026f), way = to - from;
                Fine(s, (from + to) * 0.5f, V(0.02f, way.magnitude, 0.004f), Quaternion.FromToRotation(Y, way), DetailKit.Faces.Bottom | DetailKit.Faces.Top);
                Fine(s, from, V(0.03f, 0.04f, 0.008f), Quaternion.identity);
            }
            s.End();
            f.Begin(DetailMat.DarkMetal, hold);
            var odd = new DetailRng(f.C.Seed, 77);
            // boom with eight elements, turned a little out of level by the war
            Quaternion q = Quaternion.AngleAxis(rng.Range(-50f, 50f), Y) * Quaternion.AngleAxis(rng.Bell() * 9f, Z);
            Vector3 c = V(x, top - 0.18f, z);
            DetailKit.Bar(s, DetailSection.Box(0.02f, 0.02f), c + q * V(-0.5f, 0f, 0f), c + q * V(0.75f, 0f, 0f), Y);
            for (int i = 0; i < 8; i++)
            {
                if (i == 5 && rng.Chance(0.5f)) continue;
                float at = -0.46f + i * 0.165f, l = i == 0 ? 0.36f : 0.29f - i * 0.012f;
                if (i == 1)
                {
                    // the driven element is a folded loop with its junction box on the boom
                    DetailKit.Tube(s, new[] { c + q * V(at, 0.0225f, -l + 0.02f), c + q * V(at, 0.0225f, l - 0.02f), c + q * V(at, 0.0115f, l), c + q * V(at, -0.0115f, l), c + q * V(at, -0.0225f, l - 0.02f), c + q * V(at, -0.0225f, -l + 0.02f), c + q * V(at, -0.0115f, -l), c + q * V(at, 0.0115f, -l) }, 0.005f, 0f, false, 4, true);
                    Fine(s, c + q * V(at, -0.026f, 0f), V(0.05f, 0.04f, 0.036f), q, DetailKit.Faces.None);
                    continue;
                }
                // one director of some aerials hangs
                bool hangs = i == 6 && odd.Chance(0.4f);
                if (hangs)
                {
                    DetailKit.Rod(s, c + q * V(at, 0f, -l), c + q * V(at, 0f, 0f), 0.005f, true, 5);
                    DetailKit.Rod(s, c + q * V(at, 0f, 0f), c + q * V(at, -l * 0.42f, l * 0.9f), 0.005f, true, 5);
                }
                else DetailKit.Rod(s, c + q * V(at, 0f, -l), c + q * V(at, 0f, l), 0.005f, true, 5);
                // seat of the element on the boom
                Fine(s, c + q * V(at, 0f, 0f), V(0.022f, 0.024f, 0.034f), q, DetailKit.Faces.None);
            }
            DetailKit.Box(s, c + q * V(0f, -0.03f, 0f), V(0.06f, 0.09f, 0.06f), q, 0.004f);
            // whip on its sprung foot, the clamp of the boom with two U bolts, and feeder
            DetailKit.Rod(s, V(x, top + 0.09f, z), V(x, top + 0.75f, z), 0.006f, true, 6);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                if (l >= 2) { Pipe(s, new[] { V(x, top, z), V(x, top + 0.09f, z) }, 0.008f, 3); continue; }
                Turned(s, V(x, top, z), Y, Prof(21.5f, 0, 25, 2, 25, 12, 14, 30, 11, 46, 0, 46), l == 0 ? 8 : 6);
                for (int i = 0; i < 4; i++) Turned(s, V(x, top + 0.044f + i * 0.013f, z), Y, Prof(6, 0, 12, 3, 12, 6, 6, 9), 6);
                DetailKit.One(s, l, V(x, c.y, z - 0.028f), V(0.09f, 0.075f, 0.006f), Quaternion.identity, DetailKit.Faces.None);
                for (int e = -1; e <= 1; e += 2)
                {
                    float uy = c.y + e * 0.027f;
                    Pipe(s, new[] { V(x - 0.026f, uy, z - 0.031f), V(x - 0.026f, uy, z), V(x - 0.018f, uy, z + 0.019f), V(x, uy, z + 0.027f), V(x + 0.018f, uy, z + 0.019f), V(x + 0.026f, uy, z), V(x + 0.026f, uy, z - 0.031f) }, 0.004f, 4);
                    if (l == 0) for (int k = -1; k <= 1; k += 2) Turned(s, V(x + k * 0.026f, uy, z - 0.031f), -Z, Prof(7, 0, 6, 8, 0, 8), 5);
                }
            }
            DetailKit.Tube(s, new[] { c + V(0.03f, -0.06f, 0f), c + V(0.03f, -0.25f, 0f), V(x + 0.028f, y0 + 0.1f, z), V(x + 0.03f, y0 - 0.02f, z * 0.6f), V(x + 0.03f, y0 - 0.03f, -0.02f) }, 0.005f, 0.05f, false, 6);
            s.End();
        }

        /// <summary>Small dish on an arm, high on the wall.</summary>
        private static void Dish(Face f, Vector2 at, ref DetailRng rng)
        {
            var s = f.S;
            f.Begin(DetailMat.Paint, Around(P(at.x, at.y - 0.1f), 0.2f, 0.3f));
            Quaternion q = Quaternion.AngleAxis(rng.Range(-35f, 35f), Y) * Quaternion.AngleAxis(-24f, X);
            Vector3 c = V(at.x, at.y, 0.33f), z = q * Z;
            const float r = 0.3f;
            var bowl = new List<Vector2>();
            for (int i = 0; i <= 3; i++) { float t = i / 3f; bowl.Add(P(t * r, t * t * 0.07f)); }
            bowl.Add(P(r + 0.005f, 0.07f));
            for (int i = 3; i >= 0; i--) { float t = i / 3f; bowl.Add(P(t * r, t * t * 0.07f - 0.004f)); }
            bowl.Reverse();
            DetailKit.Lathe(s, c, z, bowl, 20);
            s.Mat(DetailMat.DarkMetal);
            DetailKit.Tube(s, new[] { V(at.x, at.y - 0.14f, 0.005f), V(at.x, at.y - 0.14f, 0.2f), c - z * 0.03f }, 0.017f, 0.08f, true, 10);
            DetailKit.Box(s, V(at.x, at.y - 0.14f, 0.005f), V(0.14f, 0.18f, 0.01f), 0.002f, DetailKit.Faces.Back);
            for (int i = 0; i < 4; i++) DetailKit.Bolt(s, V(at.x + ((i & 1) * 2 - 1) * 0.05f, at.y - 0.14f + ((i >> 1) * 2 - 1) * 0.065f, 0.01f), Z, 0.01f);
            DetailKit.Drum(s, c - z * 0.045f, z, 0.05f, 0.045f, 0.004f, 12);
            Vector3 head = c + q * V(0f, -0.13f, 0.32f);
            DetailKit.Rod(s, c + q * V(0f, -r, 0.07f), head, 0.008f, false, 6);
            DetailKit.Lathe(s, head + q * V(0f, -0.01f, 0.03f), q * V(0f, 0.38f, -0.92f), new[] { P(0f, 0f), P(0.022f, 0f), P(0.022f, 0.05f), P(0.034f, 0.06f), P(0.034f, 0.075f), P(0f, 0.075f) }, 12);
            s.End();
        }

        /// <summary>Flue out of the gable, up past the edge of the roof, with bands, brackets and a hat.</summary>
        private static void Flue(Face f, float x, float y)
        {
            var s = f.S;
            const float r = 0.09f;
            float z = Mathf.Max(0.24f, f.C.Ex - f.C.Ox + 0.05f + r + 0.09f), top = f.Under + 1.5f;
            int n = Mathf.Max(2, Mathf.RoundToInt((top - y) / 1.6f));
            for (int i = 0; i < n; i++)
            {
                float a = Mathf.Lerp(y, top, i / (float)n), b = Mathf.Lerp(y, top, (i + 1f) / n), at = Mathf.Min(a + 0.25f, f.Under - 0.25f);
                f.Begin(DetailMat.Paint, Around(P(x, at), 0.3f, 0.3f));
                if (i == 0)
                {
                    DetailKit.Tube(s, new[] { V(x, y, -0.03f), V(x, y, z), V(x, b, z) }, r, 0.17f, false, 14);
                    DetailKit.Lathe(s, V(x, y, 0f), Z, new[] { P(r + 0.05f, 0f), P(r + 0.05f, 0.006f), P(r + 0.006f, 0.012f), P(r + 0.006f, 0.05f), P(r, 0.05f) }, 14);
                }
                else DetailKit.Rod(s, V(x, a, z), V(x, b, z), r, false, 14);
                DetailKit.Lathe(s, V(x, b - 0.06f, z), Y, new[] { P(r, 0f), P(r + 0.007f, 0.004f), P(r + 0.007f, 0.075f), P(r, 0.08f) }, 14);
                if (i == n - 1)
                {
                    DetailKit.Lathe(s, V(x, top, z), Y, new[] { P(r + 0.003f, 0f), P(r + 0.003f, 0.02f), P(r - 0.004f, 0.02f), P(r - 0.006f, -0.1f), P(0f, -0.1f) }, 14);
                    DetailKit.Lathe(s, V(x, top + 0.09f, z), Y, new[] { P(0f, 0.01f), P(r + 0.07f, 0f), P(r + 0.072f, 0.006f), P(0.02f, 0.085f), P(0f, 0.09f) }, 14);
                    for (int k = 0; k < 3; k++) { float t = k * 2.094f; Vector3 d = V(Mathf.Cos(t), 0f, Mathf.Sin(t)); DetailKit.Bar(s, DetailSection.Box(0.02f, 0.003f), V(x, top - 0.05f, z) + d * (r + 0.004f), V(x, top + 0.1f, z) + d * (r + 0.004f), d); }
                }
                if (at < f.Under - 0.2f || i == n - 2)
                {
                    s.Mat(DetailMat.DarkMetal);
                    DetailKit.Lathe(s, V(x, at - 0.02f, z), Y, new[] { P(r, 0f), P(r + 0.005f, 0f), P(r + 0.005f, 0.04f), P(r, 0.04f) }, 14);
                    for (int e = -1; e <= 1; e += 2) DetailKit.Bar(s, DetailSection.Box(0.03f, 0.005f), V(x + e * 0.13f, at, 0.005f), V(x + e * (r * 0.75f), at, z - r * 0.6f), Y);
                    DetailKit.Box(s, V(x, at, 0.005f), V(0.32f, 0.07f, 0.01f), 0.001f, DetailKit.Faces.Back);
                    for (int e = -1; e <= 1; e += 2) Screw(s, V(x + e * 0.09f, at, 0.01f), Z, 0.0245f);
                }
                s.End();
            }
        }

        // ------------------------------------------------------------------------------------------------ under the roof and between houses

        /// <summary>Plates over the rods of the tube lamps and the cable from there to the tray, or to the nearest long wall. Drawn for the floor or the roof, see DetailRoofs.</summary>
        private static void Overhead(DetailWork w)
        {
            var c = w.C; var s = w.S;
            var frames = c.Steel ? DetailRoofs.Frames(c, w.Map) : Array.Empty<float>();
            foreach (var lamp in w.Map.Hosts)
            {
                if (!TubeLamp(lamp)) continue;
                Vector3 p = c.Local(lamp.Centre), dir = c.LocalDir(lamp.WorldDir(X)), across = c.LocalDir(lamp.WorldDir(Z));
                if (Mathf.Abs(p.x) > c.Hx || Mathf.Abs(p.z) > c.Hz || p.y > c.Under || p.y < c.Floor || !c.Roofed(p.x, p.z)) continue;
                bool deck = false;
                foreach (var d in w.Map.Hosts) deck |= d.Kind == HostKind.Deck && Over(d, lamp);
                if (deck) continue;
                float room = c.Under - c.Floor, beam = !c.Steel ? (room > 3.6f ? 0.42f : 0.30f) : 0f;
                float roof = c.Under - (c.Steel ? 0.035f : 0f);
                for (int e = -1; e <= 1; e += 2)
                {
                    Vector3 q = p + dir * (e * 0.45f);
                    q.y = !c.Steel && Mathf.Abs(q.z) < 0.13f ? c.Under - beam + 0.004f : roof;
                    if (!w.Piece(DetailMat.DarkMetal, q, 0.1f, 60f)) continue;
                    Plate(s, q);
                    s.End();
                }
                // the cable goes up beside the lamp, over the purlins or under the slab, and into the tray on the wall
                float nz = c.Steel ? (c.Seed & 1) * 2 - 1 : p.z >= 0f ? 1f : -1f, along = c.Steel ? c.Under - DetailRoofs.UnderPurlin - 0.009f : c.Under - 0.009f;
                bool Clear(float px, float py, float pz) { float o = c.World(V(px, py, pz)).y - w.Map.FloorAt(c.World(V(px, py, pz))); return o > 2.25f; }
                Vector3 g = p + dir * 0.58f + across * 0.03f; g.y = p.y + 0.082f;
                float x = p.x + dir.x * 0.62f, z = p.z + dir.z * 0.62f;
                foreach (float fr in frames) if (Mathf.Abs(x - fr) < 0.14f) x = fr + 0.16f;
                bool under = !c.Steel && Mathf.Abs(z) < 0.17f;
                if (Clear(g.x, g.y, g.z) && w.Piece(DetailMat.DarkMetal, V(x, (g.y + along) * 0.5f, z), 0.4f))
                {
                    if (under) DetailKit.Tube(s, new[] { g, V(g.x, g.y + 0.1f, g.z), V(x, c.Under - beam - 0.05f, nz * 0.15f), V(x, along, nz * 0.16f), V(x, along, nz * 0.4f) }, 0.0055f, 0.05f, false, 7);
                    else DetailKit.Tube(s, new[] { g, V(g.x, g.y + 0.14f, g.z), V(x + 0.03f, Mathf.Lerp(g.y, along, 0.6f), z + 0.03f), V(x, along, z), V(x, along, z + nz * 0.25f) }, 0.0055f, 0.08f, false, 7);
                    s.End();
                }
                float from = under ? nz * 0.4f : z + nz * 0.25f, to = nz * (c.Hz - 0.012f);
                int n = Mathf.Max(1, Mathf.CeilToInt((to - from) * nz / 1.5f));
                for (int i = 0; i < n; i++)
                {
                    float a = Mathf.Lerp(from, to, i / (float)n), b = Mathf.Lerp(from, to, (i + 1f) / n);
                    if (!c.Roofed(x, a) || !c.Roofed(x, b) || !w.Piece(DetailMat.DarkMetal, V(x, along, (a + b) * 0.5f), 0.5f)) continue;
                    DetailKit.Cable(s, V(x, along, a), V(x, along, b), c.Steel ? 0.05f : 0.006f, 0.0055f, 6);
                    if (!c.Steel) for (int j = 0; j < 2; j++) DetailKit.Box(s, V(x, along + 0.003f, Mathf.Lerp(a, b, 0.25f + j * 0.5f)), V(0.03f, 0.014f, 0.012f), 0f, DetailKit.Faces.Top);
                    s.End();
                }
                float end = c.Steel ? c.Under - 1.14f : c.Under - 0.52f;
                if (c.Roofed(x, to) && Clear(x, end, to) && w.OnWall(DetailMat.DarkMetal, 0f, false, true))
                {
                    w.Hold(0f, nz, V(x, (along + end) * 0.5f, 0f), 0.1f, along - end);
                    DetailKit.Tube(s, new[] { V(x, along, to - nz * 0.05f), V(x, along - 0.02f, to), V(x, end, to) }, 0.0055f, 0.03f, false, 7);
                    for (int j = 0; j < 2; j++) DetailKit.Box(s, V(x, Mathf.Lerp(along, end, 0.3f + j * 0.45f), to + nz * 0.003f), V(0.03f, 0.012f, 0.016f), 0f, nz > 0f ? DetailKit.Faces.Front : DetailKit.Faces.Back);
                    s.End();
                }
            }
        }

        /// <summary>The same for a lamp under a deck inside a building: plates of the rods, and the cable to a rose beside them.</summary>
        private static void Under(DetailHost deck, DetailHost lamp, DetailSink s)
        {
            s.AtWorld(lamp.ToWorld);
            float y = -deck.Size.y * 0.5f - deck.Local(lamp.Centre).y;
            for (int e = -1; e <= 1; e += 2)
            {
                s.Begin(DetailMat.DarkMetal, false, 60f);
                Plate(s, V(e * 0.45f, y, 0f));
                s.End();
            }
            s.Begin(DetailMat.DarkMetal);
            DetailKit.Lathe(s, V(0.76f, y, 0.05f), -Y, new[] { P(0.045f, 0f), P(0.045f, 0.03f), P(0.04f, 0.036f), P(0f, 0.036f) }, 14);
            DetailKit.Tube(s, new[] { V(0.58f, 0.075f, 0.03f), V(0.60f, y * 0.45f, 0.035f), V(0.74f, y * 0.7f, 0.05f), V(0.76f, y - 0.03f, 0.05f) }, 0.0055f, 0.07f, false, 7);
            s.End();
        }

        /// <summary>Plate under a ceiling with the socket of a rod and two screws.</summary>
        private static void Plate(DetailSink s, Vector3 q)
        {
            DetailKit.Box(s, q - Y * 0.004f, V(0.12f, 0.008f, 0.09f), 0.001f, DetailKit.Faces.Top);
            DetailKit.Lathe(s, q - Y * 0.008f, -Y, new[] { P(0.016f, 0f), P(0.016f, 0.02f), P(0.009f, 0.024f) }, 8);
            for (int k = -1; k <= 1; k += 2) Screw(s, q + V(k * 0.042f, -0.008f, 0f), -Y, 0.0175f);
        }

        /// <summary>Cables over the streets of Deadsector from house to house, about 3.8 m up. None where the crane comes down.</summary>
        private static void Spans(DetailHost h, DetailMap map, DetailSink s)
        {
            if (!Has(map.Name, "eadsector")) return;
            DetailBuilding first = null;
            foreach (var b in map.Buildings) if (b.Roofs.Count > 0) { first = b; break; }
            if (first == null || DetailHouse.AnchorOf(map, first) != h) return;
            s.AtWorld(Matrix4x4.identity);
            for (int i = 0; i < map.Buildings.Count; i++)
                for (int j = i + 1; j < map.Buildings.Count; j++)
                {
                    var a = map.Buildings[i]; var b = map.Buildings[j];
                    if (a.Roofs.Count == 0 || b.Roofs.Count == 0) continue;
                    Vector3 d = b.Centre - a.Centre; d.y = 0f;
                    bool onX = Mathf.Abs(d.x) > Mathf.Abs(d.z);
                    if ((onX ? Mathf.Abs(d.z) : Mathf.Abs(d.x)) > 8f) continue;
                    // the crane falls on the north-west house and between it and the one south of it
                    if (!onX && Mathf.Min(a.Centre.x, b.Centre.x) < 0f) continue;
                    DetailWall wa = Towards(a, d), wb = Towards(b, -d);
                    if (wa == null || wb == null) continue;
                    var rng = new DetailRng(a.Seed ^ b.Seed, 77);
                    for (int t = 0; t < 16; t++)
                    {
                        float xa = rng.Range(0.8f, wa.Length - 0.8f), xb = rng.Range(0.8f, wb.Length - 0.8f);
                        float ya = Mathf.Min(wa.Height, Under(a) - wa.World(0f, 0f, 0f).y) - 0.24f, yb = Mathf.Min(wb.Height, Under(b) - wb.World(0f, 0f, 0f).y) - 0.24f;
                        Vector3 pa = wa.World(xa, ya, wa.Thick * 0.5f), pb = wb.World(xb, yb, wb.Thick * 0.5f);
                        if (Mathf.Abs(onX ? pa.z - pb.z : pa.x - pb.x) > 2.5f || !wa.Free(Around(P(xa, ya), 0.3f, 0.3f), 0.1f) || !wb.Free(Around(P(xb, yb), 0.3f, 0.3f), 0.1f)) continue;
                        bool blocked = false;
                        for (int m = 1; m < 24; m++) blocked |= map.Blocked(new Bounds(Vector3.Lerp(pa, pb, m / 24f) - Y * (0.3f * 4f * (m / 24f) * (1f - m / 24f)), V(0.7f, 0.5f, 0.7f)));
                        if (blocked) continue;
                        Span(s, wa, P(xa, ya), pa, wb, P(xb, yb), pb, ref rng);
                        break;
                    }
                }
        }
        private static float Under(DetailBuilding b) { float y = 1e9f; foreach (var r in b.Roofs) y = Mathf.Min(y, r.Centre.y - r.Size.y * 0.5f); return y; }
        private static DetailWall Towards(DetailBuilding b, Vector3 d) { foreach (var w in b.Walls) if (Vector3.Dot(w.Outward, d.normalized) > 0.7f) return w; return null; }

        private static void Span(DetailSink s, DetailWall wa, Vector2 a, Vector3 pa, DetailWall wb, Vector2 b, Vector3 pb, ref DetailRng rng)
        {
            // hook, insulator and plate at both ends
            for (int e = 0; e < 2; e++)
            {
                var w = e == 0 ? wa : wb; Vector2 q = e == 0 ? a : b;
                s.AtWorld(w.ToWorld);
                s.Begin(DetailMat.DarkMetal, false, 0f, false);
                w.Fix(s, Around(q, 0.2f, 0.2f));
                Vector3 p = V(q.x, q.y, w.Thick * 0.5f);
                DetailKit.Box(s, p + Z * 0.005f, V(0.16f, 0.16f, 0.01f), 0.002f, DetailKit.Faces.Back);
                for (int k = -1; k <= 1; k += 2) Screw(s, p + V(k * 0.055f, k * 0.055f, 0.01f), Z, 0.0245f);
                DetailKit.Tube(s, new[] { p + Z * 0.008f, p + Z * 0.09f, p + V(0f, 0.03f, 0.13f) }, 0.009f, 0.03f, true, 8);
                DetailKit.Lathe(s, p + Z * 0.07f, Z, new[] { P(0.009f, 0f), P(0.03f, 0.004f), P(0.032f, 0.018f), P(0.018f, 0.024f), P(0.03f, 0.032f), P(0.032f, 0.046f), P(0.012f, 0.055f) }, 12);
                s.End();
            }
            s.AtWorld(Matrix4x4.identity);
            Vector3 u = pa + (Vector3)wa.Outward * 0.12f, v = pb + (Vector3)wb.Outward * 0.12f;
            float len = (v - u).magnitude;
            int n = Mathf.CeilToInt(len / 4f);
            Vector3 side = Vector3.Cross(Y, (v - u) / len);
            float[] sag = { 0.24f, 0.30f, 0.34f }, r = { 0.007f, 0.012f, 0.009f }, off = { 0f, 0.03f, -0.035f };
            for (int i = 0; i < n; i++)
            {
                s.Begin(DetailMat.DarkMetal, false, 0f, false);
                wa.Fix(s, Around(a, 0.2f, 0.2f)); wb.Fix(s, Around(b, 0.2f, 0.2f));
                for (int j = 0; j < 3; j++)
                {
                    var p = new Vector3[5];
                    for (int k = 0; k < 5; k++) { float t = (i + k * 0.25f) / n, arc = 4f * t * (1f - t); p[k] = Vector3.Lerp(u, v, t) - Y * (sag[j] * arc) + side * (off[j] * Mathf.Min(1f, arc * 4f)); }
                    DetailKit.Tube(s, p, r[j], 0f, false, 7);
                }
                // ties that hold the bundle
                for (int k = 0; k < 2; k++) { float t = (i + 0.25f + k * 0.5f) / n, arc = 4f * t * (1f - t); Vector3 c = Vector3.Lerp(u, v, t) - Y * (0.29f * arc); DetailKit.Box(s, c, V(0.014f, 0.1f * Mathf.Min(1f, arc * 2f) + 0.03f, 0.07f), Quaternion.LookRotation(side, Y), 0f); }
                s.End();
            }
        }
    }
}
