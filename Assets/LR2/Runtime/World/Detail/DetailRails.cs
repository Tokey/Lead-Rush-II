using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>
    /// Feet of railings and fences and the toe boards of decks. The bars belong to LR2BentMetal (their round look is in DetailRails.Bars);
    /// so these parts hang on what carries the railing (deck, stringer), and stay when a post is shot away.
    /// </summary>
    internal sealed partial class DetailRails : DetailFamily
    {
        public override string Id => "rails";
        public override int Budget => 50000;

        private static bool IsFence(DetailHost h) => h.Kind == HostKind.Fence && h.Name.StartsWith("FencePost", StringComparison.Ordinal);
        private static bool IsPanel(DetailHost h) => h.Kind == HostKind.Fence && h.Name.StartsWith("FencePanel", StringComparison.Ordinal);
        public override bool Takes(DetailHost h, DetailMap map) => h.Kind == HostKind.Deck && !h.Name.StartsWith("PipeBridge", StringComparison.Ordinal) || h.Name == "Stringer" || IsFence(h) || IsPanel(h);

        public override void Draw(DetailHost h, DetailMap map, DetailSink s)
        {
            if (h.Kind == HostKind.Deck) Deck(h, map, s);
            else if (IsFence(h)) Fence(h, map, s);
            else if (IsPanel(h)) Panel(h, map, s);
            else Stair(h, map, s);
        }

        private static string Parent(DetailHost h) { int c = h.Path.LastIndexOf('/'); return c > 0 ? h.Path.Substring(0, c) : ""; }
        private static DetailMat Steel(DetailHost post) => post.Has("RustPaint") ? DetailMat.Rust : DetailMat.DarkMetal;

        /// <summary>Railing of a deck: under each post a welded foot (plate, bolts, fillet ring, gussets), from post to post a toe board with a lip,
        /// here and there dented, loose or torn away.</summary>
        private static void Deck(DetailHost h, DetailMap map, DetailSink s)
        {
            float top = h.Size.y * 0.5f;
            var posts = new List<DetailHost>();
            foreach (var o in map.Near(h.Centre, h.Size.magnitude * 0.5f))
            {
                if (o.Name != "Post") continue;
                Vector3 f = h.Local(o.World(new Vector3(0f, -o.Size.y * 0.5f, 0f)));
                if (Mathf.Abs(f.y - top) < 0.05f && Mathf.Abs(f.x) < h.Size.x * 0.5f + 0.06f && Mathf.Abs(f.z) < h.Size.z * 0.5f + 0.06f) posts.Add(o);
            }
            if (posts.Count == 0) return;
            // the order of a set is not the same everywhere
            posts.Sort((a, b) => a.Id.CompareTo(b.Id));
            Vector3 Foot(DetailHost o) { Vector3 f = h.Local(o.World(Vector3.zero)); f.y = top; return f; }
            bool planks = h.Has("Planks");

            // each post to the next one of the same railing
            var bays = new List<(int from, int to, int axis)>();
            var neighbours = new List<Vector3>[posts.Count];
            for (int i = 0; i < posts.Count; i++) neighbours[i] = new List<Vector3>(2);
            for (int i = 0; i < posts.Count; i++)
                for (int axis = 0; axis < 2; axis++)
                {
                    Vector3 way = axis == 0 ? Vector3.right : Vector3.forward, side = axis == 0 ? Vector3.forward : Vector3.right, p = Foot(posts[i]);
                    int next = -1; float best = 2.2f;
                    for (int j = 0; j < posts.Count; j++)
                    {
                        Vector3 d = Foot(posts[j]) - p; float g = Vector3.Dot(d, way);
                        if (g > 0.3f && g < best && Mathf.Abs(Vector3.Dot(d, side)) < 0.03f) { best = g; next = j; }
                    }
                    if (next < 0 || !Railed(map, h, (p + Foot(posts[next])) * 0.5f)) continue;
                    bays.Add((i, next, axis));
                    neighbours[i].Add(way); neighbours[next].Add(-way);
                }

            for (int i = 0; i < posts.Count; i++)
            {
                var o = posts[i];
                Vector3 f = Foot(o);
                // out over the near edge of the deck
                Vector3 away = h.Size.x * 0.5f - Mathf.Abs(f.x) < h.Size.z * 0.5f - Mathf.Abs(f.z) ? new Vector3(f.x < 0f ? -1f : 1f, 0f, 0f) : new Vector3(0f, 0f, f.z < 0f ? -1f : 1f);
                Footing(s, o, f, away, neighbours[i].Count == 1 ? neighbours[i][0] : Vector3.zero, planks);
            }

            foreach (var (from, to, axis) in bays)
            {
                DetailHost a = posts[from];
                Vector3 way = axis == 0 ? Vector3.right : Vector3.forward, side = axis == 0 ? Vector3.forward : Vector3.right, p = Foot(a), e = Foot(posts[to]);
                float inside = Vector3.Dot(p, side) > 0f ? -1f : 1f;
                ToeBoard(s, Steel(a), p, e, way, side * inside, new DetailRng(a.Seed, axis));
            }
        }

        /// <summary>Plate with cut corners, four bolts, the fillet ring round the tube and one or two gussets.</summary>
        private static void Footing(DetailSink s, DetailHost post, Vector3 f, Vector3 away, Vector3 along, bool planks)
        {
            var r = new DetailRng(post.Seed, 7);
            var yaw = Quaternion.AngleAxis(r.Bell() * 2.5f, Vector3.up);
            const float H = 0.065f, C = 0.012f;
            var mat = Steel(post);
            s.Begin(mat, false, 40f);
            Plate(s, f, H, H, C, yaw);
            int lost = r.Chance(0.1f) ? r.Int(0, 4) : -1;
            float d = planks ? 0.01f : 0.012f;
            for (int i = 0; i < 4; i++)
                if (i != lost) DetailKit.Bolt(s, f + Vector3.up * 0.008f + yaw * new Vector3(((i & 1) * 2 - 1) * 0.041f, 0f, ((i >> 1) * 2 - 1) * 0.041f), Vector3.up, d, true, planks ? 0f : 0.014f, r.Range(0f, 1f));
            s.End();
            // the welds: close by only
            s.Begin(mat, false, CloseBy);
            DetailKit.Lathe(s, f + Vector3.up * 0.008f, Vector3.up, new[] { new Vector2(0.031f, 0f), new Vector2(0.0285f, 0.0045f), new Vector2(0.0243f, 0.01f) }, 16);
            var gusset = new[] { new Vector2(0f, 0f), new Vector2(0.036f, 0f), new Vector2(0.036f, 0.008f), new Vector2(0.008f, 0.058f), new Vector2(0f, 0.058f) };
            for (int k = 0; k < 2; k++)
            {
                Vector3 to = k == 0 ? away : along;
                if (to == Vector3.zero || k == 1 && Mathf.Abs(Vector3.Dot(to, away)) > 0.5f) continue;
                DetailKit.Slab(s, gusset, 0.006f, f + Vector3.up * 0.008f + to * 0.023f, Quaternion.LookRotation(Vector3.Cross(to, Vector3.up), Vector3.up));
            }
            s.End();
        }

        /// <summary>Welds, gussets and lugs: the levels before the third, which begins at 14 m in a cell.</summary>
        private const float CloseBy = 14f;

        /// <summary>A plain box at one far level, cut down by the kit's rule for boxes: small ones go, the rim of a thin plate too.</summary>
        private static void Far(DetailSink s, int level, Vector3 c, Vector3 size, Quaternion q, DetailKit.Faces skip = DetailKit.Faces.None)
        {
            float e = s.Error(level), min = Mathf.Min(size.x, Mathf.Min(size.y, size.z)), max = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            if (size.x + size.y + size.z - min - max < e * 0.9f || max < e * 3f) return;
            if (min < e * 0.5f)
            {
                const DetailKit.Faces X = DetailKit.Faces.Ends, Y = DetailKit.Faces.Bottom | DetailKit.Faces.Top, Z = DetailKit.Faces.Back | DetailKit.Faces.Front;
                skip |= min == size.x ? Y | Z : min == size.y ? X | Z : X | Y;
            }
            DetailKit.One(s, level, c, size, q, skip);
        }

        /// <summary>Plate of 8 mm on <paramref name="at"/> with cut corners; a plain slab where the cuts are under a pixel.</summary>
        private static void Plate(DetailSink s, Vector3 at, float x, float z, float cut, Quaternion turn)
        {
            const float T = 0.008f;
            var o = new[] { new Vector2(-x + cut, -z), new Vector2(x - cut, -z), new Vector2(x, -z + cut), new Vector2(x, z - cut), new Vector2(x - cut, z), new Vector2(-x + cut, z), new Vector2(-x, z - cut), new Vector2(-x, -z + cut) };
            Vector3 P(int k, float y) => at + turn * new Vector3(o[k % 8].x, y, o[k % 8].y);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                if (l >= 2) { Far(s, l, at + Vector3.up * (T * 0.5f), new Vector3(x * 2f, T, z * 2f), turn, DetailKit.Faces.Bottom); continue; }
                // closed below too: it stands out over the edge of the deck
                for (int k = 1; k < 7; k++) { s.Tri(P(0, T), P(k, T), P(k + 1, T), Vector3.up); s.Tri(P(0, 0f), P(k, 0f), P(k + 1, 0f), Vector3.down); }
                for (int k = 0; k < 8; k++)
                {
                    Vector2 e = o[(k + 1) % 8] - o[k];
                    s.Quad(P(k, 0f), P(k + 1, 0f), P(k + 1, T), P(k, T), turn * new Vector3(e.y, 0f, -e.x).normalized);
                }
            }
        }

        /// <summary>Toe board of one bay: 100 x 5 mm with a lip into the deck, on a lug from each post. <paramref name="into"/> points into the deck.</summary>
        private static void ToeBoard(DetailSink s, DetailMat mat, Vector3 p, Vector3 e, Vector3 way, Vector3 into, DetailRng r)
        {
            float bay = Vector3.Dot(e - p, way), joint = r.Range(0.003f, 0.009f), what = r.Range(0f, 1f);
            float len = bay - joint, lean = Mathf.Tan(r.Bell() * 2f * Mathf.Deg2Rad), roll = Mathf.Tan(r.Bell() * 0.3f * Mathf.Deg2Rad) * len * 0.5f, lift = r.Range(-0.002f, 0.002f);
            bool gone = what < 0.04f && bay > 0.8f, loose = !gone && what < 0.1f, dent = !gone && !loose && what < 0.24f;
            bool highEnd = r.Chance(0.5f);
            Vector3 mid = (p + e) * 0.5f + into * 0.0285f + Vector3.up * (0.064f + lift);

            // the line of the board: how far along, up and into the deck
            var line = new List<Vector3>(6);
            void At(float x, float up, float deep) => line.Add(mid + way * x + Vector3.up * up + into * deep);
            float h = len * 0.5f;
            if (loose)
            {
                float swing = r.Range(0.025f, 0.045f), kink = Mathf.Min(0.25f, len * 0.4f);
                if (highEnd) { At(-h, -roll, 0f); At(h - kink, roll * 0.5f, 0f); At(h, -0.01f, swing); }
                else { At(-h, -0.01f, swing); At(-h + kink, -roll * 0.5f, 0f); At(h, roll, 0f); }
            }
            else if (dent)
            {
                float peak = r.Range(0.008f, 0.02f) * (r.Chance(0.65f) ? 1f : -0.6f), x = Mathf.Lerp(-h, h, r.Range(0.3f, 0.7f)), w = Mathf.Min(0.12f, len * 0.18f);
                At(-h, -roll, 0f); At(x - w, 0f, 0f); At(x, -0.003f, peak); At(x + w, 0f, 0f); At(h, roll, 0f);
            }
            else { At(-h, -roll, 0f); At(h, roll, 0f); }

            if (!gone)
            {
                s.Begin(mat);
                for (int l = 0; l < s.Levels; l++)
                {
                    if (!s.Level(l)) continue;
                    if (l < 2) Lipped(s, line, way, into, lean);
                    else Far(s, l, mid, new Vector3(bay - 0.006f, 0.1f, 0.005f), Quaternion.LookRotation(Vector3.Cross(way, Vector3.up), Vector3.up));
                }
                s.End();
            }

            // lugs from the posts and their bolts
            s.Begin(mat, false, CloseBy);
            var face = Quaternion.LookRotation(into, Vector3.up);
            for (int k = 0; k < 2; k++)
            {
                Vector3 post = k == 0 ? p : e, toward = k == 0 ? way : -way;
                DetailKit.Box(s, post + into * 0.0245f + toward * 0.028f + Vector3.up * 0.07f, new Vector3(0.028f, 0.04f, 0.003f), face, 0f);
                if (loose && (k == 1) == highEnd) continue;
                if (!gone) DetailKit.Bolt(s, post + into * (0.031f + lean * 0.006f) + toward * 0.018f + Vector3.up * 0.07f, into, 0.008f, false, 0f, k);
            }
            if (gone)
            {
                // what is left of it: a torn stub at one end
                Vector3 post = highEnd ? e : p, toward = highEnd ? -way : way;
                DetailKit.TornPlate(s, post + into * 0.0285f + toward * 0.004f + Vector3.up * 0.064f, new Vector2(0.1f, 0.05f), Quaternion.LookRotation(into, toward), 0.004f, 0.016f, 8f, (int)(what * 100000f));
            }
            s.End();
        }

        /// <summary>The board with its lip along a line of points; u of the section into the deck, v up.</summary>
        private static void Lipped(DetailSink s, List<Vector3> line, Vector3 way, Vector3 into, float lean)
        {
            var section = s_toe;
            int n = section.Length;
            var ring = new Vector3[n]; var before = new Vector3[n];
            for (int i = 0; i < line.Count; i++)
            {
                Vector3 d = (line[Mathf.Min(line.Count - 1, i + 1)] - line[Mathf.Max(0, i - 1)]).normalized;
                Vector3 x = (into - d * Vector3.Dot(into, d)).normalized;
                for (int k = 0; k < n; k++) ring[k] = line[i] + x * (section[k].x + section[k].y * lean) + Vector3.up * section[k].y;
                if (i > 0)
                    for (int k = 0; k < n; k++)
                    {
                        int m = (k + 1) % n;
                        Vector2 g = section[m] - section[k];
                        Vector3 along = ring[k] - before[k], across = before[m] - before[k], normal = Vector3.Cross(across, along).normalized;
                        if (Vector3.Dot(normal, x * g.y - Vector3.up * g.x) < 0f) normal = -normal;
                        s.Quad(before[k], before[m], ring[m], ring[k], normal);
                    }
                if (i == 0 || i == line.Count - 1)
                {
                    Vector3 end = i == 0 ? -d : d;
                    // the wall and the lip
                    s.Quad(ring[0], ring[1], ring[2], ring[5], end);
                    s.Quad(ring[5], ring[2], ring[3], ring[4], end);
                }
                (before, ring) = (ring, before);
            }
        }

        private static readonly Vector2[] s_toe =
        {
            new Vector2(-0.0025f, -0.05f), new Vector2(0.0025f, -0.05f), new Vector2(0.0025f, 0.044f), new Vector2(0.016f, 0.044f), new Vector2(0.016f, 0.05f), new Vector2(-0.0025f, 0.05f)
        };

        /// <summary>A bar runs over this place: the gap between two railings stays open.</summary>
        private static bool Railed(DetailMap map, DetailHost h, Vector3 at)
        {
            foreach (var o in map.Near(h.World(at + Vector3.up * 0.52f), 0.08f)) if (o.Name == "RailMid") return true;
            return false;
        }

        /// <summary>Posts of a stair: a shoe on the upper flange of the stringer with two bolts.</summary>
        private static void Stair(DetailHost h, DetailMap map, DetailSink s)
        {
            string flight = Parent(h);
            float y = h.Size.y * 0.5f;
            var posts = new List<DetailHost>();
            foreach (var o in map.Near(h.Centre, h.Size.z * 0.5f + 0.3f)) if (o.Name == "StairPost" && Parent(o) == flight && Mathf.Abs(h.Local(o.Centre).x) < 0.12f) posts.Add(o);
            posts.Sort((a, b) => a.Id.CompareTo(b.Id));
            foreach (var o in posts)
            {
                // where the middle of the post goes through the upper face
                Vector3 a = h.Local(o.World(new Vector3(0f, -o.Size.y * 0.5f, 0f))), b = h.Local(o.World(new Vector3(0f, o.Size.y * 0.5f, 0f)));
                float t = (y - a.y) / Mathf.Max(0.01f, b.y - a.y);
                if (t < -0.12f || t > 0.6f) continue;
                Vector3 p = Vector3.LerpUnclamped(a, b, t); p.y = y;
                float through = p.z;
                if (Mathf.Abs(p.z) > h.Size.z * 0.5f - 0.04f) p.z = Mathf.Sign(p.z) * (h.Size.z * 0.5f - 0.075f);
                const float W = 0.029f, L = 0.075f, C = 0.008f;
                var mat = Steel(o);
                s.Begin(mat, false, 40f);
                Plate(s, p, W, L, C, Quaternion.identity);
                for (int k = -1; k <= 1; k += 2) DetailKit.Bolt(s, p + new Vector3(0f, 0.008f, k * 0.056f), Vector3.up, 0.012f, true, 0f, k);
                s.End();

                // the post stands plumb on a sloped plate: its weld is an ellipse, and a gusset fills the wide angle
                Vector3 axis = (b - a).normalized, foot = p + axis * (0.008f / Mathf.Max(0.3f, axis.y));
                // at the ends of a flight the shoe sits further in; no weld where the post misses it
                if (Mathf.Abs(through - p.z) > 0.04f) continue;
                foot.z += through - p.z;
                s.Begin(mat, false, CloseBy);
                for (int l = 0; l < s.Levels; l++)
                {
                    if (l > 0 || !s.Level(l)) continue;
                    Ring(s, foot, axis);
                }
                float lean = axis.z / Mathf.Max(0.3f, axis.y), sign = lean > 0f ? -1f : 1f, root = sign * 0.0195f / Mathf.Max(0.3f, axis.y), high = 0.022f;      // nothing over 3 cm from the stringer: fair play
                DetailKit.Slab(s, new[] { new Vector2(root, 0f), new Vector2(root + sign * 0.019f, 0f), new Vector2(root + sign * 0.019f, 0.006f), new Vector2(root + lean * high + sign * 0.005f, high), new Vector2(root + lean * high, high) },
                    0.006f, new Vector3(p.x, p.y + 0.008f, through), Quaternion.LookRotation(Vector3.left, Vector3.up));
                s.End();
            }
        }

        /// <summary>5 mm fillet where a 40 mm post meets the top of its shoe (the plane through <paramref name="foot"/>, facing up).</summary>
        private static void Ring(DetailSink s, Vector3 foot, Vector3 axis)
        {
            const int Sides = 12;
            const float R = 0.0198f;
            Vector3 x = Vector3.Cross(Vector3.up, axis).sqrMagnitude > 1e-6f ? Vector3.Cross(Vector3.up, axis).normalized : Vector3.right, z = Vector3.Cross(x, axis);
            int p0 = 0, p1 = 0, p2 = 0;
            for (int k = 0; k <= Sides; k++)
            {
                float w = (k % Sides) * Mathf.PI * 2f / Sides;
                Vector3 e = x * Mathf.Cos(w) + z * Mathf.Sin(w);
                // where the side of the tube at this angle goes through the plate
                Vector3 on = foot + e * R - axis * (e.y * R / axis.y);
                Vector3 out2 = new Vector3(e.x, 0f, e.z).normalized;
                int a = s.V(on + out2 * 0.0055f, (Vector3.up + out2 * 0.4f).normalized, new Vector2(k * 0.011f, 0f));
                int b = s.V(on + out2 * 0.0025f + Vector3.up * 0.0025f, (Vector3.up + out2).normalized, new Vector2(k * 0.011f, 0.004f));
                int c = s.V(on + axis * 0.0055f, (out2 + Vector3.up * 0.4f).normalized, new Vector2(k * 0.011f, 0.008f));
                if (k > 0) { s.Q(p0, a, b, p1); s.Q(p1, b, c, p2); }
                p0 = a; p1 = b; p2 = c;
            }
        }

        /// <summary>Fence post: concrete footing that stands a little out of the ground, plate, bolts and two ribs.</summary>
        private static void Fence(DetailHost h, DetailMap map, DetailSink s)
        {
            Vector3 foot = h.World(new Vector3(0f, -h.Size.y * 0.5f, 0f));
            float floor = map.FloorAt(foot + Vector3.up * 0.2f), y = Mathf.Max(-h.Size.y * 0.5f, h.Local(new Vector3(foot.x, floor, foot.z)).y);
            // on the edge of a sidewalk there is no room for a footing
            for (int k = 0; k < 4; k++) if (Mathf.Abs(map.FloorAt(foot + new Vector3((k & 1) * 0.6f - 0.3f, 0.2f, (k >> 1) * 0.6f - 0.3f)) - floor) > 0.03f) return;
            var r = new DetailRng(h.Seed);
            float up = r.Range(0.015f, 0.04f);
            var q = Quaternion.AngleAxis(r.Range(-9f, 9f), Vector3.up);
            s.Begin(DetailMat.Concrete);
            DetailKit.ChippedBox(s, new Vector3(0f, y + up * 0.5f - 0.03f, 0f), new Vector3(0.42f, up + 0.06f, 0.42f), q, 0.018f, h.Seed, DetailKit.Faces.Bottom, 0.14f);
            s.End();
            s.Begin(DetailMat.Rust, false, 40f);
            DetailKit.FootPlate(s, new Vector3(0f, y + up, 0f), Vector3.up, Vector3.right, new Vector2(0.22f, 0.22f), 0.01f, 0.016f, 0.02f);
            for (int k = 0; k < 4; k++)
            {
                if (k == 1 || k == 3) continue;     // the panels are there
                var t = Quaternion.AngleAxis(k * 90f + 90f, Vector3.up);
                DetailKit.Slab(s, new[] { new Vector2(0f, 0f), new Vector2(0.055f, 0f), new Vector2(0.055f, 0.012f), new Vector2(0.012f, 0.07f), new Vector2(0f, 0.07f) }, 0.008f, new Vector3(0f, y + up + 0.01f, 0f) + t * new Vector3(0.045f, 0f, 0f), t);
            }
            s.End();
        }

        /// <summary>Hoarding panel of box profile sheet: ribs, side laps, valley screws, folded capping, end trims, a bottom angle and clamps to the post,
        /// all on the side of the play and in front of the old face, which is the valley of the sheet. In halves and thirds, as the sheet can be shot open.</summary>
        private static void Panel(DetailHost h, DetailMap map, DetailSink s)
        {
            var r = new DetailRng(h.Seed);
            float len = h.Length, high = h.Height, face = h.Thick * 0.5f;
            var m = h.WallSpace;
            float side = Vector3.Dot(h.WorldDir(m.MultiplyVector(Vector3.forward)), h.Centre) < 0f ? 1f : -1f;
            s.At = m;
            var mat = h.Materials.Length > 0 ? DetailMat.Host : DetailMat.Rust;
            // 0 sound, 1 two ribs kicked, 2 patched, 3 a capping and a bottom rail length loose
            int v = r.Int(0, 4);
            int n = Mathf.Max(4, Mathf.RoundToInt((len - 0.34f) / 0.2f) + 1);
            float pitch = (len - 0.34f) / (n - 1);
            var x = new float[n];
            for (int i = 0; i < n; i++) x[i] = 0.17f + i * pitch + r.Range(-0.004f, 0.004f);
            int kicked = v == 1 ? r.Int(1, n - 2) : -9, patched = v == 2 ? r.Int(1, n - 2) : -9;
            float kick = r.Range(0.35f, 0.75f);
            var wear = new DetailRng(h.Seed, 3);
            var line = new List<Vector3>(5);    // of one rib: y, how far the crown stands out, half its width

            for (int half = 0; half < 2; half++)
                for (int i = 0; i < n; i++)
                {
                    float y0 = half == 0 ? 0.085f + r.Range(0f, 0.008f) : high * 0.5f, y1 = half == 0 ? high * 0.5f : high - 0.02f;
                    float deep = r.Range(0.024f, 0.027f), a = x[i] - RibBase, b = x[i] + RibBase;
                    bool lap = i % 5 == 4;
                    line.Clear();
                    line.Add(new Vector3(y0, deep, RibCrown));
                    if (half == 0 && (i == kicked || i == kicked + 1))
                    {
                        float at = kick + (i - kicked) * 0.03f;
                        line.Add(new Vector3(at - 0.11f, deep, RibCrown)); line.Add(new Vector3(at, 0.005f, 0.024f)); line.Add(new Vector3(at + 0.11f, deep, RibCrown));
                    }
                    line.Add(new Vector3(y1, deep, RibCrown));

                    // the screws of the valley right of this rib, one in twelve lost
                    bool screwed = i % 2 == 0 && i < n - 1 && i != patched;
                    float sy = half == 0 ? 0.2f : high - 0.22f, sx = screwed ? (x[i] + x[i + 1]) * 0.5f + wear.Range(-0.006f, 0.006f) : 0f, turn = wear.Range(0f, 1.57f);
                    sy += wear.Range(-0.005f, 0.005f);
                    if (wear.Chance(1f / 12f)) screwed = false;

                    s.Begin(mat);
                    s.Fix(Rect.MinMaxRect(i == 0 ? 0f : a, half == 0 ? 0f : high * 0.5f, i == n - 1 ? len : screwed ? Mathf.Max(b, sx + 0.012f) : b, half == 0 ? high * 0.5f : high));
                    for (int l = 0; l < s.Levels; l++)
                    {
                        if (!s.Level(l) || l > 2) continue;
                        if (l == 2)
                        {
                            Vector3 lo = new Vector3(a, y0, side * (face - 0.001f)), hi = new Vector3(a, y1, side * (face - 0.001f)), across = Vector3.right * (RibBase * 2f);
                            Vector3 c0 = new Vector3(x[i], y0, side * (face + 0.027f)), c1 = new Vector3(x[i], y1, c0.z);
                            Flat(s, lo, c0, c1, hi, new Vector3(-1f, 0f, side));
                            Flat(s, lo + across, c0, c1, hi + across, new Vector3(1f, 0f, side));
                            continue;
                        }
                        Rib(s, x[i], face, side, line, half == 0);
                        float end = i == 0 ? 0f : i == n - 1 ? len : -1f;
                        if (end >= 0f) Trim(s, end, end == 0f ? 1f : -1f, half == 0 ? 0.085f : high * 0.5f, half == 0 ? high * 0.5f : high - 0.052f, face, side, l == 0);
                        if (l > 0) continue;
                        if (lap)
                        {
                            float u = b - 0.002f, w = b + 0.014f, z = side * (face + 0.0025f), z0 = side * (face - 0.001f);
                            Flat(s, new Vector3(u, y0, z), new Vector3(w, y0, z), new Vector3(w, y1, z), new Vector3(u, y1, z), new Vector3(0f, 0f, side));
                            Flat(s, new Vector3(w, y0, z0), new Vector3(w, y0, z), new Vector3(w, y1, z), new Vector3(w, y1, z0), Vector3.right);
                        }
                        if (screwed) Screw(s, new Vector3(sx, sy, side * (face - 0.0005f)), side, turn);
                    }
                    s.End();
                }

            Capping(h, s, mat, len, high, face, side, v);
            BottomRail(h, s, mat, len, face, side, v);
            if (v == 2) Patch(h, s, h.Has("Rust") ? mat : DetailMat.Rust, (x[patched] + x[patched + 1]) * 0.5f, (x[patched + 1] - x[patched]) * 0.5f - RibBase, face, side);
            Posts(h, map, s, mat, m, len, high, face, side);
        }

        private const float RibBase = 0.034f, RibCrown = 0.012f;

        /// <summary>Quad whose normal comes from its corners, turned to the side of <paramref name="hint"/>.</summary>
        private static void Flat(DetailSink s, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 hint)
        {
            Vector3 n = Vector3.Cross(c - a, d - b).normalized;
            s.Quad(a, b, c, d, Vector3.Dot(n, hint) < 0f ? -n : n);
        }

        /// <summary>One half of a rib along its line: crown and two flanks, closed at the outer end.</summary>
        private static void Rib(DetailSink s, float x, float face, float side, List<Vector3> line, bool lower)
        {
            float z0 = side * (face - 0.001f);
            for (int k = 1; k < line.Count; k++)
            {
                Vector3 p = line[k - 1], q = line[k];
                float zp = side * (face + p.y), zq = side * (face + q.y);
                Flat(s, new Vector3(x - p.z, p.x, zp), new Vector3(x + p.z, p.x, zp), new Vector3(x + q.z, q.x, zq), new Vector3(x - q.z, q.x, zq), new Vector3(0f, 0f, side));
                for (int e = -1; e <= 1; e += 2)
                    Flat(s, new Vector3(x + e * RibBase, p.x, z0), new Vector3(x + e * p.z, p.x, zp), new Vector3(x + e * q.z, q.x, zq), new Vector3(x + e * RibBase, q.x, z0), new Vector3(e, 0f, side));
            }
            Vector3 end = line[lower ? 0 : line.Count - 1];
            float z = side * (face + end.y);
            s.Quad(new Vector3(x - RibBase, end.x, z0), new Vector3(x - end.z, end.x, z), new Vector3(x + end.z, end.x, z), new Vector3(x + RibBase, end.x, z0), lower ? Vector3.down : Vector3.up);
        }

        /// <summary>Flashing over a free end of the sheet: a raised strip, its chamfer to the face and its outer edge.</summary>
        private static void Trim(DetailSink s, float end, float into, float y0, float y1, float face, float side, bool near)
        {
            float z = side * (face + 0.016f), z0 = side * (face - 0.001f), a = end + into * 0.034f, b = end + into * 0.046f;
            Flat(s, new Vector3(end, y0, z), new Vector3(a, y0, z), new Vector3(a, y1, z), new Vector3(end, y1, z), new Vector3(0f, 0f, side));
            if (!near) return;
            Flat(s, new Vector3(a, y0, z), new Vector3(b, y0, z0), new Vector3(b, y1, z0), new Vector3(a, y1, z), new Vector3(into, 0f, side));
            Flat(s, new Vector3(end, y0, z0), new Vector3(end, y0, z), new Vector3(end, y1, z), new Vector3(end, y1, z0), new Vector3(-into, 0f, 0f));
        }

        /// <summary>Screw on its washer: a low pyramid of 19 mm.</summary>
        private static void Screw(DetailSink s, Vector3 c, float side, float turn)
        {
            Vector3 top = c + new Vector3(0f, 0f, side * 0.0075f);
            for (int k = 0; k < 4; k++)
            {
                float a = turn + k * Mathf.PI * 0.5f, b = a + Mathf.PI * 0.5f;
                Vector3 p = c + new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * 0.0125f, q = c + new Vector3(Mathf.Cos(b), Mathf.Sin(b), 0f) * 0.0125f;
                Vector3 to = Vector3.Cross(q - p, top - p).normalized;
                s.Tri(p, q, top, to.z * side < 0f ? -to : to);
            }
        }

        /// <summary>Folded capping in three lengths: both lips over the sheet, chamfered top and on the side of the play a drip kick.</summary>
        private static void Capping(DetailHost h, DetailSink s, DetailMat mat, float len, float high, float face, float side, int v)
        {
            var r = new DetailRng(h.Seed, 4);
            int loose = v == 3 ? r.Int(0, 3) : -1;
            float lip = face + 0.032f;
            // height under or over the top of the sheet, and how far from its middle (towards the play: positive)
            var full = new[] { new Vector2(-0.052f, face - 0.001f), new Vector2(-0.052f, face + 0.04f), new Vector2(-0.042f, lip), new Vector2(0.014f, lip), new Vector2(0.021f, face + 0.023f),
                               new Vector2(0.021f, -face - 0.023f), new Vector2(0.014f, -lip), new Vector2(-0.042f, -lip), new Vector2(-0.042f, -face + 0.001f) };
            var plain = new[] { new Vector2(-0.046f, face - 0.001f), new Vector2(-0.046f, lip), new Vector2(0.021f, lip), new Vector2(0.021f, -lip), new Vector2(-0.042f, -lip) };
            for (int i = 0; i < 3; i++)
            {
                float a = i * len / 3f, b = a + len / 3f, u = i == 0 ? a : a + 0.002f, w = i == 2 ? b : b - 0.002f;
                float drop = r.Range(0f, 0.005f), roll = r.Bell() * 0.003f, at0 = -drop - roll, at1 = -drop + roll;
                if (i == loose) { if (r.Chance(0.5f)) at0 -= 0.018f; else at1 -= 0.018f; }
                Vector3 P(Vector2 p, bool far) => new Vector3(far ? w : u, high + p.x + (far ? at1 : at0), side * p.y);
                s.Begin(mat);
                s.Fix(Rect.MinMaxRect(a, high - 0.15f, b, high));
                for (int l = 0; l < s.Levels; l++)
                {
                    if (!s.Level(l)) continue;
                    if (l > 1) { DetailKit.One(s, l, new Vector3((a + b) * 0.5f, high - 0.008f, 0f), new Vector3(b - a, 0.05f, h.Thick + 0.052f), Quaternion.identity, (i > 0 ? DetailKit.Faces.Left : 0) | (i < 2 ? DetailKit.Faces.Right : 0)); continue; }
                    var line = l == 0 ? full : plain;
                    // the joints are under a pixel from here on: closed up, so nothing is seen through them
                    if (l == 1) { u = a; w = b; }
                    for (int k = 1; k < line.Length; k++)
                    {
                        // outward of a line that runs from the soffit in front over the top to the back
                        Vector2 g = line[k] - line[k - 1];
                        Flat(s, P(line[k - 1], false), P(line[k - 1], true), P(line[k], true), P(line[k], false), new Vector3(0f, -g.y, side * g.x));
                    }
                    for (int e = 0; e < 2; e++)
                    {
                        bool far = e == 1;
                        Vector3 way = far ? Vector3.right : Vector3.left;
                        if (l > 0)
                        {
                            if (far ? i == 2 : i == 0) Flat(s, P(plain[4], far), P(plain[1], far), P(plain[2], far), P(plain[3], far), way);
                            continue;
                        }
                        // every end is closed: also through the narrow joints no inside is seen
                        Flat(s, P(full[7], far), P(full[2], far), P(full[3], far), P(full[6], far), way);
                        Flat(s, P(full[6], far), P(full[3], far), P(full[4], far), P(full[5], far), way);
                        Flat(s, P(full[0], far), P(full[1], far), P(full[2], far), P(new Vector2(-0.042f, face - 0.001f), far), way);
                    }
                }
                s.End();
            }
        }

        /// <summary>Angle along the foot of the sheet with a sloped top, in three lengths.</summary>
        private static void BottomRail(DetailHost h, DetailSink s, DetailMat mat, float len, float face, float side, int v)
        {
            var r = new DetailRng(h.Seed, 5);
            int loose = v == 3 ? r.Int(0, 3) : -1;
            float z0 = side * (face - 0.001f);
            for (int i = 0; i < 3; i++)
            {
                float a = i * len / 3f, b = a + len / 3f, u = i == 0 ? a : a + 0.0015f, w = i == 2 ? b : b - 0.0015f;
                float at0 = 0f, at1 = 0f, sag = -r.Range(0f, 0.003f);
                if (r.Chance(0.5f)) at0 = sag; else at1 = sag;
                if (i == loose) { if (r.Chance(0.5f)) at0 = 0.012f; else at1 = 0.012f; }
                // a lifted length stands over the floor line of fair play: flatter than the others
                float z = side * (face + (i == loose ? 0.029f : 0.038f));
                Vector3 P(float y, float at, bool far) => new Vector3(far ? w : u, y + (far ? at1 : at0), at);
                s.Begin(mat);
                s.Fix(Rect.MinMaxRect(a, 0f, b, 0.15f));
                for (int l = 0; l < s.Levels; l++)
                {
                    if (!s.Level(l) || l > 2) continue;
                    Flat(s, P(0.006f, z, false), P(0.006f, z, true), P(0.078f, z, true), P(0.078f, z, false), new Vector3(0f, 0f, side));
                    if (l == 2) continue;
                    Flat(s, P(0.078f, z, false), P(0.078f, z, true), P(0.096f, z0, true), P(0.096f, z0, false), new Vector3(0f, 1f, side));
                    if (l == 0 || i == 0) Flat(s, P(0.006f, z0, false), P(0.006f, z, false), P(0.078f, z, false), P(0.096f, z0, false), Vector3.left);
                    if (l == 0 || i == 2) Flat(s, P(0.006f, z0, true), P(0.006f, z, true), P(0.078f, z, true), P(0.096f, z0, true), Vector3.right);
                    if (l == 0) Flat(s, P(0.006f, z0, false), P(0.006f, z0, true), P(0.006f, z, true), P(0.006f, z, false), Vector3.down);
                }
                s.End();
            }
        }

        /// <summary>A plate screwed over a hole in one valley, wide enough to ride up both ribs, with a sloped rim above and below.
        /// <paramref name="flat"/> is half the width of the valley between the feet of the ribs.</summary>
        private static void Patch(DetailHost h, DetailSink s, DetailMat mat, float x, float flat, float face, float side)
        {
            var r = new DetailRng(h.Seed, 6);
            float tall = r.Range(0.25f, 0.45f), y = r.Range(0.5f, 1.3f), tip = r.Range(-0.05f, 0.05f), wide = flat + 0.016f;
            // across the plate: from the middle of the valley, and how far out of the face
            var line = new[] { new Vector2(-wide, 0.026f), new Vector2(-flat + 0.002f, 0.009f), new Vector2(flat - 0.002f, 0.009f), new Vector2(wide, 0.026f) };
            Vector3 P(Vector2 p, float up, float back) => new Vector3(x + p.x, y + up + p.x * tip, side * (face + p.y - back));
            s.Begin(mat);
            s.Fix(Rect.MinMaxRect(x - wide - 0.005f, y - tall * 0.5f - 0.015f, x + wide + 0.005f, y + tall * 0.5f + 0.015f));
            for (int l = 0; l < 2 && l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float up = tall * 0.5f;
                for (int k = 1; k < line.Length; k++)
                {
                    Vector2 a = line[k - 1], b = line[k];
                    Flat(s, P(a, -up, 0f), P(b, -up, 0f), P(b, up, 0f), P(a, up, 0f), new Vector3(0f, 0f, side));
                    if (l > 0) continue;
                    for (int e = -1; e <= 1; e += 2)
                        Flat(s, P(a, e * up, 0f), P(b, e * up, 0f), P(b, e * (up + 0.009f), 0.009f), P(a, e * (up + 0.009f), 0.009f), new Vector3(0f, e, side));
                }
                if (l > 0) continue;
                for (int e = -1; e <= 1; e += 2)
                {
                    Vector2 p = line[e < 0 ? 0 : 3], q = p + new Vector2(e * 0.004f, 0f);
                    Flat(s, P(p, -up, 0f), P(q, -up, 0.01f), P(q, up, 0.01f), P(p, up, 0f), new Vector3(e, 0f, side));
                }
                for (int k = 0; k < 4; k++) Screw(s, P(new Vector2(((k & 1) * 2 - 1) * (flat - 0.018f), 0.0085f), ((k >> 1) * 2 - 1) * (up - 0.025f), 0f), side, r.Range(0f, 1.57f));
            }
            s.End();
        }

        /// <summary>A fence post seen from one panel, in that panel's wall space: its edges at the side of the play (x, and z at the foot and per
        /// metre up), and how far the next panel's sheet stands in front of this one (at the foot and per metre up).</summary>
        private struct PostSeen
        {
            public float x0, x1, z0, z1, rise;      // z of each edge at y = 0, the same rise per metre
            public bool other; public float d0, d1, top; public bool first;
            public float Front(float face, float side) => Mathf.Max(side * z0, side * z1) - face;
            /// <summary>Whether this panel's sheet is the front one at this height.</summary>
            public bool Mine(float y) => !other || y > top || d0 + d1 * y < (first ? -1e-4f : 1e-4f);
        }

        private static float SideOf(DetailHost h) => Vector3.Dot(h.WorldDir(h.WallSpace.MultiplyVector(Vector3.forward)), h.Centre) < 0f ? 1f : -1f;

        /// <summary>The posts that stand behind or through this panel. Where a post stays nearly behind the sheet a joint strip covers it, with saddle
        /// clamps on the strip. Where it stands further out it is shown as a steel post in front of the sheet: two edge lips and bolt heads. Two panels
        /// share each post: at every height the one whose sheet is in front draws.</summary>
        private static void Posts(DetailHost h, DetailMap map, DetailSink s, DetailMat mat, Matrix4x4 m, float len, float high, float face, float side)
        {
            var posts = new List<DetailHost>(2);
            var panels = new List<DetailHost>(4);
            foreach (var o in map.Near(h.Centre, len * 0.5f + 0.3f))
                if (IsFence(o)) posts.Add(o);
                else if (IsPanel(o) && o.Id != h.Id) panels.Add(o);
            posts.Sort((a, b) => a.Id.CompareTo(b.Id));
            panels.Sort((a, b) => a.Id.CompareTo(b.Id));
            var back = DetailSink.Inverse(h.ToWorld * m);
            foreach (var o in posts)
            {
                // the four upright edges; the two nearest the play are those of the face that is seen
                var foot = new Vector3[4]; var head = new Vector3[4];
                for (int k = 0; k < 4; k++)
                {
                    float cx = (k & 1) == 0 ? -o.Size.x * 0.5f : o.Size.x * 0.5f, cz = (k & 2) == 0 ? -o.Size.z * 0.5f : o.Size.z * 0.5f;
                    foot[k] = back.MultiplyPoint3x4(o.World(new Vector3(cx, -o.Size.y * 0.5f, cz)));
                    head[k] = back.MultiplyPoint3x4(o.World(new Vector3(cx, o.Size.y * 0.5f, cz)));
                }
                if (head[0].y - foot[0].y < 0.5f) continue;
                float rise = (head[0].z - foot[0].z) / (head[0].y - foot[0].y);
                float At0(int k) => foot[k].z - rise * foot[k].y;
                int a = 0, b = -1;
                for (int k = 1; k < 4; k++) if (side * At0(k) > side * At0(a)) a = k;
                for (int k = 0; k < 4; k++) if (k != a && (b < 0 || side * At0(k) > side * At0(b))) b = k;
                if (foot[b].x < foot[a].x) (a, b) = (b, a);
                var p = new PostSeen { x0 = foot[a].x, x1 = foot[b].x, z0 = At0(a), z1 = At0(b), rise = rise };
                float x = (p.x0 + p.x1) * 0.5f, wide = (p.x1 - p.x0) * 0.5f;
                float proud0 = p.Front(face, side), proud1 = side * rise;
                // in the line of this panel and near it
                if (x < 0f || x > len || proud0 + proud1 * high * 0.5f > 0.3f || proud0 + proud1 * high * 0.5f < -0.2f) continue;

                foreach (var n in panels)
                {
                    var theirs = n.ToWorld * n.WallSpace;
                    var into = DetailSink.Inverse(theirs);
                    Vector3 at = into.MultiplyPoint3x4(o.Centre);
                    if (at.x < 0f || at.x > n.Length || Mathf.Abs(at.z) > 0.4f) continue;
                    if (Mathf.Abs(Vector3.Dot(n.WorldDir(n.WallSpace.MultiplyVector(Vector3.right)), h.WorldDir(m.MultiplyVector(Vector3.right)))) < 0.9f) continue;
                    float z = SideOf(n) * n.Thick * 0.5f;
                    Vector3 low = back.MultiplyPoint3x4(theirs.MultiplyPoint3x4(new Vector3(at.x, 0f, z))), up = back.MultiplyPoint3x4(theirs.MultiplyPoint3x4(new Vector3(at.x, n.Height, z)));
                    float d1 = side * (up.z - low.z) / Mathf.Max(0.5f, up.y - low.y);
                    p.other = true; p.d1 = d1; p.d0 = side * low.z - face - d1 * low.y; p.top = up.y; p.first = n.Id < h.Id;
                    break;
                }

                // the heights at which something changes
                var cuts = new List<float>(10) { 0.02f, 0.092f, high * 0.5f, high - 0.052f, high - 0.002f };
                void Cut(float y) { if (y > 0.02f && y < high - 0.002f) cuts.Add(y); }
                if (Mathf.Abs(proud1) > 1e-4f) { Cut((JointAt - proud0) / proud1); Cut((0.045f - proud0) / proud1); }
                if (p.other)
                {
                    Cut(p.top);
                    if (Mathf.Abs(p.d1) > 1e-4f) Cut(-p.d0 / p.d1);
                }
                cuts.Sort();
                // neighbouring stretches of one kind are one piece; a new piece starts half way up, as the sheet does
                int kind = 0; float from = 0f, to = 0f;
                void Flush()
                {
                    if (kind == 1) Joint(s, mat, x, wide, from, to, len, face, side);
                    else if (kind == 2) Lips(h, s, p, from, to, len, side);
                    kind = 0;
                }
                for (int c = 1; c < cuts.Count; c++)
                {
                    float y0 = cuts[c - 1], y1 = cuts[c], ym = (y0 + y1) * 0.5f, proud = proud0 + proud1 * ym;
                    if (y1 - y0 < 0.001f) continue;
                    bool sheet = ym > 0.092f && ym < high - 0.052f;
                    // past the capping and the bottom rail only a post that stands in front of them
                    int now = !p.Mine(ym) || !sheet && proud <= 0.045f ? 0 : proud <= JointAt ? 1 : 2;
                    if (now != kind || Mathf.Abs(y0 - high * 0.5f) < 0.001f) { Flush(); kind = now; from = y0; }
                    to = y1;
                }
                Flush();

                // clamps: at the usual heights, moved along the post to where it is near enough to the sheet
                float Over(float y) => proud0 + proud1 * y - (p.other && y <= p.top ? Mathf.Max(0f, p.d0 + p.d1 * y) : 0f);
                float last = -1f;
                for (int k = 0; k < 3; k++)
                {
                    float want = k == 0 ? 0.45f : k == 1 ? high * 0.5f : high - 0.42f;
                    for (int t = 0; t < 9; t++)
                    {
                        float y = want + (t + 1) / 2 * ((t & 1) == 0 ? -0.09f : 0.09f);
                        if (y < 0.3f || y > high - 0.3f || Over(y - 0.035f) > JointAt || Over(y + 0.035f) > JointAt) continue;
                        if (y - last > 0.3f)
                        {
                            last = y;
                            if (p.Mine(y)) Clamp(h, s, mat, Mathf.Clamp(x, wide + 0.031f, len - wide - 0.031f), y, wide, len, face, side);
                        }
                        break;
                    }
                }
            }
        }

        /// <summary>How far a post may stand out of the sheet and still be covered.</summary>
        private const float JointAt = 0.022f;

        /// <summary>Joint strip of the sheet's own metal over a post: a flat front, chamfered down to the face.</summary>
        private static void Joint(DetailSink s, DetailMat mat, float x, float wide, float y0, float y1, float len, float face, float side)
        {
            if (y1 - y0 < 0.004f) return;
            float z = side * (face + 0.023f), z0 = side * (face - 0.001f);
            float a = Mathf.Max(0f, x - wide - 0.015f), b = Mathf.Min(len, x + wide + 0.015f), u = Mathf.Max(a, x - wide - 0.001f), w = Mathf.Min(b, x + wide + 0.001f);
            s.Begin(mat, false, y1 - y0 < 0.12f ? 40f : 0f);
            s.Fix(Rect.MinMaxRect(a, y0, b, y1));
            for (int l = 0; l < 3 && l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                Flat(s, new Vector3(u, y0, z), new Vector3(w, y0, z), new Vector3(w, y1, z), new Vector3(u, y1, z), new Vector3(0f, 0f, side));
                Flat(s, new Vector3(a, y0, z0), new Vector3(u, y0, z), new Vector3(u, y1, z), new Vector3(a, y1, z0), new Vector3(-1f, 0f, side));
                Flat(s, new Vector3(b, y0, z0), new Vector3(w, y0, z), new Vector3(w, y1, z), new Vector3(b, y1, z0), new Vector3(1f, 0f, side));
                if (l > 0) continue;
                for (int e = 0; e < 2; e++)
                {
                    float y = e == 0 ? y0 : y1;
                    s.Quad(new Vector3(a, y, z0), new Vector3(u, y, z), new Vector3(w, y, z), new Vector3(b, y, z0), e == 0 ? Vector3.down : Vector3.up);
                }
            }
            s.End();
        }

        /// <summary>A post in front of the sheet: a lip of 10 mm along both edges of its face, 6 mm proud, and a bolt head every 0.4 m.</summary>
        private static void Lips(DetailHost h, DetailSink s, PostSeen p, float y0, float y1, float len, float side)
        {
            // a point of the post's face: u from one edge to the other, out of it towards the play
            Vector3 P(float u, float y, float outward) => new Vector3(Mathf.LerpUnclamped(p.x0, p.x1, u), y, Mathf.LerpUnclamped(p.z0, p.z1, u) + p.rise * y + side * outward);
            if (y1 - y0 < 0.004f) return;
            float ten = 0.01f / Mathf.Max(0.04f, p.x1 - p.x0);
            s.Begin(DetailMat.Rust, false, y1 - y0 < 0.12f ? 40f : 0f);
            s.Fix(Rect.MinMaxRect(Mathf.Clamp(p.x0, 0f, len - 0.01f), y0, Mathf.Clamp(p.x1, 0.01f, len), y1));
            for (int l = 0; l < 3 && l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                for (int k = 0; k < 2; k++)
                {
                    float a = k == 0 ? 0f : 1f - ten, b = a + ten;
                    Flat(s, P(a, y0, 0.006f), P(b, y0, 0.006f), P(b, y1, 0.006f), P(a, y1, 0.006f), new Vector3(0f, 0f, side));
                    if (l == 2) continue;
                    Flat(s, P(a, y0, -0.001f), P(a, y0, 0.006f), P(a, y1, 0.006f), P(a, y1, -0.001f), Vector3.left);
                    Flat(s, P(b, y0, -0.001f), P(b, y0, 0.006f), P(b, y1, 0.006f), P(b, y1, -0.001f), Vector3.right);
                    if (l > 0) continue;
                    Flat(s, P(a, y0, -0.001f), P(b, y0, -0.001f), P(b, y0, 0.006f), P(a, y0, 0.006f), Vector3.down);
                    Flat(s, P(a, y1, -0.001f), P(b, y1, -0.001f), P(b, y1, 0.006f), P(a, y1, 0.006f), Vector3.up);
                }
                if (l > 1) continue;
                // bolts at fixed heights, so the pieces of one post agree
                for (float y = 0.24f; y < y1 - 0.02f; y += 0.4f)
                {
                    if (y < y0 + 0.02f) continue;
                    Head(s, P(0.5f, y, 0f), side, 0.4f + y * 2.3f);
                }
            }
            s.End();
        }

        /// <summary>Bolt head of 26 mm, 9 mm high.</summary>
        private static void Head(DetailSink s, Vector3 c, float side, float turn)
        {
            Vector3 up = new Vector3(0f, 0f, side);
            Vector3 P(int k, float r, float high) { float a = turn + k * Mathf.PI * 0.5f; return c + new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f) + up * high; }
            for (int k = 0; k < 4; k++)
            {
                float a = turn + (k + 0.5f) * Mathf.PI * 0.5f;
                Flat(s, P(k, 0.018f, -0.001f), P(k + 1, 0.018f, -0.001f), P(k + 1, 0.012f, 0.009f), P(k, 0.012f, 0.009f), new Vector3(Mathf.Cos(a), Mathf.Sin(a), side));
            }
            s.Quad(P(0, 0.012f, 0.009f), P(1, 0.012f, 0.009f), P(2, 0.012f, 0.009f), P(3, 0.012f, 0.009f), up);
        }

        /// <summary>Flat bar bent over the joint strip, with a screw through each ear into the sheet. <paramref name="wide"/>: half the post.</summary>
        private static void Clamp(DetailHost h, DetailSink s, DetailMat mat, float x, float y, float wide, float len, float face, float side)
        {
            var r = new DetailRng(h.Seed, 8 + (int)(y * 10f));
            float tip = r.Bell() * 0.004f, front = wide + 0.004f, knee = wide + 0.017f, end = wide + 0.031f;
            // an ear that reaches the end trim lies on it
            float left = x - end < 0.044f ? 0.018f : 0.005f, right = x + end > len - 0.044f ? 0.018f : 0.005f;
            var line = new[] { new Vector2(-end, -0.001f), new Vector2(-end, left), new Vector2(-knee, left), new Vector2(-front, 0.028f), new Vector2(front, 0.028f),
                               new Vector2(knee, right), new Vector2(end, right), new Vector2(end, -0.001f) };
            Vector3 P(int k, float up) => new Vector3(x + line[k].x, y + up + line[k].x * tip / end, side * (face + line[k].y));
            s.Begin(mat);
            s.Fix(Rect.MinMaxRect(Mathf.Max(0f, x - end - 0.001f), y - 0.045f, Mathf.Min(len, x + end + 0.001f), y + 0.045f));
            for (int l = 0; l < 2 && l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                const float H = 0.033f;
                for (int k = 1; k < line.Length; k++)
                {
                    Vector2 g = line[k] - line[k - 1];
                    Flat(s, P(k - 1, -H), P(k, -H), P(k, H), P(k - 1, H), new Vector3(-g.y, 0f, side * g.x));
                    if (l > 0) continue;
                    // top and bottom of the bar, down to the sheet
                    for (int e = -1; e <= 1; e += 2)
                    {
                        Vector3 a = P(k - 1, e * H), b = P(k, e * H), c = b, d = a;
                        c.z = d.z = side * (face - 0.001f);
                        if (Mathf.Abs(b.x - a.x) > 0.001f) Flat(s, a, b, c, d, new Vector3(0f, e, 0f));
                    }
                }
                if (l == 0)
                    for (int e = -1; e <= 1; e += 2) Screw(s, new Vector3(x + e * (end - 0.008f), y + e * tip, side * (face + (e < 0 ? left : right))), side, r.Range(0f, 1.57f));
            }
            s.End();
        }
    }
}
