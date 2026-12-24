using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>Steel roof of a hall: IPE 300 rafters each 4 to 6 m, Z purlins each 1.5 m, trapezoid sheet 35 / 207,
    /// fly braces, eaves struts, ridge tie and bracing with gussets.</summary>
    internal sealed partial class DetailRoofs
    {
        private const float Rib = 0.035f, Purlin = 0.18f, Rafter = 0.30f, Pitch = 0.207f, Rise = 0.095f;

        private static void Hall(DetailWork w)
        {
            var c = w.C;
            float[] frames = Frames(c, w.Map);
            var bays = new List<float> { -c.Hx };
            bays.AddRange(frames); bays.Add(c.Hx);
            var rows = Rows(c);
            var tiles = new List<float> { bays[0] };
            for (int i = 1; i < bays.Count; i++) { if (bays[i] - bays[i - 1] > 4.5f) tiles.Add((bays[i] + bays[i - 1]) * 0.5f); tiles.Add(bays[i]); }

            Ceiling(w, tiles);
            for (int i = 0; i < frames.Length; i++) Frame(w, frames[i], rows, i);
            Purlins(w, bays, rows);
            Joints(w, frames, rows);
            Ties(w, bays);
            Bracing(w, frames);
            Skin(w, tiles);
            Verge(w);
            for (int k = -1; k <= 1; k += 2) Eaves(w, k);
            Hoist(w, frames);
        }

        /// <summary>Where the rafters are: over the columns if there are any, else evenly.</summary>
        internal static float[] Frames(DetailHouse c, DetailMap map)
        {
            var l = new List<float>();
            foreach (var h in map.Hosts)
            {
                if (h.Kind != HostKind.Column) continue;
                Vector3 p = c.Local(h.Centre);
                if (Mathf.Abs(p.x) < c.Hx - 0.5f && Mathf.Abs(p.z) < 1f && Mathf.Abs(p.y + h.Size.y * 0.5f - c.Under) < 0.3f) l.Add(p.x);
            }
            l.Sort();
            if (l.Count >= 2) return l.ToArray();
            int n = Mathf.Max(3, Mathf.RoundToInt(c.Hx * 2f / 5.2f));
            var f = new float[n];
            for (int i = 0; i < n; i++) f[i] = (i - (n - 1) * 0.5f) * (c.Hx * 2f / n);
            return f;
        }

        /// <summary>Where the purlins lie across the hall.</summary>
        internal static float[] Rows(DetailHouse c)
        {
            int n = Mathf.Max(2, Mathf.RoundToInt(c.Hz / 1.5f));
            var rows = new float[n * 2];
            for (int i = 0; i < n; i++) { rows[n + i] = c.Hz / n * (i + 0.5f); rows[n - 1 - i] = -rows[n + i]; }
            return rows;
        }
        /// <summary>Metres from the roof down to the underside of the purlins and of the rafters.</summary>
        internal const float UnderPurlin = Rib + Purlin, UnderRafter = Rib + Purlin + Rafter;

        /// <summary>The same places, and the panel lines of a roof part that reaches from <paramref name="from"/> to <paramref name="to"/>
        /// (LR2RoofPanels, about 2.4 m each): sheet, purlins and struts are cut there, so that they can go with a panel that falls.</summary>
        private static List<float> AtPanels(List<float> at, float from, float to)
        {
            var l = new List<float>(at);
            int n = Mathf.RoundToInt((to - from) / 2.4f);
            for (int i = 1; i < n; i++)
            {
                float line = from + (to - from) * i / n;
                // no slivers: a cut close by does as well
                if (!l.Exists(v => Mathf.Abs(v - line) < 0.35f)) l.Add(line);
            }
            l.Sort();
            return l;
        }

        /// <summary>Where a bar from <paramref name="a"/> to <paramref name="b"/> along the hall is cut: its ends and the panel lines.</summary>
        private static List<float> Lengths(DetailHouse c, float a, float b, float z)
        {
            var ends = new List<float> { a, b };
            foreach (var r in c.Roofs)
                if (z >= r.yMin && z <= r.yMax) foreach (float x in AtPanels(ends, r.xMin, r.xMax)) if (x > a + 0.35f && x < b - 0.35f && !ends.Contains(x)) ends.Add(x);
            ends.Sort();
            return ends;
        }

        /// <summary>The ribs of the sheet, seen from the room.</summary>
        private static void Ceiling(DetailWork w, List<float> bays)
        {
            var c = w.C; var s = w.S;
            var q = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            float y = c.Under - 0.002f;
            foreach (var r in c.Roofs)
            {
                List<float> xs = AtPanels(bays, r.xMin, r.xMax), zs = AtPanels(new List<float> { -c.Hz, 0f, c.Hz }, r.yMin, r.yMax);
                for (int i = 0; i + 1 < xs.Count; i++)
                    for (int j = 0; j + 1 < zs.Count; j++)
                    {
                        float x0 = Mathf.Max(xs[i], r.xMin), x1 = Mathf.Min(xs[i + 1], r.xMax), z0 = Mathf.Max(zs[j], Mathf.Max(-c.Hz, r.yMin)), z1 = Mathf.Min(zs[j + 1], Mathf.Min(c.Hz, r.yMax));
                        if (x1 - x0 < 0.1f || z1 - z0 < 0.1f) continue;
                        var at = V((x0 + x1) * 0.5f, y, (z0 + z1) * 0.5f);
                        if (!w.Piece(DetailMat.Sheet, at, Mathf.Min(x1 - x0, z1 - z0) * 0.5f)) continue;
                        DetailKit.Sheet(s, at, new Vector2(x1 - x0, z1 - z0), q, Pitch, Rib, false, 0.35f, 0.15f);
                        s.End();
                    }
            }
        }

        /// <summary>One frame: two rafters with haunches that meet in a bolted joint, and what shows of the posts in the walls.</summary>
        private static void Frame(DetailWork w, float x, float[] rows, int no)
        {
            var c = w.C; var s = w.S;
            float y = c.Under - Rib - Purlin - Rafter * 0.5f, foot = y - Rafter * 0.5f;
            for (int k = -1; k <= 1; k += 2)
            {
                float wall = k * c.Hz;
                if (w.Piece(DetailMat.Rust, V(x, y, wall * 0.5f), 0.6f))
                {
                    w.Hold(0f, k, V(x, y - 0.05f, 0f), 0.5f, 0.5f);
                    DetailKit.Bar(s, DetailSection.I(Rafter, 0.15f, 0.0071f, 0.0107f), V(x, y, wall + k * 0.1f), V(x, y, k * 0.018f), Y);
                    // joint in the middle: end plate, four pairs of bolts, stiffeners beside the web
                    DetailKit.Box(s, V(x, y - 0.065f, k * 0.0095f), V(0.17f, Rafter + 0.23f, 0.018f), 0.002f);
                    for (int j = 0; j < 4; j++) for (int e = -1; e <= 1; e += 2) DetailKit.Bolt(s, V(x + e * 0.052f, y - 0.19f + j * 0.095f + (j > 0 ? 0.012f : 0f), k * 0.0185f), Z * k, 0.016f, true, 0.012f, j * 0.8f);
                    // short haunch under the joint, with its own pair of bolts
                    for (int e = -1; e <= 1; e += 2) DetailKit.Bolt(s, V(x + e * 0.052f, y - 0.265f, k * 0.0185f), Z * k, 0.016f, true, 0.012f, e * 0.4f);
                    DetailKit.Slab(s, new[] { new Vector2(0f, 0f), new Vector2(0f, -0.12f), new Vector2(0.55f, 0f) }, 0.009f, V(x, foot + 0.002f, k * 0.018f), Quaternion.LookRotation(V(-k, 0f, 0f), Y), 0f);
                    DetailKit.Bar(s, DetailSection.Box(0.15f, 0.01f), V(x, foot - 0.12f, k * 0.018f), V(x, foot - 0.004f, k * 0.568f), Y);
                    // haunch at the wall
                    DetailKit.Slab(s, new[] { new Vector2(0f, 0f), new Vector2(0f, -0.3f), new Vector2(0.95f, 0f) }, 0.009f, V(x, foot + 0.002f, wall), Quaternion.LookRotation(V(k, 0f, 0f), Y), 0f);
                    DetailKit.Bar(s, DetailSection.Box(0.15f, 0.012f), V(x, foot - 0.3f, wall), V(x, foot - 0.004f, wall - k * 0.95f), Y);
                    DetailKit.Box(s, V(x, foot - 0.02f, wall - k * 0.0085f), V(0.19f, 0.68f, 0.017f), 0.002f, k > 0 ? DetailKit.Faces.Front : DetailKit.Faces.Back);
                    for (int j = 0; j < 3; j++) for (int e = -1; e <= 1; e += 2) DetailKit.Bolt(s, V(x + e * 0.062f, foot - 0.29f + j * 0.12f, wall - k * 0.017f), Z * -k, 0.02f, true, 0.012f, j);
                    for (int e = -1; e <= 1; e += 2) DetailKit.Box(s, V(x + e * 0.0385f, y, wall - k * 0.95f), V(0.069f, Rafter - 0.024f, 0.008f), 0f, DetailKit.Faces.Top | DetailKit.Faces.Bottom);
                    s.End();
                }
                Post(w, x, k, foot - 0.36f);
                // angle cleats that hold the purlins
                foreach (float z in rows)
                {
                    if (z * k < 0f || !c.Roofed(x, z)) continue;
                    if (!w.Piece(DetailMat.Rust, V(x, y + 0.2f, z), 0.1f, 40f)) continue;
                    float top = y + Rafter * 0.5f;
                    DetailKit.Bar(s, DetailSection.L(0.075f, 0.13f, 0.007f), V(x - 0.05f, top, z + 0.002f), V(x + 0.05f, top, z + 0.002f), Y);
                    DetailKit.Bolt(s, V(x, top + 0.09f, z + 0.009f), Z, 0.016f, false, 0.008f);
                    s.End();
                }
            }
        }

        /// <summary>The flange of the steel post that is walled in, with its foot plate. At most 4.5 cm out of the wall.</summary>
        private static void Post(DetailWork w, float x, int k, float top)
        {
            var c = w.C;
            var wall = c.Wall(0f, k);
            if (wall == null || w.Falls) return;
            Vector2 p = c.On(wall, V(x, c.Floor, 0f));
            if (!wall.Free(Rect.MinMaxRect(p.x - 0.13f, 0.01f, p.x + 0.13f, top - c.Floor), 0.12f)) return;
            int n = Mathf.Max(2, Mathf.RoundToInt((top - c.Floor) / 1.9f));
            for (int i = 0; i < n; i++)
            {
                float y0 = Mathf.Lerp(c.Floor, top, i / (float)n), y1 = Mathf.Lerp(c.Floor, top, (i + 1f) / n);
                w.S.Begin(DetailMat.Rust, false, 0f, true);
                w.Hold(0f, k, V(x, (y0 + y1) * 0.5f, 0f), 0.24f, y1 - y0 - 0.02f);
                DetailKit.Bar(w.S, DetailSection.T(0.065f, 0.2f, 0.012f, 0.014f), V(x, y0, k * (c.Hz - 0.0125f)), V(x, y1, k * (c.Hz - 0.0125f)), Z * -k, i == n - 1);
                if (i == 0)
                {
                    DetailKit.Box(w.S, V(x, c.Floor + 0.01f, k * (c.Hz - 0.055f)), V(0.3f, 0.02f, 0.11f), 0.002f, DetailKit.Faces.Bottom | (k > 0 ? DetailKit.Faces.Front : DetailKit.Faces.Back));
                    for (int e = -1; e <= 1; e += 2) DetailKit.Bolt(w.S, V(x + e * 0.115f, c.Floor + 0.02f, k * (c.Hz - 0.05f)), Y, 0.02f, true, 0.02f, e);
                }
                w.S.End();
            }
        }

        private static void Purlins(DetailWork w, List<float> bays, float[] rows)
        {
            var c = w.C; var s = w.S;
            float y = c.Under - Rib - Purlin * 0.5f;
            // two spans near the middle of the hall have been bent down
            var bent = w.Rng(1400);
            int one = bent.Int(0, (bays.Count - 1) * rows.Length), two = bent.Int(0, (bays.Count - 1) * rows.Length);
            for (int i = 0; i + 1 < bays.Count; i++)
                for (int r = 0; r < rows.Length; r++)
                {
                    float z = rows[r], a = bays[i], b = bays[i + 1];
                    var rng = w.Rng(100 + i * 16 + r);
                    var section = DetailSection.Z(Purlin, 0.06f, 0.0025f);
                    // over a hole some still run through, others hang down from the rafters in two stubs
                    float mid = (a + b) * 0.5f;
                    if (c.Roofed(mid, z) || rng.Chance(0.35f))
                    {
                        int span = i * rows.Length + r;
                        float sag = (span == one || span == two) && Mathf.Abs(z) < 3f && c.Roofed(mid, z) ? bent.Range(0.015f, 0.03f) : 0f;
                        // a bent one stays whole; the others are in lengths of a panel
                        var lengths = Lengths(c, a, b, z);
                        if (sag > 0f)
                        {
                            if (!w.Piece(DetailMat.Rust, V(mid, y, z), 0.8f)) continue;
                            DetailKit.Sweep(s, section, new[] { V(a, y, z), V(mid, y - sag, z + sag * 0.3f), V(b, y, z) }, Y, false, false);
                            s.End();
                        }
                        else
                        {
                            bool here = false;
                            for (int n = 0; n + 1 < lengths.Count; n++)
                            {
                                if (!w.Piece(DetailMat.Rust, V((lengths[n] + lengths[n + 1]) * 0.5f, y, z), 0.8f)) continue;
                                DetailKit.Bar(s, section, V(lengths[n], y, z), V(lengths[n + 1], y, z), Y, false);
                                s.End();
                                here = true;
                            }
                            if (!here) continue;
                        }
                        // anti-sag rods to the next row: two in a long bay; here and there one is gone or bowed
                        if (r + 1 < rows.Length && rows[r + 1] - z < 2.2f && b - a > 3f)
                        {
                            var luck = w.Rng(1420 + i * 16 + r);
                            int two2 = b - a > 4f ? 2 : 1;
                            for (int n = 0; n < two2; n++)
                            {
                                float x = two2 == 1 ? mid : mid + (n * 2 - 1) * 0.85f, next = rows[r + 1];
                                bool gone = luck.Chance(0.08f), bowed = luck.Chance(0.08f);
                                if (gone || !c.Roofed(x, z) || !c.Roofed(x, next) || !w.Piece(DetailMat.Rust, V(x, y, (z + next) * 0.5f), 0.8f, n == 0 ? 40f : 14f)) continue;
                                Vector3 p = V(x, y - 0.04f, z - 0.03f), q = V(x, y - 0.04f, next + 0.03f);
                                if (bowed) DetailKit.Tube(s, new[] { p, (p + q) * 0.5f - Y * 0.05f + X * 0.02f, q }, 0.006f, 0.3f, true, 6);
                                else DetailKit.Rod(s, p, q, 0.006f, true, 6);
                                DetailKit.Bolt(s, V(x, y - 0.04f, next + 0.004f), Z, 0.012f, false, 0.02f);
                                s.End();
                            }
                        }
                    }
                    else
                        for (int k = 0; k < 2; k++)
                        {
                            float from = k == 0 ? a : b, way = k == 0 ? 1f : -1f, len = rng.Range(0.7f, 1.9f), fall = rng.Range(0.15f, 0.75f);
                            var p0 = V(from, y, z); var p1 = p0 + V(way * len * 0.45f, -0.03f, 0f); var p2 = p0 + V(way * len, -fall, rng.Range(-0.2f, 0.2f));
                            if (w.Map.FloorAt(c.World(p2)) > p2.y - 2.3f || !w.Piece(DetailMat.Rust, p1, 0.4f)) continue;
                            DetailKit.Sweep(s, section, new[] { p0, p1, (p1 + p2) * 0.5f + V(0f, 0.04f, 0f), p2 }, Y);
                            s.End();
                        }
                }
        }

        /// <summary>Where the purlins cross the rafters: the sleeve of the second purlin lapped over the joint, and on the rows half way
        /// down each slope the angle braces that hold the bottom flange of the rafter.</summary>
        private static void Joints(DetailWork w, float[] frames, float[] rows)
        {
            var c = w.C; var s = w.S;
            float y = c.Under - Rib - Purlin * 0.5f, low = c.Under - UnderRafter + 0.01f, high = c.Under - UnderPurlin + 0.003f;
            int n = rows.Length / 2;
            float braced = rows[n + n / 2];
            var rng = w.Rng(1300);
            int loose = frames.Length * 4, broken = rng.Int(0, loose);
            for (int i = 0; i < frames.Length; i++)
                for (int r = 0; r < rows.Length; r++)
                {
                    float x = frames[i], z = rows[r];
                    if (!c.Roofed(x - 0.45f, z) || !c.Roofed(x + 0.45f, z)) continue;
                    bool brace = Mathf.Abs(Mathf.Abs(z) - braced) < 0.01f;
                    if (w.Piece(DetailMat.Rust, V(x, y, z), 0.3f, 14f))
                    {
                        DetailKit.Bar(s, DetailSection.Z(Purlin, 0.06f, 0.0025f), V(x - 0.3f, y - 0.011f, z + 0.006f), V(x + 0.3f, y - 0.011f, z + 0.006f), Y);
                        if (brace)
                            for (int e = -1; e <= 1; e += 2) DetailKit.Bolt(s, V(x + e * 0.22f, y - 0.05f, z + 0.0073f), Z, 0.014f, true, 0.01f, e * 0.5f);
                        s.End();
                    }
                    if (!brace) continue;
                    for (int e = -1; e <= 1; e += 2)
                    {
                        bool off = i * 4 + (z > 0f ? 2 : 0) + (e > 0 ? 1 : 0) == broken;
                        Vector3 top = V(x + e * 0.42f, high, z + 0.03f), foot = V(x + e * 0.07f, low, z + 0.03f);
                        // one has lost its lower bolt and hangs beside its lug
                        Vector3 end = off ? foot + V(e * 0.05f, 0.012f, 0.14f) : foot;
                        if (!w.Piece(DetailMat.Rust, (top + foot) * 0.5f, 0.4f, 30f)) continue;
                        Vector3 along = (top - end).normalized;
                        Vector3 mid = (top + end) * 0.5f - along * 0.015f, side = Vector3.Cross(along, Z).normalized * e;
                        var lay = Quaternion.LookRotation(Z, along);
                        float len = (top - end).magnitude + 0.03f;
                        for (int l = 0; l < s.Levels; l++)
                        {
                            if (!s.Level(l)) continue;
                            if (s.Error(l) > 0.008f) { DetailKit.One(s, l, mid, V(0.045f, len, 0.02f), lay, DetailKit.Faces.Top | DetailKit.Faces.Bottom); continue; }
                            DetailKit.One(s, l, mid, V(0.05f, len, 0.005f), lay);
                            DetailKit.One(s, l, mid + side * 0.0225f + Z * 0.0225f, V(0.005f, len, 0.045f), lay);
                        }
                        // lug welded to the edge of the flange
                        DetailKit.Box(s, V(x + e * 0.09f, low + 0.005f, z + 0.024f), V(0.075f, 0.085f, 0.007f), 0f);
                        DetailKit.Bolt(s, top + V(0f, 0.006f, 0.008f), Z, 0.014f, true);
                        if (!off) DetailKit.Bolt(s, foot + V(e * 0.022f, 0.02f, 0.008f), Z, 0.014f, true);
                        s.End();
                    }
                }
        }

        /// <summary>The members that run along the hall from frame to frame: a tube strut at both eaves and one under the ridge.
        /// Not in the end bays: each piece there would be a renderer of its own.</summary>
        private static void Ties(DetailWork w, List<float> bays)
        {
            var c = w.C; var s = w.S;
            float eaves = c.Under - UnderPurlin - 0.078f, ridge = c.Under - UnderPurlin - 0.115f;
            for (int i = 1; i + 2 < bays.Count; i++)
                for (int k = -1; k <= 1; k++)
                {
                    bool mid = k == 0;
                    float z = k * (c.Hz - 0.12f), y = mid ? ridge : eaves, off = mid ? 0.095f : 0.012f;
                    float a = bays[i] + off, b = bays[i + 1] - off;
                    if (!c.Roofed((a + b) * 0.5f, z) || !c.Roofed(a + 0.1f, z) || !c.Roofed(b - 0.1f, z)) continue;
                    var lengths = Lengths(c, a, b, z);
                    bool here = false;
                    for (int n = 0; n + 1 < lengths.Count; n++)
                    {
                        if (!w.Piece(DetailMat.Rust, V((lengths[n] + lengths[n + 1]) * 0.5f, y, z), 0.8f, 60f)) continue;
                        DetailKit.Bar(s, DetailSection.Box(mid ? 0.08f : 0.1f, mid ? 0.08f : 0.1f), V(lengths[n], y, z), V(lengths[n + 1], y, z), Y);
                        s.End();
                        here = true;
                    }
                    if (!here) continue;
                    // end plates on the webs, two bolts each
                    for (int e = 0; e < 2; e++)
                    {
                        float x = e == 0 ? a : b, way = e == 0 ? 1f : -1f;
                        if (!w.Piece(DetailMat.Rust, V(x, y, z), 0.1f, 14f)) continue;
                        DetailKit.Box(s, V(x - way * 0.004f, y, z), V(0.008f, 0.15f, 0.13f), 0f);
                        for (int j = -1; j <= 1; j += 2) DetailKit.Bolt(s, V(x, y + j * 0.06f, z), X * way, 0.016f, false, 0f, j);
                        s.End();
                    }
                }
        }

        /// <summary>Crossed tie rods with a turnbuckle in the end bays, under the purlins, on gusset plates at the rafter webs. In most
        /// halls one has broken and hangs.</summary>
        private static void Bracing(DetailWork w, float[] frames)
        {
            var c = w.C; var s = w.S;
            if (frames.Length < 2) return;
            float y = c.Under - Rib - Purlin - 0.06f, z = c.Hz - 0.32f;
            var rng = w.Rng(1320);
            int broken = rng.Chance(0.6f) ? rng.Int(0, 8) : -1;
            for (int end = 0; end < 2; end++)
            {
                float a = end == 0 ? frames[0] : frames[frames.Length - 2], b = end == 0 ? frames[1] : frames[frames.Length - 1];
                for (int k = -1; k <= 1; k += 2)
                    for (int d = 0; d < 2; d++)
                    {
                        // one of two passes under the other
                        Vector3 p = V(a + 0.02f, y - d * 0.03f, d == 0 ? k * 0.14f : k * z), q = V(b - 0.02f, y - d * 0.03f, d == 0 ? k * z : k * 0.14f), m = Vector3.Lerp(p, q, 0.36f), dir = (q - p).normalized;
                        for (int half = 0; half < 2; half++)
                        {
                            Vector3 from = half == 0 ? p : m, to = half == 0 ? m : q;
                            Vector3 e = half == 0 ? p : q, way = half == 0 ? dir : -dir;
                            float into = half == 0 ? 1f : -1f, web = (half == 0 ? a : b) + into * 0.004f;
                            bool hangs = half == 1 && end * 4 + (k + 1) + d == broken;
                            if (hangs) hangs = w.Map.FloorAt(c.World(e + way * 0.3f)) < e.y - 3.4f;
                            if (w.Piece(DetailMat.Rust, (from + to) * 0.5f, 0.8f))
                            {
                                if (hangs) DetailKit.Tube(s, new[] { e + way * 0.02f, e + way * 0.2f - Y * 0.03f, e + way * 0.34f - Y * 0.2f, e + way * 0.42f - Y * 1.15f }, 0.01f, 0.12f, true, 8);
                                else DetailKit.Rod(s, from, to, 0.01f, false, 8);
                                if (half == 0)
                                {
                                    DetailKit.Lathe(s, m - dir * 0.13f, dir, new[] { new Vector2(0.01f, 0f), new Vector2(0.019f, 0.012f), new Vector2(0.019f, 0.05f), new Vector2(0.013f, 0.07f), new Vector2(0.013f, 0.19f), new Vector2(0.019f, 0.21f), new Vector2(0.019f, 0.248f), new Vector2(0.01f, 0.26f) }, 8);
                                }
                                s.End();
                            }
                            // the gusset on the web, its two bolts, and the nut that holds the rod at its edge
                            if (!w.Piece(DetailMat.Rust, e, 0.2f, 14f)) continue;
                            var flat = Quaternion.LookRotation(Y, Z * -into);
                            DetailKit.Slab(s, new[] { new Vector2(0f, -0.13f), new Vector2(0.075f, -0.13f), new Vector2(0.2f, -0.045f), new Vector2(0.2f, 0.045f), new Vector2(0.075f, 0.13f), new Vector2(0f, 0.13f) }, 0.008f,
                                V(web, e.y, e.z), flat, 0f);
                            for (int j = -1; j <= 1; j += 2) DetailKit.Bolt(s, V(web + into * 0.038f, e.y - 0.004f, e.z + j * 0.085f), -Y, 0.018f, true, 0f, j * 0.6f);
                            DetailKit.Drum(s, e + way * (0.18f / Mathf.Abs(way.x)), way, 0.018f, 0.028f, 0.002f, 6);
                            s.End();
                        }
                    }
            }
        }

        private static float SkinAt(DetailHouse c, float z) => c.Top + 0.002f + Rise * (1f - Mathf.Clamp01(Mathf.Abs(z) / c.Ez));

        /// <summary>The sheet from above, with a fall of about one degree, its fillers at the edges, torn strips round holes, and the ridge.</summary>
        private static void Skin(DetailWork w, List<float> bays)
        {
            var c = w.C; var s = w.S;
            var cut = new List<float>(bays) { [0] = -c.Ex };
            cut[cut.Count - 1] = c.Ex;
            float slope = Rise / c.Ez, len = Mathf.Sqrt(1f + slope * slope);
            int no = 0;
            // cut at the ridge and wherever a part of the roof ends, so an edge lies on a hole all along or not at all
            var deep = new List<float> { -c.Ez, 0f, c.Ez };
            foreach (var r in c.Roofs) { deep.Add(r.yMin); deep.Add(r.yMax); }
            deep.Sort();
            foreach (var r in c.Roofs)
            {
                List<float> xs = AtPanels(cut, r.xMin, r.xMax), zs = AtPanels(deep, r.yMin, r.yMax);
                for (int i = 0; i + 1 < xs.Count; i++)
                    for (int j = 0; j + 1 < zs.Count; j++)
                    {
                        float k = zs[j] < -0.01f ? -1f : 1f;
                        no++;
                        float x0 = Mathf.Max(xs[i], r.xMin), x1 = Mathf.Min(xs[i + 1], r.xMax), z0 = Mathf.Max(zs[j], r.yMin), z1 = Mathf.Min(zs[j + 1], r.yMax);
                        if (x1 - x0 < 0.1f || z1 - z0 < 0.1f) continue;
                        float xm = (x0 + x1) * 0.5f, zm = (z0 + z1) * 0.5f;
                        var at = V(xm, SkinAt(c, zm), zm);
                        // at the eaves the sheet runs on over the gutter, so its ribs cut the line of the edge
                        float out0 = z0 < -c.Ez + 0.01f ? 0.05f : 0f, out1 = z1 > c.Ez - 0.01f ? 0.05f : 0f;
                        if (w.Piece(DetailMat.Sheet, at, Mathf.Min(x1 - x0, z1 - z0) * 0.5f, 0f, false, false))
                        {
                            var lie = Quaternion.LookRotation(V(0f, 1f, k * slope), V(0f, -k * slope, 1f));
                            float zc = (z0 - out0 + z1 + out1) * 0.5f;
                            DetailKit.Sheet(s, V(xm, SkinAt(c, zm) - k * slope * (zc - zm), zc), new Vector2(x1 - x0, (z1 - z0 + out0 + out1) * len), lie, Pitch * 1.5f, Rib, false, 0.35f, 0.15f);
                            if (out0 > 0f) SheetEnd(s, x0, x1, -c.Ez, -1f, SkinAt(c, c.Ez), slope);
                            if (out1 > 0f) SheetEnd(s, x0, x1, c.Ez, 1f, SkinAt(c, c.Ez), slope);
                            // fillers under the ribs
                            for (int e = 0; e < 2; e++)
                            {
                                float z = e == 0 ? z0 : z1, n = e * 2f - 1f;
                                // at the eaves the rib ends close the sheet near; a wall across the valleys would show from above
                                if (!c.Roofed(xm, z + n * 0.05f)) Filler(s, V(x0, c.Top, z), V(x1, c.Top, z), SkinAt(c, z) + Rib, SkinAt(c, z) + Rib, Z * n, (e == 0 ? out0 : out1) > 0f ? 0.008f : 0f);
                                float x = e == 0 ? x0 : x1;
                                if (!c.Roofed(x + n * 0.05f, zm)) Filler(s, V(x, c.Top, z0), V(x, c.Top, z1), SkinAt(c, z0) + Rib, SkinAt(c, z1) + Rib, X * n);
                            }
                            s.End();
                        }
                        // sheet that hangs into a hole
                        for (int e = 0; e < 2; e++)
                        {
                            float z = e == 0 ? z0 : z1, x = e == 0 ? x0 : x1, n = e * 2f - 1f;
                            if (Mathf.Abs(z + n * 0.05f) < c.Hz && !c.Roofed(xm, z + n * 0.05f)) Torn(w, V(x0, c.Under + 0.1f, z), V(x1, c.Under + 0.1f, z), Z * n, no * 8 + e);
                            if (Mathf.Abs(x + n * 0.05f) < c.Hx && !c.Roofed(x + n * 0.05f, zm)) Torn(w, V(x, c.Under + 0.1f, z0), V(x, c.Under + 0.1f, z1), X * n, no * 8 + 2 + e);
                        }
                    }
            }
            // ridge cap in lengths of 2.6 m, each over the next
            int m = Mathf.Max(2, Mathf.RoundToInt(c.Ex * 2f / 2.6f));
            float y = c.Top + 0.002f + Rise + Rib + 0.014f;    // stands clear of the crests; the top stays under c.Top + 0.15
            var cap = new DetailSection(new[] { new Vector2(-0.2f, -0.2f * slope - 0.022f), new Vector2(-0.19f, -0.19f * slope - 0.002f), new Vector2(0f, -0.002f), new Vector2(0.19f, -0.19f * slope - 0.002f), new Vector2(0.2f, -0.2f * slope - 0.022f), new Vector2(0.192f, -0.19f * slope), new Vector2(0f, 0f), new Vector2(-0.192f, -0.19f * slope) });
            int lifted = w.Rng(1500).Int(0, m);
            for (int i = 0; i < m; i++)
            {
                float x0 = Mathf.Lerp(-c.Ex, c.Ex, i / (float)m), x1 = Mathf.Lerp(-c.Ex, c.Ex, (i + 1f) / m);
                if (!c.Roofed((x0 + x1) * 0.5f, 0.02f) || !w.Piece(DetailMat.Sheet, V((x0 + x1) * 0.5f, y, 0f), 0.6f, 0f, false, false)) continue;
                DetailKit.Bar(s, cap, V(x0, y, 0f), V(x1 + 0.06f, y + 0.003f, 0f), Y);
                // rolled top; one length has slid off the crest at its end
                float slid = i == lifted ? 0.09f : 0f;
                DetailKit.Rod(s, V(x0, y - 0.011f, 0f), V(x1 + 0.055f, y - 0.009f - slid * 0.05f, slid), 0.012f, true, 7);
                s.End();
            }
        }

        /// <summary>Where the sheet stands out over the eaves: its underside, and the ends of the ribs closed, so that nobody looks into
        /// them. The ends are turned down a little, which keeps them as dark as a hollow.</summary>
        private static void SheetEnd(DetailSink s, float x0, float x1, float edge, float way, float y, float slope)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / (Pitch * 1.5f)));
            float pit = (x1 - x0) / n, z = edge + way * 0.05f, low = y - slope * 0.05f;
            var face = V(0f, -0.55f, way * 0.83f);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l) || s.Error(l) > 0.008f) continue;
                s.Quad(V(x0, y - 0.002f, edge), V(x1, y - 0.002f, edge), V(x1, low, z), V(x0, low, z), -Y);    // at the slab, no slit
                for (int i = 0; i < n; i++)
                {
                    float x = x0 + (i + 0.175f) * pit;
                    s.Quad(V(x, low, z), V(x + 0.15f * pit, low + Rib, z), V(x + 0.5f * pit, low + Rib, z), V(x + 0.65f * pit, low, z), face);
                }
            }
        }

        /// <summary>Closes the gap between the slab and the sheet, at the levels whose pixel is larger than <paramref name="from"/>.</summary>
        private static void Filler(DetailSink s, Vector3 a, Vector3 b, float ya, float yb, Vector3 n, float from = 0f)
        {
            for (int l = 0; l < s.Levels; l++) if (s.Level(l) && s.Error(l) > from) s.Quad(a, b, V(b.x, yb, b.z), V(a.x, ya, a.z), n);
        }

        /// <summary>Strips of roof sheet that hang down along the edge of a hole.</summary>
        private static void Torn(DetailWork w, Vector3 a, Vector3 b, Vector3 into, int salt)
        {
            var rng = w.Rng(400 + salt);
            Vector3 d = (b - a).normalized;
            float all = (b - a).magnitude, at = rng.Range(0f, 0.4f);
            while (at < all - 0.3f)
            {
                float wide = Mathf.Min(rng.Range(0.35f, 1.0f), all - at);
                if (rng.Chance(0.7f))
                {
                    Vector3 foot = a + d * (at + wide * 0.5f) - into * 0.02f;
                    // not where a fallen panel lies close under it
                    bool clear = true;
                    for (int i = 0; i < 6 && clear; i++) clear = w.Map.FloorAt(w.C.World(foot + into * (0.18f * i) + d * ((i % 3 - 1) * wide * 0.5f))) < foot.y - 2.5f;
                    if (clear && w.Piece(DetailMat.Sheet, foot, 0.4f, 0f, false, false))
                    {
                        // y of the plate runs into the hole, +z down
                        DetailKit.TornPlate(w.S, foot, new Vector2(wide, rng.Range(0.25f, 0.95f)), Quaternion.LookRotation(Vector3.down, into), 0.004f, 0.35f, rng.Range(30f, 115f), rng.Int(1, 1 << 20), 0.15f);
                        w.S.End();
                    }
                }
                at += wide + rng.Range(0.05f, 0.7f);
            }
        }

        /// <summary>Flashing on the gable ends: over the edge of the slab and up to the sheet.</summary>
        private static void Verge(DetailWork w)
        {
            var c = w.C; var s = w.S;
            for (int k = -1; k <= 1; k += 2)
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = k * (c.Ex + 0.005f);
                    if (!c.Roofed(k * (c.Ex - 0.1f), side * c.Ez * 0.5f) || !w.Piece(DetailMat.Sheet, V(x, c.Top, side * c.Ez * 0.5f), 0.5f, 0f, false, false)) continue;
                    // seen from the end: x of the outline along z of the house
                    float lo = c.Under - 0.03f, e = c.Ez + 0.004f, hi = SkinAt(c, c.Ez) + Rib + 0.004f, top = SkinAt(c, 0f) + Rib + 0.004f;
                    var o = side > 0 ? new[] { new Vector2(0f, lo), new Vector2(e, lo), new Vector2(e, hi), new Vector2(0f, top) } : new[] { new Vector2(-e, lo), new Vector2(0f, lo), new Vector2(0f, top), new Vector2(-e, hi) };
                    var q = k > 0 ? Quaternion.LookRotation(X, Y) : Quaternion.LookRotation(-X, Y);
                    // x of the plate is -z of the house on the +x end
                    if (k > 0) for (int i = 0; i < 4; i++) o[i].x = -o[i].x;
                    DetailKit.Slab(s, o, 0.01f, V(x, 0f, 0f), q, 0f);
                    // folded over the last rib
                    DetailKit.Bar(s, DetailSection.Box(0.14f, 0.003f), V(k * (c.Ex - 0.06f), top, 0f), V(k * (c.Ex - 0.06f), hi, side * e), Y);
                    // drip edge
                    DetailKit.Box(s, V(k * (c.Ex + 0.012f), lo + 0.006f, side * e * 0.5f), V(0.022f, 0.012f, e), 0f);
                    for (int i = 0; i < 6; i++) DetailKit.Rivet(s, V(k * (c.Ex + 0.01f), lo + 0.06f, side * e * (i + 0.5f) / 6f), X * k, 0.014f);
                    s.End();
                }
        }

        /// <summary>Half-round gutter on brackets, and its downpipes.</summary>
        private static void Eaves(DetailWork w, int k)
        {
            var c = w.C; var s = w.S;
            const float r = 0.075f;
            float z = k * (c.Ez + r + 0.012f), y = c.Top - 0.045f;
            var rng = w.Rng(900 + k);
            int n = Mathf.Max(2, Mathf.RoundToInt(c.Ex * 2f / 2.4f)), loose = rng.Int(1, n - 1), gone = rng.Chance(0.6f) ? loose + 1 : -1;
            // downpipes near both ends; on one side of each building one is torn
            var pipes = PipesAt(c, w.Map, k);
            foreach (float x in pipes) Down(w, k, x, y - r + 0.01f, c.Ez + r + 0.012f - c.Oz, k > 0 && (x > 0f) == ((c.Seed & 1) == 0), 950 + k * 2 + (x > 0f ? 1 : -1));
            for (int i = 0; i < n; i++)
            {
                if (i == gone) continue;
                float x0 = Mathf.Lerp(-c.Ex, c.Ex, i / (float)n), x1 = Mathf.Lerp(-c.Ex, c.Ex, (i + 1f) / n), xm = (x0 + x1) * 0.5f, drop = i == loose ? rng.Range(0.12f, 0.3f) : 0f;
                if (!c.Roofed(xm, k * (c.Ez - 0.1f)) || !w.Piece(DetailMat.Sheet, V(xm, y, z), 0.6f, 0f, false, false)) continue;
                Vector3 a = V(x0 + 0.004f, y, z), b = V(x1 - 0.004f, y - drop, z + k * drop * 0.2f);
                var up = (Y + Z * (k * drop * 0.5f)).normalized;
                DetailKit.Bar(s, DetailSection.HalfRound(r, 0.0022f, 10), a, b, up, drop > 0f || i - 1 == gone || i + 1 == gone);
                // rolled front edge
                DetailKit.Rod(s, a + Z * (k * r), b + Z * (k * r), 0.007f, false, 8);
                // sleeve over the joint, brackets each 80 cm
                if (i > 0 && i - 1 != gone) DetailKit.Bar(s, DetailSection.HalfRound(r + 0.005f, 0.004f, 8), a - X * 0.03f, a + X * 0.03f, Y);
                for (int j = 0; j < 3; j++)
                {
                    float t = (j + 0.5f) / 3f; Vector3 p = Vector3.Lerp(a, b, t);
                    if (drop > 0f && j == 2) p = V(p.x, y, z);      // the bracket it has left
                    DetailKit.Bar(s, DetailSection.HalfRound(r + 0.006f, 0.005f, 6), p - X * 0.013f, p + X * 0.013f, Y, drop > 0f && j == 2);
                    DetailKit.Box(s, V(p.x, y - 0.004f, k * (c.Ez + 0.005f)), V(0.026f, 0.08f, 0.008f), 0f);
                }
                if (i == 0 || i == n - 1 || i - 1 == gone || i + 1 == gone)
                {
                    bool left = i == 0 || i - 1 == gone;
                    if (i == 0 || i == n - 1)
                    {
                        var o = new Vector2[9];
                        for (int j = 0; j < 9; j++) { float g = Mathf.PI * (1f + j / 8f); o[j] = new Vector2(Mathf.Cos(g) * r, Mathf.Sin(g) * r); }
                        DetailKit.Slab(s, o, 0.004f, left ? a : b, Quaternion.LookRotation(left ? -X : X, up), 0f);
                    }
                }
                foreach (float x in pipes) if (x > x0 && x < x1) DetailKit.Lathe(s, V(x, y - r - 0.05f, z), Y, new[] { new Vector2(0.042f, 0f), new Vector2(0.044f, 0.035f), new Vector2(0.062f, 0.062f) }, 16);
                s.End();
            }
        }

        /// <summary>Monorail under the rafters with a chain hoist, over the side of the hall. High over the heads.</summary>
        private static void Hoist(DetailWork w, float[] frames)
        {
            var c = w.C; var s = w.S;
            float y = c.Under - Rib - Purlin - Rafter - 0.1f, z = c.Hz * 0.32f;
            if (frames.Length < 4 || y - c.Floor < 4.5f) return;
            var rng = w.Rng(700);
            float first = frames[0] - 0.35f, last = frames[frames.Length - 1] + 0.35f;
            for (int i = 0; i + 1 < frames.Length; i++)
            {
                float a = i == 0 ? first : frames[i], b = i + 2 == frames.Length ? last : frames[i + 1];
                if (!w.Piece(DetailMat.Rust, V((a + b) * 0.5f, y, z), 0.6f)) continue;
                DetailKit.Bar(s, DetailSection.I(0.2f, 0.1f, 0.0056f, 0.0085f), V(a, y, z), V(b, y, z), Y, i == 0 || i + 2 == frames.Length);
                foreach (float x in new[] { frames[i], frames[i + 1] })
                {
                    if (x == frames[i] && i > 0) continue;
                    for (int e = -1; e <= 1; e += 2) { DetailKit.Box(s, V(x, y + 0.1f, z + e * 0.068f), V(0.13f, 0.05f, 0.05f), 0.003f); DetailKit.Bolt(s, V(x + e * 0.045f, y + 0.075f, z + e * 0.068f), -Y, 0.012f, true, 0.02f); }
                }
                if (i == 0 || i + 2 == frames.Length) { float x = i == 0 ? a + 0.05f : b - 0.05f; for (int e = -1; e <= 1; e += 2) DetailKit.Box(s, V(x, y - 0.03f, z + e * 0.027f), V(0.06f, 0.09f, 0.046f), 0.003f); }
                s.End();
            }
            float hx = Mathf.Lerp(first, last, rng.Range(0.3f, 0.7f)), low = y - 0.1f, hook = low - rng.Range(0.9f, 1.3f);
            if (!w.Piece(DetailMat.Rust, V(hx, low - 0.4f, z), 0.3f)) return;
            // trolley: two cheeks with wheels on the lower flange
            for (int e = -1; e <= 1; e += 2)
            {
                DetailKit.Box(s, V(hx, low - 0.02f, z + e * 0.064f), V(0.24f, 0.17f, 0.008f), 0.002f);
                for (int j = -1; j <= 1; j += 2) { DetailKit.Drum(s, V(hx + j * 0.07f, low + 0.036f, z + e * 0.06f), Z * -e, 0.027f, 0.035f, 0.003f, 16); DetailKit.Bolt(s, V(hx + j * 0.07f, low + 0.036f, z + e * 0.068f), Z * e, 0.012f, true); }
            }
            DetailKit.Rod(s, V(hx, low - 0.07f, z - 0.085f), V(hx, low - 0.07f, z + 0.085f), 0.012f);
            // block: gear case, hand wheel, load wheel
            DetailKit.Tube(s, new[] { V(hx, low - 0.06f, z), V(hx, low - 0.14f, z) }, 0.011f, 0f, false);
            DetailKit.Drum(s, V(hx, low - 0.24f, z - 0.07f), Z, 0.105f, 0.14f, 0.014f, 24);
            DetailKit.Lathe(s, V(hx, low - 0.24f, z + 0.07f), Z, new[] { new Vector2(0f, 0f), new Vector2(0.115f, 0f), new Vector2(0.118f, 0.006f), new Vector2(0.1f, 0.016f), new Vector2(0.118f, 0.026f), new Vector2(0.115f, 0.032f), new Vector2(0.03f, 0.032f), new Vector2(0.03f, 0.04f), new Vector2(0f, 0.04f) }, 24);
            for (int j = 0; j < 4; j++) { float g = (j + 0.5f) * Mathf.PI * 0.5f; DetailKit.Bolt(s, V(hx + Mathf.Cos(g) * 0.075f, low - 0.24f + Mathf.Sin(g) * 0.075f, z - 0.07f), -Z, 0.008f, false); }
            for (int e = -1; e <= 1; e += 2)
            {
                Chain(s, V(hx + e * 0.03f, low - 0.33f, z), V(hx + e * 0.012f, hook + 0.17f, z), 0.006f);
                Chain(s, V(hx + e * 0.105f, low - 0.24f, z + 0.086f), V(hx + e * 0.09f, hook - 0.25f, z + 0.086f), 0.0035f);
            }
            DetailKit.Drum(s, V(hx, hook + 0.05f, z - 0.03f), Z, 0.045f, 0.06f, 0.008f, 16);
            DetailKit.Lathe(s, V(hx, hook - 0.02f, z), Y, new[] { new Vector2(0.012f, 0f), new Vector2(0.02f, 0.004f), new Vector2(0.02f, 0.035f), new Vector2(0.012f, 0.05f) }, 12);
            var path = new Vector3[8];
            for (int j = 0; j < 8; j++) { float g = Mathf.PI * (0.5f - j * 0.235f); path[j] = j == 0 ? V(hx, hook - 0.02f, z) : V(hx + Mathf.Cos(g) * 0.045f, hook - 0.105f + Mathf.Sin(g) * 0.045f, z); }
            DetailKit.Tube(s, path, 0.0115f, 0f, true, 10);
            s.End();
        }

        /// <summary>Round link chain: links near, a thin bar further off.</summary>
        internal static void Chain(DetailSink s, Vector3 a, Vector3 b, float d)
        {
            Vector3 dir = b - a; float len = dir.magnitude; dir = dir / len;
            Vector3 x = DetailKit.Across(dir), y = Vector3.Cross(dir, x);
            float link = d * 6f;
            int n = Mathf.Max(1, Mathf.RoundToInt(len / (link - d * 1.6f)));
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                float e = s.Error(l);
                if (d * 3f < e) continue;
                if (e > d * 0.45f)
                {
                    // links are under a pixel: a thin square bar
                    for (int k = 0; k < 4; k++)
                    {
                        float g0 = (k + 0.5f) * Mathf.PI * 0.5f, g1 = g0 + Mathf.PI * 0.5f;
                        Vector3 p = (x * Mathf.Cos(g0) + y * Mathf.Sin(g0)) * (d * 0.9f), q = (x * Mathf.Cos(g1) + y * Mathf.Sin(g1)) * (d * 0.9f);
                        s.Quad(a + p, a + q, b + q, b + p, p + q);
                    }
                    continue;
                }
                // flat links, every second one turned; the hole in a link is under 2 cm and stays closed
                var flat = DetailKit.Facing(x, dir);
                var turned = DetailKit.Facing(y, dir);
                for (int i = 0; i < n; i++) DetailKit.One(s, l, a + dir * ((i + 0.5f) * len / n), new Vector3(d * 2.6f, link, d), (i & 1) == 0 ? flat : turned);
            }
        }
    }
}
