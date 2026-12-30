using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.City
{
    /// <summary>
    /// Lane B: everything one sees of the houses. Fronts of the core blocks and their rooms (Core), the lots along the four street ends and round
    /// the play area (Ring), the real skyline of midtown behind them (<see cref="CitySkyline"/>). Visual only: what stops feet and rounds comes from
    /// <see cref="CityPlan"/>. All of it is made by rules from <see cref="CityContext.Rng"/>, so every run gives the same town.
    /// </summary>
    public static partial class CityArchitecture
    {
        /// <summary>The top of the main tower, for the event that brings it down: three pieces, from the bottom; each has its pivot in the middle of
        /// its foot. Their parent is "T_Top" with its pivot at the break.</summary>
        public static readonly Transform[] TowerTop = new Transform[3];
        public const float BreakY = 105f, TopY = 150f;
        /// <summary>The tower has leaned since the war began: metres sideways per metre of height (east, north).</summary>
        public static readonly Vector2 TowerLean = new Vector2(0.016f, -0.026f);

        /// <summary>Renderers and triangles of the last build, for the log.</summary>
        public static string Report { get; private set; } = "";

        public static void Build(CityContext c)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            s = new CityShell();
            RoomLamps.Clear(); Boarded.Clear();
            for (int i = 0; i < 3; i++) TowerTop[i] = null;
            CityFires.Clear();
            CoreFronts(c);
            CoreRooms(c);
            MainTower(c);
            SteelFrame(c);
            var lots = Ring(c);
            Streets(c);
            long core = s.Quads;
            int far = CitySkyline.Build(c, s, lots);
            int n = s.Finish(c, out long tris);
            long near = s.NearTriangles;
            s = null;
            Report = $"{n} renderers, {tris} triangles ({core * 2} near and ring, {near} in rooms and seen only near by), {far} far buildings, {clock.ElapsedMilliseconds} ms";
            Debug.Log("[LR2] CITY architecture: " + Report);
        }

        internal readonly struct Lot { public readonly float x0, z0, x1, z1, top; public Lot(float x0, float z0, float x1, float z1, float top) { this.x0 = x0; this.z0 = z0; this.x1 = x1; this.z1 = z1; this.top = top; } }

        /// <summary>Can the front be seen from anywhere a soldier can stand?</summary>
        private static bool Seen(in Face f, float top)
        {
            foreach (float x in new[] { -44f, 44f }) foreach (float z in new[] { -48f, 48f })
                if (Vector3.Dot(new Vector3(x - f.o.x, 0f, z - f.o.z), f.n) > 0.4f) return true;
            return false;
        }

        /// <summary>A whole building from y0 up. <paramref name="hide"/>: per side the height up to which a neighbour covers it (0: free).
        /// <paramref name="street"/>: bit per side with shops on the ground.</summary>
        private static void House(float x0, float z0, float x1, float z1, float y0, float top, Style st, System.Random rnd, float[] hide, int street, float lit, float much, int lodLess = 0, float wreck = 0f)
        {
            top -= wreck;
            float w = x1 - x0, d = z1 - z0, y = y0;
            // straight up to the terrace, then in steps, as the law of 1916 wanted it
            float shoulder = st.steps && top - y0 > 34f ? Mathf.Max(y0 + 10f, 27f + 9f * (float)rnd.NextDouble()) : top;
            float next = Mathf.Min(top, shoulder);
            for (int tier = 0; tier < 8 && y < top - 1f; tier++)
            {
                next = y + Mathf.Max(1, Mathf.Round((next - y) / st.floor)) * st.floor;
                bool last = next >= top - 5f;
                for (int side = 0; side < 4; side++)
                {
                    var f = Face.Of(x0, z0, x1, z1, side);
                    if (!Seen(f, next)) continue;
                    float from = y, cover = tier == 0 && hide != null ? hide[side] : 0f;
                    bool party = cover > 0f;
                    if (cover >= next - 0.5f) continue;
                    if (cover > from) from = y + Mathf.Floor((cover - y) / st.floor) * st.floor;
                    Vector3 mid = f.P(f.width * 0.5f, 0f, 0f);
                    float away = Mathf.Max(0f, Mathf.Max(Mathf.Abs(mid.x) - 44f, Mathf.Abs(mid.z) - 48f));
                    int lod = Mathf.Clamp((away < 42f ? 0 : away < 95f ? 1 : 2) + (from > 70f ? 1 : 0) + lodLess, 0, 2);
                    float wall = from;
                    if (tier == 0 && y0 < 1f && (street & 1 << side) != 0 && from < 1f)
                    {
                        float shop = 4.9f;
                        if (away < 95f) Shops(f, st, y0, shop, rnd, lod); else Front(f, st.basis, 0f, y0, f.width, shop, 0f, All(58));
                        // two floors of stone over the shops, then the shaft
                        wall = shop;
                        if (!st.curtain && st.steps && st.basis != st.wall && next - wall > 5f * st.floor)
                        {
                            var stone = new Style { wall = st.basis, trim = st.trim, bay = st.bay, floor = st.floor, w = st.w, h = st.h, sill = st.sill, n = st.n, gap = st.gap, recess = st.recess + 0.06f, corner = st.corner, modern = st.modern, worn = st.worn, burn = st.burn, open = st.open, frame = st.frame };
                            Wall(f, stone, wall, wall + 2f * st.floor, rnd, lod, much, lit);
                            wall += 2f * st.floor;
                            if (lod < 2) Mould(f, st.trim, -0.18f, f.width + 0.18f, wall - 0.12f, wall + 0.14f, 0f, 0.18f, All(57));
                        }
                    }
                    Wall(f, st, wall, next, rnd, lod, much, lit, from < 1f && wall == from, party ? 0.72f : 0f);
                    if (!party || lod == 0) Cornice(f, st, next, lod);
                    if (st.fireEscape && lod < 2 && !party && tier == 0 && f.width > 7f && (street & 1 << side) != 0) FireEscape(f, f.width * 0.5f - 1.5f + (rnd.Next(3) - 1) * 2.5f, wall, st.floor, Mathf.Min(7, Mathf.RoundToInt((next - wall) / st.floor)), rnd, lod);
                }
                RoofOf(x0, z0, x1, z1, next, st, rnd, next > 90f ? 2 : 0, st.curtain ? 0.5f : 1.1f);
                y = next;
                if (last) break;
                // terraces: 2.5 to 4 m off each side, never less than 9 m wide
                float inX = Mathf.Min((x1 - x0 - 9f) * 0.5f, 2.2f + 2f * (float)rnd.NextDouble()), inZ = Mathf.Min((z1 - z0 - 9f) * 0.5f, 2.2f + 2f * (float)rnd.NextDouble());
                if (inX > 0.5f) { x0 += inX; x1 -= inX; }
                if (inZ > 0.5f) { z0 += inZ; z1 -= inZ; }
                next = top - y < 13f ? top : y + Mathf.Max(3f * st.floor, (top - y) * (0.35f + 0.2f * (float)rnd.NextDouble()));
                hide = null;
            }
            if (wreck > 0f) Broken(x0, z0, x1, z1, y, wreck, st, rnd); else RoofThings(x0, z0, x1, z1, y, st, rnd);
        }

        private static void RoofThings(float x0, float z0, float x1, float z1, float y, Style st, System.Random rnd)
        {
            float w = x1 - x0, d = z1 - z0;
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            if (w < 6f || d < 6f) return;
            float bx = R(x0 + 3f, x1 - 5f), bz = R(z0 + 3f, z1 - 5f), bh = R(2.8f, 4.5f);
            s.Box(st.curtain ? MetalDark : BrickDark, bx, y, bz, Mathf.Min(x1 - 1f, bx + R(3f, 6f)), y + bh, Mathf.Min(z1 - 1f, bz + R(3f, 5f)), 57);
            if (!st.curtain && y < 95f && rnd.Next(4) > 0) Tank(R(x0 + 3f, x1 - 3f), y, R(z0 + 3f, z1 - 3f), R(3f, 5.5f), R(1.7f, 2.1f), rnd.Next(5) == 0);
            for (int k = rnd.Next(2, 5); k > 0; k--) { float x = R(x0 + 1f, x1 - 3f), z = R(z0 + 1f, z1 - 3f); s.Box(Tin, x, y + 0.3f, z, x + R(1.2f, 2.4f), y + R(1.4f, 2.2f), z + R(1.2f, 2.2f), 57); }
            for (int k = rnd.Next(1, 4); k > 0; k--)
            {
                Vector3 p = new Vector3(R(x0 + 1f, x1 - 1f), y, R(z0 + 1f, z1 - 1f)); float h = R(4f, 11f);
                s.Bar(MetalDark, p, p + new Vector3(R(-0.4f, 0.4f), h, R(-0.4f, 0.4f)), 0.09f);
                for (float q = 0.5f; q < 1f; q += 0.18f) s.Bar(MetalDark, p + Vector3.up * (h * q) - Vector3.right * 0.6f, p + Vector3.up * (h * q) + Vector3.right * 0.6f, 0.04f);
            }
        }

        // ------------------------------------------------------------------------------------------------ the ring

        private static Style[] AvenueRow => new[] { Buffs, Slab, Deco, Reds, Sixties, Loft, Browns, Pale, Buffs, Grid, Deco, Browns, Loft, Slab, Reds, Buffs };
        private static Style[] StreetRow => new[] { Tenement, Loft, Tenement, Browns, Brown4, Buffs, Tenement, Grid, Loft, Brown4, Sixties, Reds };
        /// <summary>Brownstone houses, four windows wide at most.</summary>
        private static Style Brown4 => s_brownstone ??= new Style { name = "brownstone", wall = Brownstone, trim = Brownstone, basis = Brownstone, bay = 2.2f, floor = 3.5f, w = 1.0f, h = 2.0f, sill = 0.7f, lintel = true, cornice = 0.8f };
        private static Style s_brownstone;

        /// <summary>Closed rows of houses along the avenue and the street, corner towers behind the yards, a second row over them.</summary>
        private static List<Lot> Ring(CityContext c)
        {
            var lots = new List<Lot>();
            var rnd = c.Rng("ring");
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            float X = CityPlan.HalfX + 0.7f, Z = CityPlan.HalfZ + 0.7f, A = CityPlan.AvenueFront, S = CityPlan.StreetFront;
            const float Y = CityPlan.Kerb;
            int n = 0;
            // the four rows of the avenue: north and south, east and west side
            for (int ns = -1; ns <= 1; ns += 2)
                for (int ew = -1; ew <= 1; ew += 2)
                {
                    var row = new List<(float z0, float z1, float deep, float top, Style st)>();
                    float z = Z;
                    for (int k = 0; z < 150f; k++)
                    {
                        var st = AvenueRow[n++ % AvenueRow.Length];
                        float w = Mathf.Round(R(17f, 29f)), top = st.curtain ? R(95f, 150f) : st == Loft ? R(42f, 62f) : st == Deco ? R(110f, 165f) : R(62f, 128f);
                        if (k == 0) top = Mathf.Min(top, 90f);
                        row.Add((z, z + w, R(24f, 30f), top, st));
                        z += w;
                    }
                    for (int k = 0; k < row.Count; k++)
                    {
                        var q = row[k];
                        float x0 = ew > 0 ? A : -A - q.deep, x1 = ew > 0 ? A + q.deep : -A, z0 = ns > 0 ? q.z0 : -q.z1, z1 = ns > 0 ? q.z1 : -q.z0;
                        float before = k > 0 ? Shoulder(row[k - 1].st, row[k - 1].top) : 0f, after = k + 1 < row.Count ? Shoulder(row[k + 1].st, row[k + 1].top) : 0f;
                        var hide = new float[4];
                        hide[ns > 0 ? 0 : 2] = before; hide[ns > 0 ? 2 : 0] = after;
                        int street = 1 << (ew > 0 ? 3 : 1);
                        s.Use("Ring_" + Sector(x0 + x1, z0 + z1), c.Background);
                        if (k == 1 && ns > 0 && ew < 0) Sheared(x0, z0, x1, z1, 74f, rnd, hide);
                        else House(x0, z0, x1, z1, Y, q.top, q.st, rnd, hide, street, 0.09f, k < 3 ? 2f : 1.4f, 0, k == 1 || k == 3 && ns != ew ? 15f : 0f);
                        if (k == 2 || k == 0 && ew < 0 && ns > 0) Scaffold(Face.Of(x0, z0, x1, z1, ew > 0 ? 3 : 1), 1.5f, 11f, 5.2f, k == 0 ? 22f : 30f, rnd, 1);
                        lots.Add(new Lot(x0, z0, x1, z1, q.top));
                    }
                }
            s.Use("Ring_Bridges", c.Background);
            SkyBridge(112f, 41.3f, false, rnd); SkyBridge(-88f, 33.5f, true, rnd);
            // the street, both ways
            for (int ew = -1; ew <= 1; ew += 2)
                for (int ns = -1; ns <= 1; ns += 2)
                {
                    var row = new List<(float x0, float x1, float deep, float top, Style st)>();
                    float x = X;
                    for (int k = 0; x < 140f; k++)
                    {
                        var st = StreetRow[n++ % StreetRow.Length];
                        bool small = st == Tenement || st == Brown4;
                        float w = st == Brown4 ? 7.2f : small ? Mathf.Round(R(8f, 13f)) : Mathf.Round(R(15f, 24f)), top = st == Brown4 ? 18f : small ? 4.9f + 3.2f * rnd.Next(4, 7) : st == Loft ? R(34f, 52f) : R(48f, 105f);
                        int twins = st == Brown4 ? 3 : 1;
                        for (int t = 0; t < twins; t++) { row.Add((x, x + w, small ? 17f : R(20f, 24f), top, st)); x += w; }
                    }
                    for (int k = 0; k < row.Count; k++)
                    {
                        var q = row[k];
                        float z0 = ns > 0 ? S : -S - q.deep, z1 = ns > 0 ? S + q.deep : -S, x0 = ew > 0 ? q.x0 : -q.x1, x1 = ew > 0 ? q.x1 : -q.x0;
                        var hide = new float[4];
                        hide[ew > 0 ? 3 : 1] = k > 0 ? Shoulder(row[k - 1].st, row[k - 1].top) : 0f; hide[ew > 0 ? 1 : 3] = k + 1 < row.Count ? Shoulder(row[k + 1].st, row[k + 1].top) : 0f;
                        s.Use("Ring_" + Sector(x0 + x1, z0 + z1), c.Background);
                        House(x0, z0, x1, z1, Y, q.top, q.st, rnd, hide, 1 << (ns > 0 ? 0 : 2), 0.10f, k < 3 ? 1.9f : 1.3f, 0, !(q.st == Tenement || q.st == Brown4) && k % 3 == 1 ? 12f : 0f);
                        lots.Add(new Lot(x0, z0, x1, z1, q.top));
                    }
                }
            // behind the yards and over the low rows
            foreach (var (x0, z0, x1, z1, top, st) in new[]
            {
                (45f, 35f, 71f, 60f, 104f, Deco), (45f, -60f, 71f, -35f, 88f, Reds), (-71f, 35f, -45f, 60f, 112f, Buffs), (-71f, -60f, -45f, -35f, 96f, Browns),
                (75f, 34f, 102f, 62f, 138f, Slab), (-104f, -64f, -76f, -34f, 124f, Pale), (76f, -66f, 104f, -36f, 118f, Sixties), (-102f, 34f, -75f, 64f, 146f, Deco)
            })
            {
                s.Use("Ring_" + Sector(x0 + x1, z0 + z1), c.Background);
                House(x0, z0, x1, z1, Y, top, st, rnd, null, 0, 0.09f, 2f, x0 > 72f || x1 < -72f ? 1 : 0, st == Browns || st == Sixties ? 18f : st == Reds ? 12f : 0f);
                lots.Add(new Lot(x0, z0, x1, z1, top));
            }
            // the views down the streets end on a tower, as some avenues of the town do
            foreach (var (x0, z0, x1, z1, top, st) in new[]
            {
                (-24f, 306f, 24f, 340f, 168f, Deco), (-20f, -340f, 24f, -308f, 142f, Browns), (322f, -30f, 354f, 26f, 118f, Reds), (-350f, -24f, -318f, 30f, 134f, Sixties)
            })
            {
                s.Use("Ring_" + Sector(x0 + x1, z0 + z1), c.Background);
                House(x0, z0, x1, z1, Y, top, st, rnd, null, 0, 0.09f, 3f, z1 > 300f || z0 < -300f ? -2 : -1, st != Sixties ? 24f : 0f);
                lots.Add(new Lot(x0, z0, x1, z1, top));
            }
            return lots;
        }
        /// <summary>A closed bridge of glass and trusses over the avenue, two storeys, from house to house. A broken one has lost its middle: the ends
        /// sag, floor and iron hang.</summary>
        private static void SkyBridge(float z, float y, bool broken, System.Random rnd)
        {
            const float Wide = 5.2f, Fh = 3.9f; float A = CityPlan.AvenueFront + 0.5f;
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            var glass = new Style { name = "bridge", curtain = true, wall = CityMaterials.Bronze, spandrel = MetalDark, bay = 1.5f, floor = Fh, modern = true, corner = 0f, cornice = 0f, burn = 3f, open = broken ? 6f : 2.5f, worn = 0.6f };
            foreach (int q in broken ? new[] { -1, 1 } : new[] { 0 })
            {
                float a = q > 0 ? R(5.5f, 7.5f) : -A, b = q < 0 ? R(-8f, -5f) : A;
                foreach (int side in new[] { 0, 2 })
                {
                    var f = Face.Of(a, z - Wide * 0.5f, b, z + Wide * 0.5f, side);
                    Curtain(f, glass, y, y + 2f * Fh, rnd, 0, 1f, 0.03f);
                    // the truss outside: chords and diagonals of real steel
                    foreach (float h in new[] { -0.2f, Fh, 2f * Fh + 0.1f }) Mould(f, MetalDark, 0f, f.width, y + h - 0.22f, y + h + 0.22f, 0.05f, 0.4f, All(57));
                    int n = Mathf.Max(1, Mathf.RoundToInt(f.width / 5f)); float u = f.width / n;
                    for (int i = 0; i < n; i++) { bool up = i % 2 == 0; s.Bar(MetalDark, f.P(i * u, y + (up ? 0f : 2f * Fh), 0.25f), f.P((i + 1) * u, y + (up ? 2f * Fh : 0f), 0.25f), 0.3f, 57); s.Bar(MetalDark, f.P(i * u, y, 0.25f), f.P(i * u, y + 2f * Fh, 0.25f), 0.24f, 57); }
                    if (broken) for (int k = 0; k < 7; k++) { float x = q < 0 ? f.r.x > 0f ? f.width : 0f : f.r.x > 0f ? 0f : f.width; float h = y + R(-0.2f, 2f * Fh); Vector3 p = f.P(x, h, -R(0f, Wide * 0.5f)); s.Bar(MetalRust, p, p + new Vector3(-q * R(0.4f, 2.4f), -R(0.2f, 2.6f), R(-0.4f, 0.4f)), 0.1f + 0.12f * (k % 3), 57); }
                }
                s.Box(Concrete, a, y - 0.45f, z - Wide * 0.5f, b, y - 0.05f, z + Wide * 0.5f, 38); s.Box(Concrete, a, y + Fh - 0.25f, z - Wide * 0.5f + 0.15f, b, y + Fh, z + Wide * 0.5f - 0.15f, 62); s.Box(Tin, a, y + 2f * Fh, z - Wide * 0.5f - 0.1f, b, y + 2f * Fh + 0.25f, z + Wide * 0.5f + 0.1f, 57);
                if (!broken) for (float x = a + 2.5f; x < b; x += 5f) s.Box(MetalDark, x - 0.1f, y - 0.75f, z - Wide * 0.5f, x + 0.1f, y - 0.45f, z + Wide * 0.5f, 57);
                else for (int k = 0; k < 4; k++) s.Box(k % 2 == 0 ? Concrete : Tin, new Vector3((q < 0 ? b : a) - q * R(0.1f, 0.6f), y - R(0.6f, 1.6f) + (k / 2) * Fh, z + (k % 2 == 0 ? -1.3f : 1.3f)), new Vector3(R(1.6f, 3.4f), 0.2f, 2f), Quaternion.Euler(R(-10f, 10f), R(-8f, 8f), q * R(40f, 72f)), 57);
            }
            // cables that slid off it
            for (int k = 0; k < 5; k++)
            {
                float x0 = R(-A, -3f), x1 = R(3f, A), dip = R(1f, 6f), zz = z + (k % 2 == 0 ? -1f : 1f) * (Wide * 0.5f + 0.45f); Vector3 last = new Vector3(x0, y - 0.3f, zz);
                for (int i = 1; i <= 10; i++) { float t = i / 10f; Vector3 p = new Vector3(Mathf.Lerp(x0, x1, t), y - 0.3f - dip * 4f * t * (1f - t), zz); s.Bar(MetalDark, last, p, 0.07f, 58); last = p; }
            }
        }
        private static float Shoulder(Style st, float top) => st.steps && top > 34.2f ? 27f : top - 4f;
        private static int Sector(float x, float z) => (int)((Mathf.Atan2(z, x) / (2f * Mathf.PI) + 0.5f) * 7.999f);

        /// <summary>A house whose front was torn away: the floors stand open one over the other, some hang, the cross walls and columns show.</summary>
        private static void Sheared(float x0, float z0, float x1, float z1, float top, System.Random rnd, float[] hide)
        {
            const float Fh = 3.7f;
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            bool west = x1 < 0f;                                    // its front looks at the avenue
            var st = Browns;
            int floors = Mathf.FloorToInt(top / Fh);
            float w = z1 - z0;
            var face = Face.Of(x0, z0, x1, z1, west ? 1 : 3);
            for (int side = 0; side < 4; side++)
            {
                if (side == (west ? 1 : 3)) continue;
                var f = Face.Of(x0, z0, x1, z1, side);
                if (Seen(f, top)) Wall(f, st, Mathf.Floor(hide[side] / Fh) * Fh + 0.15f, floors * Fh + 0.15f, rnd, 0, 1.5f, 0.02f, false, 0.6f);
            }
            var dark = All(62); var black = All(60);
            for (int j = 0; j <= floors; j++)
            {
                float y = j * Fh + 0.15f, cut = 0.6f + 3.4f * Mathf.Clamp01(Mathf.Sin(j * 0.33f + 0.4f)) + R(0f, 1.2f);
                // each floor broke off along its own ragged line
                for (float x = 0f; x < w - 0.05f;)
                {
                    float q = Mathf.Min(R(1.2f, 2.8f), w - x), e = cut + R(-0.7f, 0.7f);
                    Level(face, Concrete, x, x + q, y, -e, -13f, true, dark);
                    Level(face, Concrete, x, x + q, y - 0.3f, -e, -13f, false, black);
                    Front(face, Concrete, x, y - 0.3f, x + q, y, -e, All(56));
                    for (int b = 0; b < 3; b++) { float bx = x + R(0f, q), l = R(0.3f, 1.4f); Vector3 a = face.P(bx, y - 0.15f, -e); s.Bar(MetalRust, a, face.P(bx + R(-0.2f, 0.2f), y - 0.15f - l * 0.7f, -e + l * 0.6f), 0.035f); }
                    if (j > 1 && rnd.Next(7) == 0)
                    {
                        float l = R(1.8f, 3.6f); var turn = Quaternion.LookRotation(face.n, Vector3.up) * Quaternion.Euler(R(50f, 78f), 0f, R(-6f, 6f));
                        s.Box(Concrete, face.P(x + q * 0.5f, y - 0.2f - l * 0.45f, -e + l * 0.18f), new Vector3(q * 0.9f, 0.26f, l), turn, 57);
                    }
                    x += q;
                }
                if (j == floors) break;
                Front(face, Plaster, 0f, y, w, y + Fh - 0.3f, -13f, black);
                Cheek(face, st.wall, 0f, y, y + Fh, 0f, -13f, true, dark); Cheek(face, st.wall, w, y, y + Fh, 0f, -13f, false, dark);
                for (float x = 4.5f; x < w - 2f; x += 5.2f)
                {
                    float d = -cut - 1.1f;
                    if (rnd.Next(8) > 0) { Front(face, Concrete, x - 0.25f, y, x + 0.25f, y + Fh - 0.3f, d, dark); Cheek(face, Concrete, x + 0.25f, y, y + Fh, d, d - 0.5f, true, dark); Cheek(face, Concrete, x - 0.25f, y, y + Fh, d, d - 0.5f, false, dark); }
                    if (rnd.Next(3) > 0) { float d1 = d - R(1.5f, 3f); Cheek(face, Plaster, x + 0.08f, y, y + Fh - 0.3f, d1, -13f, true, All(57)); Cheek(face, Plaster, x - 0.08f, y, y + Fh - 0.3f, d1, -13f, false, All(57)); Front(face, Plaster, x - 0.08f, y, x + 0.08f, y + Fh - 0.3f, d1, All(59)); }
                }
                for (int k = 0; k < 7; k++) s.Box(rnd.Next(3) == 0 ? Wood : Rubble, face.P(R(1f, w - 1f), y + 0.2f, -cut - R(0.3f, 4f)), new Vector3(R(0.3f, 1.4f), R(0.2f, 0.7f), R(0.3f, 0.9f)), Quaternion.Euler(R(-20f, 20f), R(0f, 360f), R(-15f, 15f)), 57);
                // what is left of the front at both ends
                foreach (bool left in new[] { true, false }) for (float y2 = y; y2 < y + Fh; y2 += 0.6f) { float q = R(0.4f, 2.4f); Mould(face, st.wall, left ? 0f : w - q, left ? q : w, y2, Mathf.Min(y + Fh, y2 + 0.6f), -0.4f, 0f, All(rnd.Next(48, 56))); }
            }
            // the heap at its foot
            for (int k = 0; k < 90; k++)
            {
                float d = R(-3f, 5.5f), x = R(0f, w), big = R(0.3f, 1.8f);
                float y = 2.6f * Mathf.Clamp01(1f - Mathf.Abs(d) / 5.5f) * R(0.2f, 1f);
                s.Box(k % 3 == 0 ? st.wall : k % 3 == 1 ? Concrete : Rubble, face.P(x, y, d), new Vector3(big, big * R(0.3f, 0.7f), big * R(0.5f, 1.1f)), Quaternion.Euler(R(-40f, 40f), R(0f, 360f), R(-40f, 40f)), 57);
            }
        }

        // ------------------------------------------------------------------------------------------------ the streets that run on

        private static void Streets(CityContext c)
        {
            void Ground(string mat, float x0, float z0, float x1, float z1, float y, int cell = 56)
            {
                // squares of 12 m so that the stains differ
                for (float x = x0; x < x1 - 0.01f; x += 12f) for (float z = z0; z < z1 - 0.01f; z += 12f)
                {
                    float a = Mathf.Min(x1, x + 12f), b = Mathf.Min(z1, z + 12f);
                    s.Flat(mat, new Vector3(x, y, z), new Vector3(x, y, b), new Vector3(a, y, b), new Vector3(a, y, z), cell);
                }
            }
            const float K = CityPlan.Kerb, AK = CityPlan.AvenueKerb, SK = CityPlan.StreetKerb, Far = 420f;
            s.Use("Street", c.Background, default, false);
            foreach (int q in new[] { -1, 1 })
            {
                float a = q > 0 ? 66f : -Far, b = q > 0 ? Far : -66f, e = q > 0 ? 62f : -Far, f = q > 0 ? Far : -62f;
                Ground("Asphalt", -AK, a, AK, b, 0f); Ground("Asphalt", e, -SK, f, SK, 0f);
                foreach (int k in new[] { -1, 1 })
                {
                    float wa = k > 0 ? AK : -CityPlan.AvenueFront - 1f, wb = k > 0 ? CityPlan.AvenueFront + 1f : -AK;
                    Ground("Sidewalk", wa, a, wb, b, K);
                    s.Flat(Concrete, k > 0 ? new Vector3(AK, 0f, b) : new Vector3(-AK, 0f, a), k > 0 ? new Vector3(AK, K, b) : new Vector3(-AK, K, a), k > 0 ? new Vector3(AK, K, a) : new Vector3(-AK, K, b), k > 0 ? new Vector3(AK, 0f, a) : new Vector3(-AK, 0f, b));
                    float za = k > 0 ? SK : -CityPlan.StreetFront - 1f, zb = k > 0 ? CityPlan.StreetFront + 1f : -SK;
                    Ground("Sidewalk", e, za, f, zb, K);
                }
            }
            // under everything that is not a street: the ground of the blocks
            foreach (int qx in new[] { -1, 1 }) foreach (int qz in new[] { -1, 1 })
            {
                float x0 = qx > 0 ? 15f : -Far, x1 = qx > 0 ? Far : -15f, z0 = qz > 0 ? 9f : -Far, z1 = qz > 0 ? Far : -9f;
                s.Flat(Concrete, new Vector3(x0, -0.06f, z0), new Vector3(x0, -0.06f, z1), new Vector3(x1, -0.06f, z1), new Vector3(x1, -0.06f, z0), 57);
            }
            // paint on the road: lanes, stop lines, the ladder of the crosswalks; worn away in places
            var rnd = c.Rng("paint");
            const float Up = 0.006f;
            void Line(string mat, float x0, float z0, float x1, float z1, float gone)
            {
                bool alongZ = z1 - z0 > x1 - x0; float len = alongZ ? z1 - z0 : x1 - x0;
                for (float a = 0f; a < len;)
                {
                    float q = Mathf.Min(len - a, 0.25f + 0.9f * (float)rnd.NextDouble());
                    if (rnd.NextDouble() > gone)
                    {
                        float bx0 = alongZ ? x0 : x0 + a, bx1 = alongZ ? x1 : x0 + a + q, bz0 = alongZ ? z0 + a : z0, bz1 = alongZ ? z0 + a + q : z1;
                        s.Flat(mat, new Vector3(bx0, Up, bz0), new Vector3(bx0, Up, bz1), new Vector3(bx1, Up, bz1), new Vector3(bx1, Up, bz0), rnd.Next(3) == 0 ? 62 : 57);
                    }
                    a += q;
                }
            }
            bool Lid(float x, float z) => x > 0.5f && x < 8.5f && z > -13.5f && z < -5.5f;
            foreach (float x in new[] { -5.4f, -1.8f, 1.8f, 5.4f })
                for (float z = -140f; z < 140f; z += 9f) if (Mathf.Abs(z + 1.5f) > 12f && !Lid(x, z) && !Lid(x, z + 3f)) Line(CityMaterials.PaintWhite, x - 0.06f, z, x + 0.06f, z + 3f, 0.22f);
            foreach (int q in new[] { -1, 1 })
            {
                for (float x = 13f; x < 140f; x += 9f) Line("PaintYellow", q > 0 ? x : -x - 3f, -0.06f, q > 0 ? x + 3f : -x, 0.06f, 0.22f);
                // crosswalks: bars 0.6 wide across the avenue (north and south) and the street
                for (float x = -8.4f; x < 8.2f; x += 1.2f) { float z0 = q > 0 ? 5.6f : -8.9f; if (!(q < 0 && x + 0.6f > 0.9f)) Line(CityMaterials.PaintWhite, x, z0, x + 0.6f, z0 + 3.2f, 0.2f); }
                for (float z = -4.5f; z < 4.3f; z += 1.2f) { float x0 = q > 0 ? 9.6f : -12.8f; Line(CityMaterials.PaintWhite, x0, z, x0 + 3.2f, z + 0.6f, 0.2f); }
            }
            Line(CityMaterials.PaintWhite, -9f, 9.6f, 9f, 10f, 0.2f);
        }
    }
}
