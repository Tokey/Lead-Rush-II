using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.City
{
    /// <summary>The blocks one plays in: their walls get brick or stone outside and plaster inside, their openings frames and stones, the storeys
    /// above them the facade kit; then the rooms, the main tower, the steel frame, the ironwork of the deck and the station.</summary>
    public static partial class CityArchitecture
    {
        private sealed class Dress { public string block, low, high; public Style above; public float from, top; public int sign; }
        private static Dress[] s_blocks;
        // made when first asked for: the styles are in another part of this class, and the order of static fields between files is open
        private static Dress[] Blocks => s_blocks ??= new[]
        {
            new Dress { block = "C1", low = Limestone, high = Brick, above = Reds, from = 11.9f, top = 58f, sign = 9 },
            new Dress { block = "C2", low = Limestone, high = CityMaterials.Buff, above = Buffs, from = 11.9f, top = 64f, sign = 0 },
            new Dress { block = "B1", low = BrickDark, high = BrickDark, above = Browns, from = 8.3f, top = 32f, sign = 2 },
            new Dress { block = "B2", low = Brownstone, high = Limestone, above = Loft, from = 8.3f, top = 36f, sign = 6 },
            new Dress { block = "K1", low = Limestone, high = CityMaterials.White, sign = 5 },
            new Dress { block = "K3", low = BrickDark, high = CityMaterials.Buff, sign = 1 },
        };
        private static Dress DressOf(string name) { foreach (var d in Blocks) if (name.Length > 5 && string.CompareOrdinal(name, 2, d.block, 0, 2) == 0 && name[4] == '_') return d; return null; }

        /// <summary>The side of its block a wall stands on: 0 south, 1 east, 2 north, 3 west, or -1.</summary>
        private static int SideOf(in CityPlan.Footprint b, Vector3 p)
        {
            if (Mathf.Abs(p.z - b.z0) < 0.45f) return 0;
            if (Mathf.Abs(p.x - b.x1) < 0.45f) return 1;
            if (Mathf.Abs(p.z - b.z1) < 0.45f) return 2;
            return Mathf.Abs(p.x - b.x0) < 0.45f ? 3 : -1;
        }

        private static void CoreFronts(CityContext c)
        {
            foreach (var r in c.Structures.GetComponentsInChildren<MeshRenderer>(true))
            {
                var d = DressOf(r.name);
                if (d == null) continue;
                var block = CityPlan.Block(d.block);
                int side = SideOf(block, r.transform.position);
                if (side < 0) { r.sharedMaterial = CityMaterials.World(r.name.Contains("_F1_") ? Plaster : CityMaterials.Peel); continue; }
                string wall = r.name.Contains("_F1_") ? d.low : d.high;
                // the core gives outer walls a second part on the room side (CityMeshes.LinedCube)
                if (r.sharedMaterials.Length == 2) r.sharedMaterials = new[] { CityMaterials.World(wall), CityMaterials.World(r.name.Contains("_F1_") ? Plaster : CityMaterials.Peel) };
                else r.sharedMaterial = CityMaterials.World(wall);
            }

            foreach (var d in Blocks)
            {
                var b = CityPlan.Block(d.block);
                var rnd = c.Rng("front" + d.block);
                s.Use("Core_" + d.block, c.Structures);
                float floor2 = CityPlan.Floor2, roof = d.above == null ? 8.6f : d.from;
                string stone = d.low == Limestone ? Limestone : d.high == Limestone ? Limestone : Concrete;
                for (int side = 0; side < 4; side++)
                {
                    var f = Face.Of(b.x0, b.z0, b.x1, b.z1, side);
                    // the course between shop and flats, one under the storeys above
                    Mould(f, stone, -0.14f, f.width + 0.14f, 4.62f, 4.86f, 0f, 0.14f, All(57));
                    Mould(f, stone, -0.2f, f.width + 0.2f, 4.86f, 4.96f, 0f, 0.2f, All(59));
                    if (d.above != null) { Mould(f, stone, -0.1f, f.width + 0.1f, roof - 0.12f, roof + 0.12f, 0f, 0.1f, All(57)); }
                    else Cornice(f, new Style { cornice = 0.55f, trim = stone }, 9.55f, 0);
                    if (d.above == null) Mould(f, stone, 0f, f.width, 9.7f, 9.8f, -0.34f, 0.05f, All(59));
                }
                if (d.above != null) House(b.x0, b.z0, b.x1, b.z1, roof, d.top, d.above, rnd, null, 0, 0.10f, 2.2f);
                if (d.block == "C1") FireEscape(Face.Of(b.x0, b.z0, b.x1, b.z1, 2), 3f, roof + 0.3f, d.above.floor, 4, rnd, 0);
                if (d.block == "C2") Scaffold(Face.Of(b.x0, b.z0, b.x1, b.z1, 3), 0.5f, 9.7f, roof + 0.4f, 33f, rnd, 0);
                if (d.block == "B1") Scaffold(Face.Of(b.x0, b.z0, b.x1, b.z1, 1), 1f, 10.4f, roof + 0.4f, 24f, rnd, 0);
                if (d.block == "B2") FireEscape(Face.Of(b.x0, b.z0, b.x1, b.z1, 0), 6f, roof + 0.3f, d.above.floor, 5, rnd, 0);
            }

            var pick = c.Rng("openings");
            float R(float a, float b) => a + (float)pick.NextDouble() * (b - a);
            foreach (var o in CityPlan.Openings)
            {
                Dress d = null;
                foreach (var q in Blocks) if (q.block == o.block) d = q;
                if (d == null) continue;
                var b = CityPlan.Block(o.block);
                int side = SideOf(b, o.at);
                s.Use("Core_" + d.block, c.Structures);
                if (side < 0) { InnerDoor(o); continue; }
                var f = Face.Of(b.x0, b.z0, b.x1, b.z1, side);
                float x = Vector3.Dot(o.at - f.o, f.r), x0 = x - o.width * 0.5f, x1 = x + o.width * 0.5f, y0 = o.at.y + o.sill, y1 = o.at.y + o.head;
                string stone = d.low == Limestone || d.high == Limestone ? Limestone : Concrete, frame = o.floor == 1 ? MetalDark : Wood;
                var dirt = All(57);
                // frame in the middle of the wall
                void Frame(float a, float e, float ya, float yb) => Mould(f, frame, a, e, ya, yb, -0.26f, -0.17f, All(58));
                Frame(x0, x0 + 0.07f, y0, y1); Frame(x1 - 0.07f, x1, y0, y1); Frame(x0 + 0.07f, x1 - 0.07f, y1 - 0.08f, y1);
                if (!o.IsDoor)
                {
                    Frame(x0 + 0.07f, x1 - 0.07f, y0, y0 + 0.06f);
                    Mould(f, stone, x0 - 0.1f, x1 + 0.1f, y0 - 0.14f, y0 + 0.01f, 0f, 0.1f, dirt);
                    // splinters of the panes stay in the frame, where nobody climbs through
                    for (int k = pick.Next(4, 9); k > 0; k--)
                    {
                        float l = R(0.08f, 0.3f), w = R(0.06f, 0.2f); int e = pick.Next(3);
                        float px = e == 0 ? x0 + 0.07f : e == 1 ? x1 - 0.07f : R(x0 + 0.1f, x1 - 0.1f), py = e == 2 ? y1 - 0.08f : R(y0 + 0.5f * (y1 - y0), y1 - 0.15f);
                        Vector3 p0 = f.P(px, py, -0.215f), p1 = e == 2 ? f.P(px + w, py, -0.215f) : f.P(px, py + w, -0.215f), p2 = e == 2 ? f.P(px + w * R(0f, 1f), py - l, -0.215f) : f.P(px + (e == 0 ? l : -l) * 0.6f, py + w * R(0f, 1f), -0.215f);
                        s.Triangle(CityMaterials.Shard, p0, p1, p2, f.n, f.r, new Vector2(px, py), new Vector2(px, py + w), new Vector2(px + l, py));
                    }
                }
                if (o.floor > 1) { Mould(f, stone, x0 - 0.14f, x1 + 0.14f, y1, y1 + 0.26f, 0f, 0.05f, dirt); Mould(f, stone, x - 0.11f, x + 0.11f, y1 - 0.02f, y1 + 0.34f, 0f, 0.09f, All(59)); }
                else
                {
                    Mould(f, stone, x0 - 0.22f, x0, y0 - (o.IsDoor ? 0f : 0.14f), y1 + 0.2f, 0f, 0.07f, dirt); Mould(f, stone, x1, x1 + 0.22f, y0 - (o.IsDoor ? 0f : 0.14f), y1 + 0.2f, 0f, 0.07f, dirt);
                    Mould(f, stone, x0, x1, y1, y1 + 0.2f, 0f, 0.07f, dirt);
                }
                // a radiator under the windows of the flats
                if (!o.IsDoor && o.floor > 1 && o.sill > 0.85f && pick.Next(3) > 0)
                    for (int k = 0; k < 9; k++) { float a = x - 0.4f + k * 0.09f; Mould(f, "PaintWhite", a, a + 0.06f, o.at.y + 0.12f, o.at.y + 0.72f, -0.55f, -0.44f, All(58)); s.Flat(CityMaterials.PaintWhite, f.P(a + 0.06f, o.at.y + 0.12f, -0.55f), f.P(a + 0.06f, o.at.y + 0.72f, -0.55f), f.P(a, o.at.y + 0.72f, -0.55f), f.P(a, o.at.y + 0.12f, -0.55f), 57); }
            }

            // rags of curtains in the flats
            foreach (var o in CityPlan.Openings)
            {
                Dress d = null;
                foreach (var q in Blocks) if (q.block == o.block) d = q;
                if (d == null || o.IsDoor || o.floor < 2 || pick.Next(4) == 0) continue;
                var b = CityPlan.Block(o.block);
                int side = SideOf(b, o.at);
                if (side < 0) continue;
                s.Use("Rooms_" + d.block, c.Structures);
                var f = Face.Of(b.x0, b.z0, b.x1, b.z1, side);
                float x = Vector3.Dot(o.at - f.o, f.r), top = o.at.y + o.head + 0.18f, wide = o.width * 0.5f + 0.25f;
                s.Bar(MetalDark, f.P(x - wide - 0.1f, top, -0.5f), f.P(x + wide + 0.1f, top - (pick.Next(3) == 0 ? 0.25f : 0f), -0.5f), 0.025f);
                string cloth = pick.Next(2) == 0 ? CityMaterials.Cloth : CityMaterials.ClothRed;
                foreach (int e in new[] { -1, 1 })
                {
                    if (pick.Next(4) == 0) continue;
                    float at = x + e * wide, l = R(0.7f, 2.0f);
                    for (int k = 0; k < 5; k++)
                    {
                        float a = at - e * k * 0.07f, z = -0.5f + (k % 2 == 0 ? 0.03f : -0.03f), a2 = at - e * (k + 1) * 0.07f, z2 = -0.5f + (k % 2 == 0 ? -0.03f : 0.03f), h = top - l * R(0.75f, 1f);
                        s.Flat(cloth, f.P(a, h, z), f.P(a, top, z), f.P(a2, top, z2), f.P(a2, h, z2), 57); s.Flat(cloth, f.P(a2, h, z2), f.P(a2, top, z2), f.P(a, top, z), f.P(a, h, z), 58);
                    }
                }
            }

            // signs over the shops, and blind windows where a wall of the flats is long and empty
            foreach (var d in Blocks)
            {
                var b = CityPlan.Block(d.block);
                s.Use("Core_" + d.block, c.Structures);
                var rnd = c.Rng("signs" + d.block);
                for (int side = 0; side < 4; side++)
                {
                    var f = Face.Of(b.x0, b.z0, b.x1, b.z1, side);
                    bool avenue = Mathf.Abs(Mathf.Abs(f.P(0f, 0f, 0f).x) - 15f) < 0.1f && side % 2 == 1, street = side % 2 == 0 && Mathf.Abs(f.o.z) < 14f;
                    if (avenue || street)
                    {
                        int k = Mathf.Max(1, Mathf.RoundToInt(f.width / 7f));
                        for (int i = 0; i < k; i++) { float w = f.width / k; Sign(f, d.sign + i * 5 + side, i * w + 0.6f, 3.32f, (i + 1) * w - 0.6f, 4.12f, 0.16f); }
                    }
                    if (!avenue && !street) BackThings(f, 0.2f, d.above != null ? d.from : 8.6f, rnd, (x, y, q) =>
                    {
                        foreach (var o in CityPlan.Openings) if (o.block == d.block && SideOf(b, o.at) == side && Mathf.Abs(Vector3.Dot(o.at - f.o, f.r) - x) < o.width * 0.5f + q && y > o.at.y - 0.5f && y < o.at.y + o.head + 0.5f) return false;
                        foreach (var st in CityPlan.Stairs) { Vector3 m = (st.foot + st.head) * 0.5f; if (Mathf.Abs(Vector3.Dot(m - f.o, f.n)) < 3f && Mathf.Abs(Vector3.Dot(m - f.o, f.r) - x) < 5f && y < 6f) return false; }
                        return true;
                    });
                    for (int floor = 2; floor <= (d.above != null && d.block[0] == 'C' ? 3 : 2); floor++)
                    {
                        float y = floor == 2 ? CityPlan.Floor2 : CityPlan.Floor3;
                        for (float x = 1.5f; x < f.width - 1.4f; x += 2.45f)
                        {
                            bool free = true;
                            foreach (var o in CityPlan.Openings) if (o.block == d.block && o.floor == floor && SideOf(b, o.at) == side && Mathf.Abs(Vector3.Dot(o.at - f.o, f.r) - x) < o.width * 0.5f + 1.05f) free = false;
                            if (!free) continue;
                            BlindWindow(f, d, x, y + 1f, 1.1f, 1.7f, rnd);
                        }
                    }
                }
            }
        }

        /// <summary>A window that was closed: bricked up long ago, boarded or shut with steel. It lies on the wall, stone sill and lintel round it.</summary>
        private static void BlindWindow(in Face f, Dress d, float x, float y, float w, float h, System.Random rnd)
        {
            string stone = d.low == Limestone || d.high == Limestone ? Limestone : Concrete;
            float a = x - w * 0.5f, b = x + w * 0.5f;
            Mould(f, stone, a - 0.1f, b + 0.1f, y - 0.14f, y, 0f, 0.1f, All(57));
            Mould(f, stone, a - 0.14f, b + 0.14f, y + h, y + h + 0.26f, 0f, 0.05f, All(57));
            int k = rnd.Next(5);
            if (k < 2) Pane(f, new[] { 11, 4, 8, 13, 5 }[rnd.Next(5)], a, y, b, y + h, 0.012f, rnd);
            else if (k == 2) for (float q = y + 0.05f; q < y + h - 0.2f; q += 0.27f) { float t = (float)rnd.NextDouble() * 0.05f; Mould(f, CityMaterials.Planks, a - 0.08f, b + 0.08f, q, q + 0.23f, 0f, 0.03f, All(rnd.Next(2) == 0 ? 57 : 58)); }
            else if (k == 3) Front(f, CityMaterials.Shutter, a, y, b, y + h, 0.02f, new Dirt(24 + rnd.Next(8), a, y, w, h));
            else Front(f, d.high == BrickDark ? Brick : BrickDark, a, y, b, y + h, 0.008f, new Dirt(rnd.Next(8), a, y, w, h));
            foreach (float q in new[] { a - 0.05f, b }) Mould(f, stone, q, q + 0.05f, y, y + h, 0f, 0.03f, All(58));
        }

        private static void InnerDoor(in CityPlan.Opening o)
        {
            if (!o.IsDoor) return;
            bool alongZ = o.side == 'E' || o.side == 'W';
            for (int q = 0; q < 2; q++)
            {
                Vector3 n = alongZ ? (q == 0 ? Vector3.right : Vector3.left) : (q == 0 ? Vector3.forward : Vector3.back), r = Vector3.Cross(Vector3.up, -n);
                var f = new Face(o.at - r * (o.width * 0.5f) + n * 0.15f, r, n, o.width);
                float y0 = o.at.y, y1 = y0 + o.head;
                Mould(f, Wood, -0.11f, 0f, y0, y1 + 0.11f, 0f, 0.03f, All(57)); Mould(f, Wood, o.width, o.width + 0.11f, y0, y1 + 0.11f, 0f, 0.03f, All(57)); Mould(f, Wood, 0f, o.width, y1, y1 + 0.11f, 0f, 0.03f, All(57));
            }
        }

        // ------------------------------------------------------------------------------------------------ rooms

        private static void CoreRooms(CityContext c)
        {
            var rnd = c.Rng("rooms");
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            // a floor or a ceiling in squares of 3 m, each with its own stains
            void Sheet(string mat, float x0, float z0, float x1, float z1, float y, bool up, float dark)
            {
                int nx = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / 3f)), nz = Mathf.Max(1, Mathf.RoundToInt((z1 - z0) / 3f));
                for (int i = 0; i < nx; i++) for (int j = 0; j < nz; j++)
                {
                    float a = Mathf.Lerp(x0, x1, i / (float)nx), b = Mathf.Lerp(x0, x1, (i + 1) / (float)nx), p = Mathf.Lerp(z0, z1, j / (float)nz), q = Mathf.Lerp(z0, z1, (j + 1) / (float)nz);
                    int cell = rnd.NextDouble() < dark ? 38 + rnd.Next(4) : rnd.Next(8);
                    if (up) s.Flat(mat, new Vector3(a, y, p), new Vector3(a, y, q), new Vector3(b, y, q), new Vector3(b, y, p), cell);
                    else s.Flat(mat, new Vector3(a, y, q), new Vector3(a, y, p), new Vector3(b, y, p), new Vector3(b, y, q), cell);
                }
            }
            string FloorOf(string block, int floor) => block == "T" ? Tile : block == "K2" ? null : floor == 1 ? (block[0] == 'B' ? CityMaterials.Floor : block[0] == 'K' ? Tile : CityMaterials.Floor) : Wood;
            foreach (var b in CityPlan.Solids)
            {
                if (b.name.Length < 6) continue;
                string block = b.name.Substring(2, b.name[3] == '_' ? 1 : 2);
                if (b.kind == CityPlan.Kind.Slab && b.name.Contains("_Slab") && b.name.Contains("_F"))
                {
                    s.Use("Rooms_" + block, c.Structures);
                    int under = b.name.Contains("_F1_") ? 1 : b.name.Contains("_F2_") ? 2 : 3;
                    string top = FloorOf(block, under + 1);
                    bool roof = block[0] == 'K' && block != "K2" && under == 2;
                    if (roof) top = CityMaterials.Roof;
                    if (top != null && !(block[0] == 'B' && under == 2)) Sheet(top, b.min.x, b.min.z, b.max.x, b.max.z, b.max.y + 0.008f, true, 0.12f);
                    if (block != "K2") Sheet(Plaster, b.min.x, b.min.z, b.max.x, b.max.z, b.min.y - 0.006f, false, 0f);
                }
                // pieces over the windows are too small to have a lining of their own
                if (b.kind == CityPlan.Kind.Wall && DressOf(b.name) != null && (Mathf.Max(b.Size.x, b.Size.z) < 0.8f || b.Size.y < 0.8f))
                {
                    int out_ = SideOf(CityPlan.Block(block), b.Centre);
                    if (out_ >= 0)
                    {
                        s.Use("Rooms_" + block, c.Structures);
                        var f = Face.Of(b.min.x, b.min.z, b.max.x, b.max.z, (out_ + 2) % 4);
                        Front(f, b.name.Contains("_F1_") ? Plaster : CityMaterials.Peel, 0f, b.min.y, f.width, b.max.y, 0.004f, All(57));
                    }
                }
                // skirting along the foot of every standing piece of wall, on the room side
                if (b.kind == CityPlan.Kind.Wall && (b.name.Contains("_F1_") || b.name.Contains("_F2_") || b.name.Contains("_F3_")) && !b.name.Contains("Lintel") && DressOf(b.name) != null)
                {
                    s.Use("Rooms_" + block, c.Structures);
                    var foot = CityPlan.Block(block);
                    int side = SideOf(foot, b.Centre);
                    bool alongX = b.Size.x > b.Size.z;
                    for (int q = 0; q < 2; q++)
                    {
                        int look = alongX ? (q == 0 ? 0 : 2) : (q == 0 ? 1 : 3);
                        if (look == side) continue;
                        var f = Face.Of(b.min.x, b.min.z, b.max.x, b.max.z, look);
                        if (f.width < 0.3f) continue;
                        bool ground = b.name.Contains("_F1_");
                        Mould(f, ground ? Tile : Wood, 0f, f.width, b.min.y, b.min.y + (ground ? 0.14f : 0.16f), 0f, 0.018f, All(57), true, true);
                        if (block[0] == 'K' && ground) { Front(f, Tile, 0f, b.min.y + 0.14f, f.width, Mathf.Min(b.max.y, b.min.y + 1.45f), 0.008f, new Dirt(48 + rnd.Next(8), 0f, b.min.y, Mathf.Max(2f, f.width), 1.6f)); }
                        // inner walls: shelves in the shops, paper and frames in the flats
                        if (b.Size.y > 2f && f.width > 1.3f && rnd.Next(5) > 1) Furnish(f, f.width, b.min.y, ground, rnd);
                        else if (b.Size.y > 2f && f.width > 1.3f) Scars(f, b.min.y, rnd);
                        if (side >= 0 || f.width < 2.2f) continue;
                        if (ground && rnd.Next(3) > 0) Shelf(f, 0.3f, Mathf.Min(f.width - 0.3f, 0.3f + R(1.6f, 3.2f)), b.min.y, rnd);
                        else if (!ground) for (float x = R(0.5f, 1.2f); x < f.width - 0.8f; x += R(1.1f, 2f)) { float w = R(0.3f, 0.6f), h = R(0.35f, 0.7f), y = b.min.y + R(1.4f, 1.7f); if (rnd.Next(3) > 0) { Mould(f, Wood, x, x + w, y, y + h, 0f, 0.025f, All(58)); Front(f, "Brownstone", x + 0.04f, y + 0.04f, x + w - 0.04f, y + h - 0.04f, 0.027f, All(rnd.Next(56, 64))); } }
                    }
                }
            }
            foreach (var d in Blocks)
            {
                var b = CityPlan.Block(d.block);
                s.Use("Rooms_" + d.block, c.Structures);
                // the ground floor, where there is ground: the way to the cellar stays open
                foreach (var g in CityPlan.Solids)
                {
                    if (g.kind != CityPlan.Kind.Ground || Mathf.Abs(g.max.y - CityPlan.Kerb) > 0.02f) continue;
                    float gx0 = Mathf.Max(b.x0 + 0.3f, g.min.x), gx1 = Mathf.Min(b.x1 - 0.3f, g.max.x), gz0 = Mathf.Max(b.z0 + 0.3f, g.min.z), gz1 = Mathf.Min(b.z1 - 0.3f, g.max.z);
                    if (gx1 - gx0 > 0.05f && gz1 - gz0 > 0.05f) Sheet(FloorOf(d.block, 1), gx0, gz0, gx1, gz1, CityPlan.Kerb + 0.01f, true, 0.15f);
                }
                int floors = d.block[0] == 'C' ? 3 : 2;
                bool Free(float x, float z)
                {
                    foreach (var g in CityPlan.Solids) if (g.kind == CityPlan.Kind.Ground && Mathf.Abs(g.max.y - CityPlan.Kerb) < 0.02f && x > g.min.x && x < g.max.x && z > g.min.z && z < g.max.z) return true;
                    return false;
                }
                Litter(b.x0 + 0.5f, b.z0 + 0.5f, b.x1 - 0.5f, b.z1 - 0.5f, CityPlan.Kerb + 0.01f, rnd, Free);
                for (int k = 1; k < floors; k++)
                    foreach (var q in CityPlan.Solids) if (q.kind == CityPlan.Kind.Slab && q.name.Length > 4 && string.CompareOrdinal(q.name, 2, d.block, 0, 2) == 0 && q.name.Contains("_F" + k + "_Slab") && q.Size.x > 1.5f && q.Size.z > 1.5f)
                        Litter(Mathf.Max(q.min.x, b.x0 + 0.5f), Mathf.Max(q.min.z, b.z0 + 0.5f), Mathf.Min(q.max.x, b.x1 - 0.5f), Mathf.Min(q.max.z, b.z1 - 0.5f), q.max.y + 0.008f, rnd, (x, z) => true);
                for (int k = 1; k <= floors; k++)
                {
                    float y = k == 1 ? 4.7f : k == 2 ? 8.3f : 11.9f;
                    // beams under the ceiling, pipes, dead tubes on chains
                    for (float x = b.x0 + 3f; x < b.x1 - 2f; x += 3.1f) s.Box(k == 1 ? Concrete : Plaster, x - 0.12f, y - 0.22f, b.z0 + 0.4f, x + 0.12f, y, b.z1 - 0.4f, 57);
                    float pz = b.z0 + R(2f, 5f);
                    s.Bar(MetalRust, new Vector3(b.x0 + 0.4f, y - 0.34f, pz), new Vector3(b.x1 - 0.4f, y - 0.34f, pz), 0.11f, 57);
                    s.Bar(MetalDark, new Vector3(b.x0 + 0.4f, y - 0.3f, pz + 0.22f), new Vector3(b.x1 - 0.4f, y - 0.3f, pz + 0.22f), 0.05f, 57);
                    for (int q = 0; q < 5; q++)
                    {
                        Vector3 p = new Vector3(R(b.x0 + 2f, b.x1 - 2f), y - R(0.45f, 0.8f), R(b.z0 + 2f, b.z1 - 2f));
                        var turn = Quaternion.Euler(0f, 90f * rnd.Next(2), rnd.Next(4) == 0 ? R(-35f, 35f) : R(-3f, 3f));
                        s.Box(CityMaterials.PaintWhite, p, new Vector3(1.25f, 0.07f, 0.2f), turn, 57);
                        for (int e = -1; e <= 1; e += 2) s.Bar(MetalDark, p + turn * new Vector3(e * 0.5f, 0.03f, 0f), new Vector3(p.x + (turn * Vector3.right).x * e * 0.5f, y, p.z + (turn * Vector3.right).z * e * 0.5f), 0.015f);
                    }
                }
            }
        }

        /// <summary>What lies about on a floor after months: flakes of plaster, bricks along the walls, paper, a mattress. Nothing higher than a boot except
        /// in the corners, for nothing of it stops a step.</summary>
        private static void Litter(float x0, float z0, float x1, float z1, float y, System.Random rnd, Func<float, float, bool> free)
        {
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            string Bit() => new[] { Plaster, Plaster, Rubble, Brick, Concrete, Wood }[rnd.Next(6)];
            float area = (x1 - x0) * (z1 - z0);
            for (int k = (int)(area * 1.1f); k > 0; k--)
            {
                // more of it along the walls
                float x = R(x0, x1), z = R(z0, z1);
                if (rnd.Next(3) > 0) { if (rnd.Next(2) == 0) x = rnd.Next(2) == 0 ? x0 + R(0f, 0.9f) : x1 - R(0f, 0.9f); else z = rnd.Next(2) == 0 ? z0 + R(0f, 0.9f) : z1 - R(0f, 0.9f); }
                if (!free(x, z)) continue;
                float q = R(0.05f, 0.26f);
                s.Box(Bit(), new Vector3(x, y + 0.02f, z), new Vector3(q, R(0.015f, 0.09f), q * R(0.5f, 1f)), Quaternion.Euler(R(-9f, 9f), R(0f, 360f), R(-9f, 9f)), 57);
            }
            for (int k = (int)(area * 0.35f); k > 0; k--)
            {
                float x = R(x0, x1), z = R(z0, z1);
                if (!free(x, z)) continue;
                var t = Quaternion.Euler(0f, R(0f, 360f), 0f); Vector3 p = new Vector3(x, y + 0.006f + 0.004f * (k % 5), z), a = t * new Vector3(0.105f, 0f, 0f), b = t * new Vector3(0f, 0f, 0.148f);
                s.Flat(CityMaterials.PaintWhite, p - a - b, p - a + b, p + a + b + Vector3.up * 0.02f, p + a - b, rnd.Next(3) == 0 ? 57 : 59);
            }
            foreach (var (cx, cz) in new[] { (x0, z0), (x1, z0), (x0, z1), (x1, z1) })
            {
                if (rnd.Next(3) == 0 || !free(cx, cz)) continue;
                for (int k = 0; k < 22; k++)
                {
                    float d = R(0f, 1f), a = R(0f, 1.57f), q = R(0.1f, 0.32f), x = cx + (cx == x0 ? 1f : -1f) * Mathf.Cos(a) * d, z = cz + (cz == z0 ? 1f : -1f) * Mathf.Sin(a) * d;
                    s.Box(Bit(), new Vector3(x, y + (1f - d) * R(0.05f, 0.38f), z), new Vector3(q, q * R(0.3f, 0.6f), q * R(0.5f, 1f)), Quaternion.Euler(R(-30f, 30f), R(0f, 360f), R(-30f, 30f)), 57);
                }
            }
            if (rnd.Next(3) > 0)
            {
                float x = R(x0 + 1.2f, x1 - 1.2f), z = R(z0 + 1.2f, z1 - 1.2f);
                if (free(x, z)) s.Box(CityMaterials.Cloth, new Vector3(x, y + 0.08f, z), new Vector3(0.95f, 0.16f, 1.9f), Quaternion.Euler(0f, R(0f, 360f), R(-2f, 2f)), 57);
            }
        }

        /// <summary>One piece of furniture against a wall, broken or emptied; at most 0.45 m deep, for nothing of it stops a step.</summary>
        private static void Furnish(in Face f, float width, float y, bool ground, System.Random rnd)
        {
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            var face = f;
            var turn = Quaternion.LookRotation(f.n);
            float w = Mathf.Min(width - 0.3f, R(0.8f, 1.5f)), x = R(0.15f, width - w - 0.15f), m = x + w * 0.5f;
            void Bin(string mat, float a, float b, float lo, float hi, float back, float front, int cell = 57) => Mould(face, mat, a, b, y + lo, y + hi, back, front, All(cell));
            switch (rnd.Next(ground ? 4 : 5))
            {
                case 0:     // a cupboard, one door open, one gone
                {
                    float h = R(1.7f, 2.05f), d = 0.42f; string mat = ground ? CityMaterials.Green : CityMaterials.Planks;
                    Bin(mat, x, x + 0.03f, 0f, h, 0.01f, d); Bin(mat, x + w - 0.03f, x + w, 0f, h, 0.01f, d); Bin(mat, x, x + w, h - 0.03f, h, 0.01f, d); Bin(MetalDark, x, x + w, 0f, h, 0.005f, 0.012f, 60);
                    for (float q = 0.08f; q < h - 0.2f; q += 0.46f) Bin(mat, x + 0.03f, x + w - 0.03f, q, q + 0.025f, 0.012f, d - 0.03f, 62);
                    s.Box(mat, f.P(x + w * 0.25f, y + h * 0.5f, d + 0.012f), new Vector3(w * 0.49f, h - 0.1f, 0.022f), turn * Quaternion.Euler(0f, 0f, R(-1.5f, 1.5f)), 57);
                    s.Box(mat, f.P(x + w * 0.62f, y + 0.05f, d + 0.35f), new Vector3(w * 0.49f, 0.022f, R(0.9f, 1.3f)), Quaternion.Euler(0f, R(0f, 360f), R(-2f, 2f)), 58);
                    break;
                }
                case 1:     // a chest of drawers, some pulled
                {
                    float h = R(0.8f, 1.1f), d = 0.4f; string mat = ground ? Tin : CityMaterials.Planks;
                    Bin(mat, x, x + w, 0f, h, 0.01f, d);
                    for (int k = 0; k < 3; k++) { float o = rnd.Next(3) == 0 ? 0.05f : 0.015f; Bin(mat, x + 0.04f, x + w - 0.04f, 0.06f + k * h * 0.31f, 0.04f + (k + 1) * h * 0.31f, d, d + o, 58); s.Box(MetalDark, f.P(m, y + 0.06f + (k + 0.5f) * h * 0.31f, d + o + 0.01f), new Vector3(0.16f, 0.02f, 0.02f), turn, 57); }
                    if (rnd.Next(2) == 0) s.Box(MetalDark, f.P(m, y + h + 0.2f, 0.22f), new Vector3(0.52f, 0.38f, 0.1f), turn * Quaternion.Euler(R(-20f, 0f), R(-25f, 25f), R(-8f, 8f)), 58);
                    break;
                }
                case 2:     // boards and a door leant against the wall
                    for (int k = 0; k < 4; k++) { float h = R(1.2f, 2.3f), lean = R(5f, 11f); s.Box(k == 0 ? CityMaterials.Green : CityMaterials.Planks, f.P(x + 0.15f + k * w * 0.24f, y + h * 0.5f, 0.05f + h * 0.5f * Mathf.Sin(lean * Mathf.Deg2Rad)), new Vector3(k == 0 ? 0.8f : R(0.12f, 0.24f), h, 0.03f), turn * Quaternion.Euler(-lean, 0f, R(-7f, 7f)), 57); }
                    break;
                case 3:     // crates and sacks
                    for (int k = 0; k < 4; k++) { float q = R(0.28f, 0.42f), h = R(0.22f, 0.34f); s.Box(k % 2 == 0 ? CityMaterials.Planks : CityMaterials.Cloth, f.P(x + 0.2f + (k % 3) * w * 0.3f, y + h * 0.5f + (k == 3 ? 0.3f : 0f), 0.23f), new Vector3(q * 1.2f, h, q), turn * Quaternion.Euler(0f, R(-12f, 12f), 0f), 57); }
                    break;
                default:    // a sofa without its cushions, against the wall
                    Bin(CityMaterials.ClothRed, x, x + w, 0.08f, 0.38f, 0.01f, 0.45f); Bin(CityMaterials.ClothRed, x, x + w, 0.38f, 0.82f, 0.01f, 0.16f); Bin(CityMaterials.ClothRed, x, x + 0.14f, 0.38f, 0.6f, 0.01f, 0.45f); Bin(CityMaterials.ClothRed, x + w - 0.14f, x + w, 0.38f, 0.6f, 0.01f, 0.45f);
                    s.Box(CityMaterials.Cloth, f.P(m, y + 0.44f, 0.3f), new Vector3(w * 0.4f, 0.12f, 0.3f), turn * Quaternion.Euler(R(-12f, 12f), R(-20f, 20f), R(-10f, 10f)), 57);
                    break;
            }
        }

        /// <summary>Plaster gone from a wall down to the brick, in ragged patches, and a cable that hangs out of it.</summary>
        private static void Scars(in Face f, float y, System.Random rnd)
        {
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            float cx = R(0.5f, f.width - 0.5f), cy = y + R(0.9f, 2.5f), high = R(0.3f, 0.95f), wide = R(0.18f, 0.6f), l = wide * R(0.1f, 0.5f), r = wide * R(0.1f, 0.5f);
            // both edges wander on their own from course to course, by half bricks, so no patch has a drawn outline
            for (float h = -high * 0.5f; h < high * 0.5f; h += 0.075f)
            {
                float room = Mathf.Sqrt(Mathf.Max(0.02f, 1f - Mathf.Pow(h / (high * 0.5f), 2f))) * wide;
                l = Mathf.Clamp(l + (rnd.Next(5) - 2) * 0.055f, 0.03f, room); r = Mathf.Clamp(r + (rnd.Next(5) - 2) * 0.055f, 0.03f, room);
                float a = Mathf.Max(0.03f, cx - l), b = Mathf.Min(f.width - 0.03f, cx + r);
                if (b > a) Front(f, Brick, a, cy + h, b, cy + h + 0.075f, 0.004f, All(rnd.Next(3) == 0 ? 62 : 57));
            }
            Vector3 p = f.P(cx, cy, 0.01f);
            for (int k = 0; k < 4; k++) { Vector3 q = p + f.n * R(0f, 0.05f) + Vector3.down * R(0.12f, 0.25f) + f.r * R(-0.08f, 0.08f); s.Bar(MetalDark, p, q, 0.014f); p = q; }
        }

        /// <summary>A rack against a wall, mostly emptied.</summary>
        private static void Shelf(in Face f, float x0, float x1, float y, System.Random rnd)
        {
            const float Deep = 0.32f;
            for (float x = x0; x <= x1 + 0.01f; x += (x1 - x0) / 2f) { Mould(f, MetalDark, x - 0.02f, x + 0.02f, y, y + 1.95f, Deep - 0.04f, Deep, All(57)); Mould(f, MetalDark, x - 0.02f, x + 0.02f, y, y + 1.95f, 0.01f, 0.05f, All(58)); }
            for (int k = 0; k < 5; k++)
            {
                float h = y + 0.15f + k * 0.44f;
                Mould(f, k % 2 == 0 ? Tin : CityMaterials.Planks, x0, x1, h, h + 0.025f, 0.01f, Deep, All(57));
                if (k < 4) for (float x = x0 + 0.05f; x < x1 - 0.2f;) { float w = 0.1f + 0.22f * (float)rnd.NextDouble(); if (rnd.Next(3) == 0) Mould(f, new[] { Wood, "PaintWhite", CityMaterials.Green, Brick, "Brownstone" }[rnd.Next(5)], x, x + w, h + 0.025f, h + 0.025f + 0.1f + 0.2f * (float)rnd.NextDouble(), 0.05f, Deep - 0.04f, All(rnd.Next(57, 60))); x += w + 0.03f; }
            }
        }

        // ------------------------------------------------------------------------------------------------ the main tower

        /// <summary>The tower over the lobby: bronze and glass between piers of stone, set back twice, burning for days; above 105 m it is three
        /// pieces of its own for the event.</summary>
        private static readonly Style Main = new Style { name = "main", curtain = true, wall = CityMaterials.Bronze, basis = Limestone, trim = Limestone, spandrel = MetalDark, bay = 1.6f, floor = 3.9f, modern = true, corner = 0f, cornice = 0.05f, burn = 1.6f, open = 0.8f, worn = 0.45f };
        private static readonly Style MainTorn = new Style { name = "torn", curtain = true, wall = CityMaterials.Bronze, basis = Limestone, trim = Limestone, spandrel = MetalDark, bay = 1.6f, floor = 3.9f, modern = true, corner = 0f, cornice = 0.05f, burn = 14f, open = 9f, worn = 0.6f };

        private static void MainTower(CityContext c)
        {
            var t = CityPlan.Block("T");
            var rnd = c.Rng("tower");
            void Part(string group, Transform home, Vector3 origin, float inset, float y0, float y1, int lod, Style st, float much)
            {
                s.Use(group, home, origin);
                s.Lean = TowerLean; s.LeanFrom = CityPlan.Floor3;
                float x0 = t.x0 + inset, x1 = t.x1 - inset, z0 = t.z0 + inset, z1 = t.z1 - inset;
                for (int side = 0; side < 4; side++)
                {
                    var f = Face.Of(x0, z0, x1, z1, side);
                    if (side == 2 || side == 3) { Wall(f, st, y0, y1, rnd, 2, much, 0.05f); continue; }
                    Wall(f, st, y0, y1, rnd, lod, much, 0.05f);
                    int piers = Mathf.RoundToInt(f.width / 4.8f);
                    float seg = Mathf.Max(6f, (y1 - y0) / 6f);
                    for (int i = 0; i <= piers; i++)
                    {
                        float w = i == 0 || i == piers ? 1.3f : 0.62f, x = Mathf.Clamp(i * f.width / piers, w * 0.5f, f.width - w * 0.5f);
                        for (float y = y0; y < y1 - 0.1f; y += seg) Mould(f, Limestone, x - w * 0.5f, x + w * 0.5f, y, Mathf.Min(y1, y + seg), -0.12f, 0.42f, new Dirt(rnd.Next(3) == 0 ? 24 + rnd.Next(8) : rnd.Next(8), x - 1.5f, y, 3f, seg), true, false);
                    }
                }
            }
            void Cap(float inset, float below, float y, float high)
            {
                float a = below;
                s.Flat(CityMaterials.Roof, new Vector3(t.x0 + a, y, t.z0 + a), new Vector3(t.x0 + a, y, t.z1 - a), new Vector3(t.x1 - a, y, t.z1 - a), new Vector3(t.x1 - a, y, t.z0 + a), 58);
                for (int side = 0; side < 4; side++) { var f = Face.Of(t.x0 + a, t.z0 + a, t.x1 - a, t.z1 - a, side); Mould(f, Limestone, 0f, f.width, y - 0.4f, y + high, -0.4f, 0.5f, All(57)); }
            }
            var home = c.Structures;
            // the lobby: stone round the columns, a torn front under the first floor, the glass fell long ago
            s.Use("T_Lobby", home);
            foreach (var b in CityPlan.Solids)
                if (b.kind == CityPlan.Kind.Column && b.name.StartsWith("N_T_")) s.Box(Limestone, b.min.x - 0.03f, b.min.y, b.min.z - 0.03f, b.max.x + 0.03f, b.max.y, b.max.z + 0.03f, 48 + rnd.Next(8));
            for (int side = 0; side < 4; side++)
            {
                var f = Face.Of(t.x0, t.z0, t.x1, t.z1, side);
                Mould(f, Limestone, -0.1f, f.width + 0.1f, 4.3f, 5.05f, -0.3f, 0.12f, All(57)); Mould(f, Limestone, -0.2f, f.width + 0.2f, 8.0f, 8.75f, -0.3f, 0.25f, All(57));
                for (float x = 1.6f; x < f.width - 0.5f; x += 1.6f)
                {
                    float h = 0.3f + 1.3f * (float)rnd.NextDouble();
                    if (rnd.Next(4) > 0) s.Bar(CityMaterials.Bronze, f.P(x, 4.3f, -0.05f), f.P(x + 0.3f * ((float)rnd.NextDouble() - 0.5f), 4.3f - h, 0.25f * (float)rnd.NextDouble()), 0.07f, 57);
                    if (rnd.Next(4) > 0) s.Bar(CityMaterials.Bronze, f.P(x, 8.0f, -0.05f), f.P(x + 0.3f * ((float)rnd.NextDouble() - 0.5f), 8.0f - h, 0.25f * (float)rnd.NextDouble()), 0.07f, 57);
                }
            }
            Part("T_Shaft", home, Vector3.zero, 0f, CityPlan.Floor3, 47.6f, 0, Main, 1f);
            Cap(0f, 0f, 47.6f, 0.9f);
            Part("T_Shaft", home, Vector3.zero, 1.4f, 47.6f, 94.4f, 1, Main, 1.2f);
            Part("T_Shaft", home, Vector3.zero, 1.4f, 94.4f, BreakY, 1, MainTorn, 1f);

            var middle = new Vector3((t.x0 + t.x1) * 0.5f, 0f, (t.z0 + t.z1) * 0.5f);
            Vector3 At(float y) => new Vector3(middle.x + TowerLean.x * (y - CityPlan.Floor3), y, middle.z + TowerLean.y * (y - CityPlan.Floor3));
            var top = CityContext.Child(home, "T_Top");
            top.localPosition = At(BreakY);
            var cuts = new[] { BreakY, 120.6f, 136.2f, TopY };
            for (int k = 0; k < 3; k++)
            {
                TowerTop[k] = CityContext.Child(top, "T_Top" + k);
                TowerTop[k].localPosition = At(cuts[k]) - At(BreakY);
                float inset = k == 2 ? 3.8f : 2.4f;
                Part("T_Top" + k, TowerTop[k], At(cuts[k]), inset, cuts[k], cuts[k + 1], 1, k == 0 ? MainTorn : Main, k == 0 ? 0.5f : 1.3f);
                // floors at both ends, for when the pieces lie in the street
                s.Flat(Concrete, new Vector3(t.x0 + inset, cuts[k], t.z1 - inset), new Vector3(t.x0 + inset, cuts[k], t.z0 + inset), new Vector3(t.x1 - inset, cuts[k], t.z0 + inset), new Vector3(t.x1 - inset, cuts[k], t.z1 - inset), 60);
                Cap(0f, inset, cuts[k + 1] - 0.05f, k == 2 ? 1.2f : 0.05f);
                if (k == 0) { s.Use("T_Shaft", home); s.Lean = TowerLean; s.LeanFrom = CityPlan.Floor3; Cap(0f, 1.4f, BreakY, 0.3f); s.Use("T_Top0", TowerTop[0], At(cuts[0])); s.Lean = TowerLean; s.LeanFrom = CityPlan.Floor3; }
                if (k < 2) continue;
                // the crown: fins that run past the roof, and the stump of a mast
                for (int side = 0; side < 4; side++)
                {
                    var f = Face.Of(t.x0 + inset, t.z0 + inset, t.x1 - inset, t.z1 - inset, side);
                    int n = Mathf.RoundToInt(f.width / 2.4f);
                    for (int i = 0; i <= n; i++) { float x = i * f.width / n, h = 2.5f + 4f * (1f - Mathf.Abs(i / (float)n - 0.5f) * 2f); Mould(f, Limestone, x - 0.2f, x + 0.2f, TopY, TopY + h, -0.5f, 0.45f, All(57)); s.Box(Limestone, f.P(x, TopY + h * 0.5f, -0.45f), new Vector3(0.4f, h, 0.1f), Quaternion.LookRotation(f.n), 58); }
                }
                s.Box(MetalDark, middle.x - 2.5f, TopY, middle.z - 2f, middle.x + 2.5f, TopY + 5f, middle.z + 2f, 57);
                s.Bar(MetalRust, new Vector3(middle.x, TopY + 5f, middle.z), new Vector3(middle.x + 0.4f, TopY + 16f, middle.z), 0.45f); s.Bar(MetalRust, new Vector3(middle.x + 0.4f, TopY + 16f, middle.z), new Vector3(middle.x + 3.2f, TopY + 19.5f, middle.z - 0.6f), 0.3f);
            }
        }

        // ------------------------------------------------------------------------------------------------ the frame, the deck, the station

        private static void SteelFrame(CityContext c)
        {
            var rnd = c.Rng("frame");
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            s.Use("K2_Frame", c.Structures);
            float[] xs = { 24.3f, 31.3f, 38.3f, 43.1f }, zs = { -46.7f, -40.7f, -34.7f, -30.7f };
            void I(Vector3 a, Vector3 b, float h)      // an I beam: two flanges and a web
            {
                Vector3 d = (b - a).normalized, side = Vector3.Cross(Vector3.up, d).normalized;
                if (Mathf.Abs(d.y) > 0.9f) { s.Bar(MetalRust, a, b, 0.42f, 57); return; }
                float l = (b - a).magnitude; Vector3 m = (a + b) * 0.5f; var turn = Quaternion.LookRotation(d);
                s.Box(MetalRust, m + Vector3.up * (h * 0.5f), new Vector3(0.26f, 0.03f, l), turn, 57); s.Box(MetalRust, m - Vector3.up * (h * 0.5f), new Vector3(0.26f, 0.03f, l), turn, 58);
                s.Box(MetalRust, m, new Vector3(0.03f, h, l), turn, 57);
            }
            const int Floors = 8;
            for (int i = 0; i < 4; i++) for (int j = 0; j < 4; j++) { int up = Floors - (i * 5 + j * 3) % 4; I(new Vector3(xs[i], 8.6f, zs[j]), new Vector3(xs[i], 8.6f + up * 3.9f + 0.9f, zs[j]), 0.4f); }
            for (int k = 0; k < Floors; k++)
            {
                float y = 8.4f + k * 3.9f;
                for (int i = 0; i < 4; i++) for (int j = 0; j < 4; j++)
                {
                    int up = Floors - (i * 5 + j * 3) % 4;
                    if (k > up) continue;
                    if (i < 3 && k <= Floors - ((i + 1) * 5 + j * 3) % 4 && (k > 0) && rnd.Next(14) > 0) I(new Vector3(xs[i], y, zs[j]), new Vector3(xs[i + 1], y, zs[j]), 0.42f);
                    if (j < 3 && k <= Floors - (i * 5 + (j + 1) * 3) % 4 && rnd.Next(14) > 0) I(new Vector3(xs[i], y, zs[j]), new Vector3(xs[i], y, zs[j + 1]), 0.42f);
                    if (i < 3 && j < 3 && k > 0 && k < 5 && rnd.Next(4) > 0) s.Box(k % 2 == 0 ? Concrete : Tin, xs[i], y + 0.22f, zs[j], xs[i + 1], y + 0.36f, zs[j + 1], 57);
                }
            }
            // planks and a hoist tower on the outside
            for (int k = 1; k < 7; k++) { float y = 8.4f + k * 3.9f; s.Bar(MetalDark, new Vector3(23.4f, y - 3.9f, -44f), new Vector3(23.4f, y, -42f), 0.06f); s.Bar(MetalDark, new Vector3(23.4f, y - 3.9f, -42f), new Vector3(23.4f, y, -44f), 0.06f); s.Bar(MetalDark, new Vector3(23.4f, y, -44f), new Vector3(23.4f, y, -42f), 0.07f); }
            foreach (float z in new[] { -44f, -42f }) s.Bar(MetalDark, new Vector3(23.4f, 0.15f, z), new Vector3(23.4f, 32f, z), 0.12f);

            // the elevated road stands on green steel, as the old railways over these streets did
            s.Use("Deck", c.Structures);
            foreach (int q in new[] { -1, 1 })
            {
                float x0 = q < 0 ? -44f : 15f, x1 = q < 0 ? -15f : 44f;
                foreach (float z in new[] { -2.75f, -1f, 1f, 2.75f })
                {
                    bool edge = Mathf.Abs(z) > 2f; float h = edge ? 1.0f : 0.6f;
                    s.Box(CityMaterials.Green, x0, 4.55f - h, z - 0.02f, x1, 4.55f, z + 0.02f, 57); s.Box(CityMaterials.Green, x0, 4.55f - h - 0.04f, z - 0.17f, x1, 4.55f - h, z + 0.17f, 58);
                    if (edge) for (float x = x0 + 0.6f; x < x1; x += 1.4f) s.Box(CityMaterials.Green, x - 0.03f, 4.55f - h, z - 0.14f, x + 0.03f, 4.55f, z + 0.14f, 57);
                }
                for (float x = x0 + 1.5f; x < x1; x += 4.2f) { s.Box(CityMaterials.Green, x - 0.02f, 3.95f, -2.75f, x + 0.02f, 4.5f, 2.75f, 57); s.Box(CityMaterials.Green, x - 0.12f, 3.9f, -2.75f, x + 0.12f, 3.95f, 2.75f, 58); }
                foreach (var b in CityPlan.Solids) if (b.kind == CityPlan.Kind.Pier && b.Centre.x > x0 && b.Centre.x < x1) s.Box(Concrete, b.min.x - 0.15f, 3.35f, -2.9f, b.max.x + 0.15f, 3.62f, 2.9f, 57);
                // where the middle came down: iron, and slabs that hang
                float e = q < 0 ? -15f : 15f;
                for (float z = -2.8f; z < 2.8f; z += 0.35f) { float l = R(0.4f, 1.5f); Vector3 a = new Vector3(e, R(4.65f, 4.9f), z), m = a + new Vector3(-q * l * 0.7f, -l * 0.25f, R(-0.1f, 0.1f)); s.Bar(MetalRust, a, m, 0.035f); s.Bar(MetalRust, m, m + new Vector3(-q * l * 0.3f, -l * 0.8f, R(-0.2f, 0.2f)), 0.035f); }
                // each slab broke along its bars: a few unequal lumps that still hang on them, no clean block
                for (int k = 0; k < 3; k++)
                {
                    var tilt = Quaternion.Euler(R(-10f, 10f), R(-12f, 12f), q * R(48f, 74f)); Vector3 at = new Vector3(e - q * R(0.2f, 0.6f), 4.0f - k * 0.2f, -2f + k * 2f);
                    for (int i = 0; i < 5; i++)
                    {
                        Vector3 p = new Vector3(R(-0.5f, 0.5f), R(-0.04f, 0.04f), (i - 2) * 0.34f + R(-0.08f, 0.08f));
                        s.Lump(Concrete, at + tilt * p, new Vector3(R(0.45f, 1.15f), R(0.2f, 0.32f), R(0.34f, 0.62f)), tilt * Quaternion.Euler(R(-7f, 7f), R(-16f, 16f), R(-7f, 7f)), rnd, 0.45f, 57 + i % 3);
                    }
                    for (int i = 0; i < 6; i++) { Vector3 a = at + tilt * new Vector3(R(-0.5f, 0.5f), 0f, -0.75f + i * 0.3f), b = a + tilt * new Vector3(q * R(0.3f, 0.8f), R(-0.1f, 0.15f), R(-0.1f, 0.1f)); s.Bar(MetalRust, a, b, 0.028f); s.Bar(MetalRust, b, b + new Vector3(R(-0.15f, 0.15f), -R(0.15f, 0.5f), R(-0.1f, 0.1f)), 0.028f); }
                }
                // asphalt on the deck
                for (float x = x0; x < x1 - 0.1f; x += 5.8f) s.Flat("Asphalt", new Vector3(x, 5.008f, -2.75f), new Vector3(x, 5.008f, 2.75f), new Vector3(Mathf.Min(x1, x + 5.8f), 5.008f, 2.75f), new Vector3(Mathf.Min(x1, x + 5.8f), 5.008f, -2.75f), rnd.Next(8));
            }

            s.Use("Station", c.Structures);
            for (float z = -28.5f; z < 29f; z += 3f) { s.Box(CityMaterials.Green, -13.4f, -1.38f, z - 0.02f, 13.4f, -1f, z + 0.02f, 57); s.Box(CityMaterials.Green, -13.4f, -1.42f, z - 0.12f, 13.4f, -1.38f, z + 0.12f, 58); }
            foreach (int q in new[] { -1, 1 })
            {
                float w = 13.49f * q, z0 = -30f, z1 = 30f;
                var f = q > 0 ? new Face(new Vector3(w, 0f, z1), Vector3.back, Vector3.left, 60f) : new Face(new Vector3(w, 0f, z0), Vector3.forward, Vector3.right, 60f);
                Front(f, CityMaterials.Green, 0f, -2.05f, 60f, -1.75f, 0.01f, All(57)); Front(f, BrickDark, 0f, -5f, 60f, -4.8f, 0.012f, All(58));
                for (int k = 0; k < 3; k++) s.Bar(k == 1 ? MetalRust : MetalDark, new Vector3(w - q * 0.12f, -1.55f - 0.0f + k * 0.11f, z0), new Vector3(w - q * 0.12f, -1.55f + k * 0.11f, z1), 0.05f + 0.02f * k, 57);
                // the yellow edge along the platforms
                s.Flat("PaintYellow", new Vector3(q * 7f - 0.3f, -4.992f, z0), new Vector3(q * 7f - 0.3f, -4.992f, z1), new Vector3(q * 7f + 0.3f, -4.992f, z1), new Vector3(q * 7f + 0.3f, -4.992f, z0), 57);
            }
        }
    }
}
