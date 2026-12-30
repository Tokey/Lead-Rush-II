using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.City
{
    /// <summary>
    /// What is in the rooms one can enter: where people lived and worked, and where a squad has lived since. Furniture that stands free is a solid of the
    /// plan (names with <c>Fx_</c>) and drawn here by its name; everything else keeps to the walls, no deeper than 0.45 m, or lies flat.
    /// </summary>
    public static partial class CityArchitecture
    {
        /// <summary>Solids whose own box is not drawn: this class draws the thing itself.</summary>
        internal static bool Draws(string name) => name.Contains("Fx_") || name.Contains("_Car_") || name.Contains("_Sub_Column_") || name.Contains("_Sub_TrackBed");

        /// <summary>Battery lamps: place, strength by day (candela), reach. <see cref="CityDressing"/> hangs the lights.</summary>
        internal static readonly List<(Vector3 at, float candela, float range, Color colour)> RoomLamps = new List<(Vector3, float, float, Color)>();
        /// <summary>Middles of the windows that were boarded up: no picture hangs there.</summary>
        private static readonly List<Vector3> Boarded = new List<Vector3>();
        private static readonly Color Bulb = new Color(1f, 0.66f, 0.36f);

        private static string Lining(string block, int floor) => floor == 1 ? Plaster
            : block == "C1" ? floor == 2 ? CityMaterials.Paper : CityMaterials.PaperGreen : block == "C2" ? floor == 2 ? CityMaterials.PaperBlue : CityMaterials.Paper
            : block[0] == 'K' ? CityMaterials.PlasterGreen : Plaster;
        private static string LiningOf(string wall) => wall.Length < 7 ? Plaster : Lining(wall.Substring(2, 2), wall.Contains("_F2_") ? 2 : wall.Contains("_F3_") ? 3 : 1);
        private static string FloorOf(string block, int floor) => block == "T" ? Tile : block == "K2" ? null
            : floor == 1 ? block[0] == 'K' ? CityMaterials.Check : CityMaterials.Floor : block[0] == 'K' ? CityMaterials.Lino : block[0] == 'B' ? CityMaterials.Floor : Wood;

        private static float R(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);
        /// <summary>A box on a front, all six sides: x, y, depths (out positive).</summary>
        private static void Slat(in Face f, string mat, float x0, float x1, float y0, float y1, float d0, float d1, int cell = 57) =>
            s.Box(mat, f.P((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (d0 + d1) * 0.5f), new Vector3(x1 - x0, y1 - y0, Mathf.Abs(d1 - d0)), Quaternion.LookRotation(f.n), cell);

        // ------------------------------------------------------------------------------------------------ openings

        /// <summary>The room side of a window or an outer door: the reveal lined with painted boards, a casing round it on the wall, a board for a sill.
        /// <paramref name="f"/> is the outer front, the wall 0.4 m thick.</summary>
        private static void Reveal(in Face f, float x0, float x1, float y0, float y1, bool door, string paint, System.Random rnd)
        {
            const float In = -0.4f, T = 0.018f, W = 0.11f;
            Slat(f, paint, x0, x0 + T, y0, y1, -0.262f, In - 0.004f, 57); Slat(f, paint, x1 - T, x1, y0, y1, -0.262f, In - 0.004f, 57); Slat(f, paint, x0, x1, y1 - T, y1, -0.262f, In - 0.004f, 58);
            // outside of the frame: stone or plaster, never the cut brick
            Slat(f, Concrete, x0, x0 + 0.012f, y0, y1, -0.002f, -0.17f, 58); Slat(f, Concrete, x1 - 0.012f, x1, y0, y1, -0.002f, -0.17f, 58); Slat(f, Concrete, x0, x1, y1 - 0.012f, y1, -0.002f, -0.17f, 58);
            float foot = door ? y0 : y0 - 0.02f;
            foreach (int e in new[] { -1, 1 })
            {
                if (!door && rnd.Next(9) == 0) continue;           // torn off
                float a = e < 0 ? x0 - W : x1, b = a + W;
                Slat(f, paint, a, b, foot, y1 + W, In, In - 0.022f, 57); Slat(f, paint, e < 0 ? a : b - 0.03f, e < 0 ? a + 0.03f : b, foot, y1 + W, In - 0.022f, In - 0.036f, 57);
            }
            Slat(f, paint, x0, x1, y1, y1 + W, In, In - 0.022f, 57); Slat(f, paint, x0 - W - 0.03f, x1 + W + 0.03f, y1 + W, y1 + W + 0.035f, In, In - 0.06f, 58);
            if (door) return;
            Slat(f, paint, x0 - W - 0.03f, x1 + W + 0.03f, y0 - 0.032f, y0 + 0.004f, -0.255f, In - 0.075f, 57); Slat(f, paint, x0 - W, x1 + W, y0 - 0.14f, y0 - 0.032f, In, In - 0.02f, 57);
            Slat(f, Concrete, x0, x1, y0 - 0.002f, y0 + 0.004f, 0f, -0.17f, 58);
        }

        /// <summary>What is left of a pane in its frame: a ragged rim with a few long splinters, as thin as glass; only the broken edges catch light.</summary>
        private static void Splinters(in Face f, float x0, float x1, float y0, float y1, float d, System.Random rnd)
        {
            for (int side = 0; side < 4; side++)
            {
                bool level = side < 2;
                float len = level ? x1 - x0 : y1 - y0, at = 0f, was = 0f;
                var face = f;
                Vector3 P(float along, float into) => level ? face.P(x0 + along, side == 0 ? y0 + into : y1 - into, d) : face.P(side == 2 ? x0 + into : x1 - into, y0 + along, d);
                while (at < len - 0.01f)
                {
                    float step = Mathf.Min(len - at, R(rnd, 0.025f, 0.13f)), p = (float)rnd.NextDouble();
                    float next = p < 0.34f ? 0f : p < 0.88f ? R(rnd, 0.006f, 0.035f) : R(rnd, 0.05f, side == 0 ? 0.11f : 0.19f);
                    if (was > 0f || next > 0f)
                    {
                        Vector3 a = P(at, 0f), b = P(at, was), c = P(at + step, next), e = P(at + step, 0f);
                        if (side == 1 || side == 3) (a, b, c, e) = (e, c, b, a);
                        s.Quad(CityMaterials.Shard, a, b, c, e, f.n, f.r, Vector2.zero, Vector2.up * 0.1f, Vector2.one * 0.1f, Vector2.right * 0.1f, default, default, default, default);
                        if ((b - c).sqrMagnitude > 1e-6f) s.Bar(CityMaterials.GlassEdge, b, c, 0.0018f, 57);
                    }
                    was = next; at += step;
                }
            }
        }

        /// <summary>Broken glass on a floor: slivers that lie flat, each with one bright edge.</summary>
        private static void GlassOnFloor(Vector3 at, Vector3 along, Vector3 away, float wide, float deep, int count, System.Random rnd)
        {
            for (int k = 0; k < count; k++)
            {
                Vector3 p = at + along * R(rnd, -wide, wide) * 0.5f + away * (deep * (float)rnd.NextDouble() * (float)rnd.NextDouble()) + Vector3.up * (0.004f + 0.003f * (k % 4));
                var q = Quaternion.Euler(R(rnd, -5f, 5f), R(rnd, 0f, 360f), R(rnd, -5f, 5f));
                float l = R(rnd, 0.02f, 0.13f), w = l * R(rnd, 0.15f, 0.5f);
                Vector3 a = p + q * new Vector3(-w * 0.5f, 0f, -l * 0.5f), b = p + q * new Vector3(-w * R(rnd, 0f, 0.6f), 0f, l * 0.5f), c = p + q * new Vector3(w * 0.5f, 0f, -l * R(rnd, 0.1f, 0.5f));
                s.Triangle(CityMaterials.Shard, a, b, c, Vector3.up, q * Vector3.right, Vector2.zero, Vector2.up * 0.1f, Vector2.right * 0.1f);
                s.Bar(CityMaterials.GlassEdge, b, c, 0.0025f, 57);
            }
        }

        /// <summary>A panelled leaf, hinged at <paramref name="hinge"/>, swung <paramref name="yaw"/> (its width runs along the turned x axis).</summary>
        private static void Leaf(Vector3 hinge, float yaw, float wide, float high, string mat, System.Random rnd, float lean = 0f)
        {
            var q = Quaternion.Euler(0f, yaw, lean); const float T = 0.04f;
            void B(float x0, float x1, float y0, float y1, float t, int cell) => s.Box(mat, hinge + q * new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, 0f), new Vector3(x1 - x0, y1 - y0, t), q, cell);
            B(0f, wide, 0.01f, high, T * 0.45f, 58);
            B(0f, 0.11f, 0.01f, high, T, 57); B(wide - 0.11f, wide, 0.01f, high, T, 57); B(0.11f, wide - 0.11f, 0.01f, 0.24f, T, 57); B(0.11f, wide - 0.11f, high - 0.12f, high, T, 57); B(0.11f, wide - 0.11f, high * 0.42f, high * 0.42f + 0.16f, T, 57);
            if (wide > 0.7f) { B(wide * 0.5f - 0.05f, wide * 0.5f + 0.05f, 0.24f, high * 0.42f, T, 57); B(wide * 0.5f - 0.05f, wide * 0.5f + 0.05f, high * 0.42f + 0.16f, high - 0.12f, T, 57); }
            foreach (int e in new[] { -1, 1 }) s.Blob(CityMaterials.Rail, hinge + q * new Vector3(wide - 0.055f, high * 0.46f, e * 0.055f), Vector3.one * 0.05f, q, 1f, 8, 5);
        }

        /// <summary>The leaves of an inner door, thrown open against the wall, and the lining of its reveal.</summary>
        private static void OpenDoor(in CityPlan.Opening o, System.Random rnd)
        {
            bool alongZ = o.side == 'E' || o.side == 'W';
            Vector3 n = alongZ ? Vector3.right : Vector3.forward, r = Vector3.Cross(Vector3.up, -n), foot = o.at; float w = o.width * 0.5f, h = o.head;
            string paint = o.floor == 1 ? CityMaterials.Trim : Wood;
            foreach (int e in new[] { -1, 1 }) { Vector3 c = foot + r * (e * (w - 0.01f)) + Vector3.up * (h * 0.5f); s.Box(paint, c, alongZ ? new Vector3(0.31f, h, 0.02f) : new Vector3(0.02f, h, 0.31f), Quaternion.identity, 57); }
            s.Box(paint, foot + Vector3.up * (h - 0.01f), alongZ ? new Vector3(0.31f, 0.02f, o.width) : new Vector3(o.width, 0.02f, 0.31f), Quaternion.identity, 58);
            int side = rnd.Next(2) == 0 ? 1 : -1;
            foreach (int e in new[] { -1, 1 })
            {
                if (rnd.Next(4) == 0) continue;
                Vector3 hinge = foot + r * (e * (w + 0.01f)) + n * (side * 0.2f), dir = (r * e + n * (side * 0.07f)).normalized, m = hinge + dir * (w * 0.5f);
                if (Taken(m - new Vector3(0.06f, -0.3f, 0.06f) - Abs(dir) * (w * 0.5f), m + new Vector3(0.06f, 1.9f, 0.06f) + Abs(dir) * (w * 0.5f))) continue;
                Leaf(hinge, Mathf.Atan2(-dir.z, dir.x) * Mathf.Rad2Deg, w - 0.03f, h - 0.03f, o.floor == 1 ? CityMaterials.Green : Wood, rnd, rnd.Next(3) == 0 ? -1.5f : 0f);
            }
        }
        private static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        /// <summary>Is there something of the plan in this box: walls, free furniture, sheet panels, stairs, an opening?</summary>
        private static bool Taken(Vector3 lo, Vector3 hi, bool openings = false)
        {
            foreach (var list in new[] { CityPlan.Solids, CityPlan.Sheets })
                foreach (var b in list) if (b.min.x < hi.x && b.max.x > lo.x && b.min.y < hi.y && b.max.y > lo.y && b.min.z < hi.z && b.max.z > lo.z) return true;
            foreach (var t in CityPlan.Stairs)
            {
                Vector3 a = Vector3.Min(t.foot, t.head), b = Vector3.Max(t.foot, t.head); float w = t.width * 0.5f + 0.05f;
                if (Mathf.Abs(t.foot.x - t.head.x) < 0.01f) { a.x -= w; b.x += w; a.z -= 0.5f; b.z += 0.5f; } else { a.z -= w; b.z += w; a.x -= 0.5f; b.x += 0.5f; }
                if (a.x < hi.x && b.x > lo.x && a.y - 0.1f < hi.y && b.y + 1.9f > lo.y && a.z < hi.z && b.z > lo.z) return true;
            }
            if (openings) foreach (var o in CityPlan.Openings)
            {
                Vector3 a = o.at + new Vector3(-0.6f, o.sill, -0.6f), b = o.at + new Vector3(0.6f, o.head, 0.6f); if (o.side == 'N' || o.side == 'S') { a.x -= o.width * 0.5f - 0.5f; b.x += o.width * 0.5f - 0.5f; } else { a.z -= o.width * 0.5f - 0.5f; b.z += o.width * 0.5f - 0.5f; }
                if (a.x < hi.x && b.x > lo.x && a.y < hi.y && b.y > lo.y && a.z < hi.z && b.z > lo.z) return true;
            }
            return false;
        }
        /// <summary>Room for a thing against a wall?</summary>
        private static bool Fits(in Face f, float x0, float x1, float y0, float y1, float deep)
        {
            Vector3 a = f.P(x0 + 0.02f, y0 + 0.03f, 0.03f), b = f.P(x1 - 0.02f, y1, deep + 0.03f);
            return !Taken(Vector3.Min(a, b), Vector3.Max(a, b), true);
        }

        // ------------------------------------------------------------------------------------------------ things

        private static readonly string[] Small = { "food", "can", "bottle", "food", "can", "carton", "food" };

        /// <summary>A model on a front, its back to the wall.</summary>
        private static void Stand(in Face f, string model, float x, float y, float deep, float yaw = 0f, float scale = 1f, float flat = 1f)
        {
            var m = CityModels.Get(model); if (m == null) return;
            s.Model(model, f.P(x, y, deep + m.size.z * scale * flat * 0.5f), Quaternion.LookRotation(f.n) * Quaternion.Euler(0f, yaw, 0f), new Vector3(scale, scale, scale * flat));
        }

        /// <summary>Goods on a board: what the looters left.</summary>
        private static void Goods(in Face f, float x0, float x1, float y, float deep, float high, float much, System.Random rnd)
        {
            for (float x = x0 + 0.06f; x < x1 - 0.12f;)
            {
                float w = 0.14f;
                if (rnd.NextDouble() < much)
                {
                    string what = Small[rnd.Next(Small.Length)]; var m = CityModels.Get(what); if (m == null) return;
                    float k = what == "carton" ? Mathf.Min(0.72f, (high - 0.02f) / m.size.y) : Mathf.Min(1f, (high - 0.02f) / m.size.y), yaw = what == "carton" ? 90f + R(rnd, -9f, 9f) : R(rnd, -16f, 16f); w = (what == "carton" ? m.size.z : m.size.x) * k;
                    if (x + w < x1 - 0.02f) s.Model(what, f.P(x + w * 0.5f, y, deep), Quaternion.LookRotation(f.n) * (rnd.Next(7) == 0 && what != "carton" ? Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(0f, 0f, 0f) : Quaternion.Euler(0f, yaw, 0f)), Vector3.one * k);
                }
                x += w + R(rnd, 0.02f, 0.2f);
            }
        }

        /// <summary>Furniture against a wall, as the room was used: shop and store, workshop, flat, office.</summary>
        private static bool Along(in Face f, float width, float y, string block, int floor, System.Random rnd)
        {
            bool shop = floor == 1, flat = block[0] == 'C' && !shop; int kind = rnd.Next(shop ? 4 : 5);
            float w = shop ? kind == 0 ? 0.92f : kind == 1 ? 1f : 1.3f : new[] { 0.66f, 0.96f, 1f, 1.1f, 0.95f }[kind];
            if (width < w + 0.16f) { if (width < 0.86f) return false; kind = 0; shop = false; w = 0.66f; }
            float x0 = R(rnd, 0.08f, width - w - 0.08f), x = x0 + w * 0.5f, high = shop && kind == 0 ? 1.95f : 1.7f;
            if (!Fits(f, x0, x0 + w, y, y + high, 0.46f)) return false;
            var q = Quaternion.LookRotation(f.n);
            if (shop)
            {
                switch (kind)
                {
                    case 0: Stand(f, "rack", x, y, 0.01f, 0f, 1f, 0.72f); foreach (float h in new[] { 0.43f, 0.92f, 1.41f }) Goods(f, x0 + 0.04f, x0 + w - 0.04f, y + h, 0.22f, 0.44f, 0.55f, rnd); break;
                    case 1: Stand(f, "shelf", x, y, 0.01f); foreach (float h in new[] { 0.14f, 0.38f, 0.66f, 0.94f, 1.22f, 1.51f }) Goods(f, x0 + 0.05f, x0 + w - 0.05f, y + h, 0.14f, 0.25f, 0.42f, rnd); break;
                    case 2: Stand(f, "carton", x0 + 0.3f, y, 0.02f, 90f, 0.95f); Stand(f, "carton", x0 + 0.85f, y, 0.02f, 82f, 0.85f); Stand(f, "carton", x0 + 0.45f, y + 0.32f, 0.03f, 97f, 0.8f); s.Model("trash", f.P(x0 + 1.25f, y, 0.26f), q * Quaternion.Euler(0f, R(rnd, 0f, 360f), 0f), Vector3.one * 0.72f); break;
                    default:    // boards and a leaf leant against the wall
                        for (int k = 0; k < 4; k++) { float h = R(rnd, 1.2f, 2.3f), lean = R(rnd, 6f, 11f); s.Box(CityMaterials.Planks, f.P(x0 + 0.1f + k * 0.17f, y + h * 0.5f, 0.05f + h * 0.5f * Mathf.Sin(lean * Mathf.Deg2Rad)), new Vector3(R(rnd, 0.12f, 0.2f), h, 0.03f), q * Quaternion.Euler(-lean, 0f, R(rnd, -4f, 4f)), 57); }
                        Leaf(f.P(x0 + 0.72f, y, 0.28f), q.eulerAngles.y + 4f, 0.55f, 2.0f, CityMaterials.Green, rnd);
                        break;
                }
                return true;
            }
            switch (kind)
            {
                case 0: Stand(f, "dresser", x, y, -0.02f); Goods(f, x0 + 0.08f, x0 + w - 0.08f, y + 0.77f, 0.24f, 0.22f, 0.5f, rnd); Goods(f, x0 + 0.08f, x0 + w - 0.08f, y + 1.25f, 0.13f, 0.14f, 0.35f, rnd); break;
                case 1: Stand(f, "cupboard", x, y, -0.03f); if (flat && rnd.Next(2) == 0) Stand(f, "tv", x - 0.1f, y + 0.95f, 0.02f, R(rnd, -14f, 14f)); else Goods(f, x0 + 0.05f, x0 + w - 0.05f, y + 0.95f, 0.22f, 0.4f, 0.4f, rnd); break;
                case 2: Stand(f, "shelf", x, y, 0.01f); foreach (float h in new[] { 0.14f, 0.38f, 0.66f, 0.94f, 1.22f, 1.51f }) Books(f, x0 + 0.06f, x0 + w - 0.06f, y + h, 0.24f, rnd); break;
                case 3: Stand(f, "suitcase", x0 + 0.3f, y, 0.03f, 4f); Stand(f, "suitcase", x0 + 0.42f, y, 0.23f, -7f, 0.9f); Stand(f, "carton", x0 + 0.9f, y, 0.02f, 84f, 0.8f); break;
                default: Stand(f, "chair", x0 + 0.26f, y, 0.02f, R(rnd, -20f, 20f)); if (rnd.Next(2) == 0) Stand(f, "stool", x0 + 0.72f, y, 0f, 30f, 0.9f); else Stand(f, "trash", x0 + 0.7f, y, 0.01f, 40f, 0.7f); break;
            }
            return true;
        }

        private static void Books(in Face f, float x0, float x1, float y, float high, System.Random rnd)
        {
            string[] cover = { CityMaterials.Enamel, CityMaterials.Green, CityMaterials.Planks, Brownstone, CityMaterials.Bronze, CityMaterials.Trim };
            var q = Quaternion.LookRotation(f.n); float x = x0 + (rnd.Next(3) == 0 ? R(rnd, 0.1f, 0.4f) : 0f);
            while (x < x1 - 0.06f)
            {
                if (rnd.Next(9) == 0) { x += R(rnd, 0.08f, 0.35f); continue; }
                float w = R(rnd, 0.018f, 0.05f), h = Mathf.Min(high - 0.02f, R(rnd, 0.15f, 0.23f)), lean = rnd.Next(6) == 0 ? -14f : 0f; string m = cover[rnd.Next(cover.Length)];
                s.Box(m, f.P(x + w * 0.5f, y + h * 0.5f, 0.13f), new Vector3(w, h, 0.15f), q * Quaternion.Euler(0f, 0f, lean), 56 + rnd.Next(4)); x += w + (lean != 0f ? 0.05f : 0.001f);
            }
        }

        /// <summary>A carpet: a worn field, a border, fringes; it lies crooked.</summary>
        private static void Rug(Vector3 at, float yaw, float w, float l, string field, string border)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            void F(string m, float hw, float hl, float y) => s.Flat(m, at + q * new Vector3(-hw, y, -hl), at + q * new Vector3(-hw, y, hl), at + q * new Vector3(hw, y, hl), at + q * new Vector3(hw, y, -hl), 50);
            F(CityMaterials.Cloth, w * 0.5f, l * 0.5f + 0.05f, 0.005f); F(border, w * 0.5f, l * 0.5f, 0.008f); F(CityMaterials.Cloth, w * 0.5f - 0.16f, l * 0.5f - 0.16f, 0.010f); F(field, w * 0.5f - 0.20f, l * 0.5f - 0.20f, 0.012f); F(border, w * 0.5f - 0.62f, l * 0.5f - 0.75f, 0.014f); F(field, w * 0.5f - 0.68f, l * 0.5f - 0.81f, 0.016f);
        }

        /// <summary>A board: <paramref name="size"/> is length (x), thickness, width; the grain runs along it.</summary>
        private static void Board(string mat, Vector3 at, Vector3 size, Quaternion turn, int cell = 57) => s.Box(mat, at, new Vector3(size.z, size.y, size.x), turn * Quaternion.Euler(0f, 90f, 0f), cell);

        /// <summary>A sleeping bag on its mat, opened, with a rolled jacket for a pillow.</summary>
        private static void Bedroll(Vector3 at, float yaw, string cloth, System.Random rnd)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            s.Box(CityMaterials.Olive, at + Vector3.up * 0.008f, new Vector3(0.66f, 0.016f, 1.95f), q, 58);
            for (int k = 0; k < 7; k++) s.Blob(cloth, at + q * new Vector3(R(rnd, -0.02f, 0.02f), 0.055f, -0.72f + k * 0.21f), new Vector3(0.6f - (k == 0 ? 0.14f : 0f), 0.11f + 0.02f * (k % 2), 0.27f), q * Quaternion.Euler(0f, R(rnd, -5f, 5f), 0f), 0.62f, 10, 4);
            s.Blob(cloth, at + q * new Vector3(0.12f, 0.09f, 0.62f), new Vector3(0.42f, 0.09f, 0.34f), q * Quaternion.Euler(3f, 24f, 7f), 0.7f, 10, 4);
            s.Blob(CityMaterials.Cloth, at + q * new Vector3(-0.03f, 0.08f, 0.83f), new Vector3(0.4f, 0.13f, 0.24f), q * Quaternion.Euler(0f, R(rnd, -14f, 14f), 0f), 0.6f, 10, 5);
        }

        private static void Cot(Vector3 at, float yaw, string cloth, System.Random rnd)      // a folding bed 1.9 x 0.72 along z, 0.42 high
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            foreach (int e in new[] { -1, 1 }) s.Tube(MetalDark, at + q * new Vector3(e * 0.33f, 0.40f, -0.95f), at + q * new Vector3(e * 0.33f, 0.40f, 0.95f), 0.016f, 6);
            foreach (float z in new[] { -0.8f, 0f, 0.8f }) { s.Tube(MetalDark, at + q * new Vector3(-0.33f, 0.40f, z), at + q * new Vector3(0.30f, 0.0f, z), 0.013f, 5); s.Tube(MetalDark, at + q * new Vector3(0.33f, 0.40f, z), at + q * new Vector3(-0.30f, 0.0f, z), 0.013f, 5); }
            s.Box(CityMaterials.Olive, at + Vector3.up * 0.385f, new Vector3(0.64f, 0.012f, 1.9f), q, 57);
            s.Blob(cloth, at + q * new Vector3(0.02f, 0.43f, -0.28f), new Vector3(0.70f, 0.10f, 1.25f), q * Quaternion.Euler(0f, R(rnd, -4f, 4f), 0f), 0.4f, 14, 5);
            s.Blob(cloth, at + q * new Vector3(0.33f, 0.31f, -0.3f), new Vector3(0.05f, 0.32f, R(rnd, 0.6f, 1.1f)), q, 0.4f, 10, 5);
            s.Blob(CityMaterials.PaintWhite, at + q * new Vector3(0f, 0.45f, 0.72f), new Vector3(0.46f, 0.13f, 0.32f), q * Quaternion.Euler(0f, R(rnd, -12f, 12f), 0f), 0.6f, 10, 5);
        }

        private static void Sandbag(Vector3 at, float yaw, System.Random rnd) => s.Blob(rnd.Next(4) == 0 ? CityMaterials.Cloth : CityMaterials.Olive, at, new Vector3(0.52f + R(rnd, -0.04f, 0.04f), 0.17f, 0.30f), Quaternion.Euler(R(rnd, -3f, 3f), yaw + R(rnd, -7f, 7f), R(rnd, -4f, 4f)), 0.48f, 10, 5);

        /// <summary>A battery lamp with a warm globe under a wire guard; it lights the room (<see cref="RoomLamps"/>).</summary>
        private static void Lamp(Vector3 foot, float candela = 5200f, float range = 7f, bool hang = false)
        {
            Vector3 g = foot + Vector3.up * 0.15f;
            s.Tube(CityMaterials.Olive, foot, foot + Vector3.up * 0.07f, 0.065f, 8, 57, true); s.Tube(MetalDark, foot + Vector3.up * 0.225f, foot + Vector3.up * 0.25f, 0.06f, 8, 57, true);
            s.Tube("LampWarm", foot + Vector3.up * 0.075f, foot + Vector3.up * 0.22f, 0.034f, 8, 57, true);
            for (int k = 0; k < 4; k++) { float a = k * 1.571f + 0.4f; Vector3 o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.058f; s.Tube(MetalDark, foot + o + Vector3.up * 0.07f, foot + o + Vector3.up * 0.23f, 0.0035f, 4); }
            if (hang) s.Tube(MetalDark, foot + Vector3.up * 0.25f, foot + Vector3.up * 0.75f, 0.004f, 4);
            else for (int k = 0; k < 6; k++) { float a = k / 6f * Mathf.PI, b = (k + 1) / 6f * Mathf.PI; s.Tube(MetalDark, foot + new Vector3(Mathf.Cos(a) * 0.06f, 0.25f + Mathf.Sin(a) * 0.07f, 0f), foot + new Vector3(Mathf.Cos(b) * 0.06f, 0.25f + Mathf.Sin(b) * 0.07f, 0f), 0.004f, 4); }
            RoomLamps.Add((g + Vector3.up * (hang ? -0.3f : 0.55f), candela, range, Bulb));
        }

        /// <summary>What a squad leaves round the place where it sleeps.</summary>
        private static void Kit(Vector3 at, float yaw, System.Random rnd)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            s.Model("ammo", at + q * new Vector3(0f, 0f, 0f), q * Quaternion.Euler(0f, 12f, 0f), Vector3.one); s.Model("ammo", at + q * new Vector3(0.14f, 0f, 0.03f), q * Quaternion.Euler(0f, -5f, 0f), Vector3.one); s.Model("ammo", at + q * new Vector3(0.05f, 0.182f, 0.02f), q * Quaternion.Euler(0f, 78f, 0f), Vector3.one);
            s.Model("jerrycan", at + q * new Vector3(-0.42f, 0f, -0.02f), q * Quaternion.Euler(0f, R(rnd, -20f, 20f), 0f), Vector3.one * 0.95f); s.Model("food", at + q * new Vector3(0.5f, 0f, 0.05f), q * Quaternion.Euler(0f, R(rnd, -30f, 30f), 0f), Vector3.one * 0.9f);
            for (int k = 0; k < 5; k++) s.Model("can", at + q * new Vector3(R(rnd, -0.5f, 0.8f), 0.055f, R(rnd, 0.1f, 0.5f)), Quaternion.Euler(90f, R(rnd, 0f, 360f), 0f), Vector3.one * R(rnd, 0.6f, 0.85f));
        }

        // ------------------------------------------------------------------------------------------------ the free furniture of the plan

        private static void FreeFurniture(CityContext c)
        {
            foreach (var b in CityPlan.Solids)
            {
                int cut = b.name.IndexOf("_Fx_", StringComparison.Ordinal);
                if (cut < 3) continue;            // "S_Fx_.." is the station's
                string block = b.name.Substring(2, cut - 2), what = b.name.Substring(cut + 4);
                bool turned = b.name[0] == 'N';
                var rnd = c.Rng(b.name);
                s.Use("Rooms_" + block, c.Structures);
                Quaternion q = Quaternion.Euler(0f, turned ? 180f : 0f, 0f);
                Vector3 o = new Vector3(b.Centre.x, b.min.y, b.Centre.z), z = b.Size;
                Vector3 P(float x, float y, float d) => o + q * new Vector3(x, y, d);
                void M(string m, float x, float y, float d, float yaw, float k = 1f) => s.Model(m, P(x, y, d), q * Quaternion.Euler(0f, yaw, 0f), Vector3.one * k);
                void B(string m, float x, float y, float d, float w, float h, float l, float yaw = 0f, float roll = 0f, int cell = 57) => s.Box(m, P(x, y + h * 0.5f, d), new Vector3(w, h, l), q * Quaternion.Euler(roll, yaw, 0f), cell);
                switch (what)
                {
                    case "Sofa":        // back to the wall in the west (K: in the east)
                        M("sofa", 0f, 0f, 0f, block[0] == 'K' ? -90f : 90f);
                        s.Blob(CityMaterials.Blanket, P(0.02f, 0.50f, -0.35f), new Vector3(0.62f, 0.12f, 0.75f), q * Quaternion.Euler(5f, 20f, 4f), 0.5f, 12, 5); s.Blob(CityMaterials.ClothRed, P(-0.12f, 0.56f, 0.55f), new Vector3(0.24f, 0.42f, 0.42f), q * Quaternion.Euler(0f, 12f, 24f), 0.55f, 10, 6);
                        break;
                    case "Bed":
                        M("bed", 0f, 0f, 0f, 90f); s.Blob(CityMaterials.Blanket, P(0.08f, 0.53f, -0.35f), new Vector3(0.78f, 0.13f, 1.0f), q * Quaternion.Euler(0f, 9f, -3f), 0.42f, 12, 5);
                        break;
                    case "Kitchen":
                    {
                        // stove, sink, cupboards in a row, doors to the east, tiles and a hood of cupboards on the wall behind
                        M("stove", 0f, 0f, -1.42f, 90f); M("cupboard", -0.04f, 0f, -0.62f, 90f); M("cupboard", -0.04f, 0f, 1.24f, 90f);
                        B(CityMaterials.Trim, 0f, 0f, 0.31f, 0.52f, 0.86f, 0.8f); B(CityMaterials.Trim, 0.262f, 0.08f, 0.12f, 0.016f, 0.7f, 0.36f, 3f); B(CityMaterials.Steel, 0.0f, 0.86f, 0.31f, 0.58f, 0.03f, 0.86f, 0f, 0f, 59); B(CityMaterials.Water, 0.02f, 0.885f, 0.31f, 0.36f, 0.008f, 0.42f);
                        s.Tube(CityMaterials.Rail, P(-0.24f, 0.9f, 0.31f), P(-0.24f, 1.12f, 0.31f), 0.012f, 6); s.Tube(CityMaterials.Rail, P(-0.24f, 1.12f, 0.31f), P(-0.05f, 1.07f, 0.31f), 0.011f, 6);
                        B(CityMaterials.WallTile, -0.32f, 0.9f, 0f, 0.012f, 0.62f, z.z, 0f, 0f, 48);
                        foreach (float d in new[] { -0.55f, 0.35f, 1.25f }) { B(CityMaterials.Trim, -0.17f, 1.55f, d, 0.3f, 0.72f, 0.86f, 0f, 0f, 58); B(CityMaterials.Trim, -0.012f, 1.57f, d - 0.215f, 0.018f, 0.68f, 0.41f, d > 0f && d < 1f ? 0f : 0f); if (d < 1f) B(CityMaterials.Trim, 0.13f, 1.57f, d + 0.40f, 0.018f, 0.68f, 0.41f, 62f); }
                        s.Model("food", P(0.02f, 0.95f, 1.1f), q * Quaternion.Euler(0f, 100f, 0f), Vector3.one); M("bottle", -0.1f, 0.95f, -0.8f, 40f); M("can", 0.1f, 0.95f, -0.5f, 0f); M("can", 0.05f, 0.95f, -0.36f, 0f, 0.8f);
                        break;
                    }
                    case "Table": case "TableB": case "MapTable":
                    {
                        bool z0 = z.z > z.x; float yaw = z0 ? 90f : 0f; var t = q * Quaternion.Euler(0f, yaw, 0f); M("table", 0f, 0f, 0f, yaw);
                        Vector3 T(float x, float y, float d) => o + t * new Vector3(x, y, d);
                        s.Model("chair", T(-0.45f, 0f, 0.36f), t * Quaternion.Euler(0f, 180f, 0f), Vector3.one); if (what != "MapTable") s.Model("chair", T(0.4f, 0f, 0.38f), t * Quaternion.Euler(0f, 172f, 0f), Vector3.one);
                        for (int k = 0; k < 4; k++) s.Flat(CityMaterials.PaintWhite, T(-0.5f + k * 0.2f, 0.775f + k * 0.001f, -0.2f), T(-0.52f + k * 0.2f, 0.775f + k * 0.001f, 0.12f), T(-0.29f + k * 0.2f, 0.776f + k * 0.001f, 0.14f), T(-0.27f + k * 0.2f, 0.776f + k * 0.001f, -0.18f), 57);
                        s.Model("food", T(0.5f, 0.77f, -0.1f), t * Quaternion.Euler(0f, 20f, 0f), Vector3.one * 0.9f); s.Model("can", T(-0.75f, 0.77f, 0.1f), t, Vector3.one * 0.7f);
                        if (what == "MapTable") { s.Model("tv", T(0.62f, 0.77f, -0.2f), t * Quaternion.Euler(0f, 14f, 0f), Vector3.one * 0.7f); s.Model("ammo", T(-0.8f, 0.77f, -0.2f), t, Vector3.one); }
                        if (what != "TableB") Lamp(T(0.12f, 0.77f, -0.28f));
                        break;
                    }
                    case "Desk": case "DeskA": case "DeskB": case "DeskC":
                        if (block == "K2" || block == "T")
                        {
                            // the lobby: a stone counter; the frame: boards on blocks and what the builders left
                            if (block == "T") { B(Limestone, 0f, 0f, 0f, z.x, 1.0f, z.z - 0.1f, 0f, 0f, 48); B(CityMaterials.Bronze, 0f, 1.0f, 0f, z.x + 0.06f, 0.05f, z.z); M("tv", 0.5f, 1.05f, 0.1f, 170f); M("carton", -0.7f, 1.05f, 0f, 20f, 0.7f); }
                            else { for (int k = -1; k <= 1; k++) for (int j = 0; j < 4; j++) B(Concrete, k * 1.1f, j * 0.24f, 0f, 0.4f, 0.22f, 0.6f, j * 5f, 0f, 58); for (int k = 0; k < 4; k++) B(CityMaterials.Planks, R(rnd, -0.06f, 0.06f), 0.97f, -0.3f + k * 0.2f, z.x, 0.04f, 0.19f); M("bottle", 0.4f, 1.01f, 0f, 30f); M("can", -0.3f, 1.01f, 0.1f, 0f); M("jerrycan", -0.9f, 1.01f, 0f, 20f, 0.8f); }
                            break;
                        }
                        {
                            float yaw = what == "DeskA" ? 180f : what != "Desk" ? 0f : block[0] == 'K' ? 90f : 180f; M("desk", 0f, 0f, 0f, yaw); var t = q * Quaternion.Euler(0f, yaw, 0f);
                            Vector3 T(float x, float y, float d) => o + t * new Vector3(x, y, d);
                            s.Model("tv", T(0.35f, 0.67f, -0.12f), t * Quaternion.Euler(0f, R(rnd, -20f, 20f), 0f), Vector3.one * 0.85f); s.Model("stool", T(0f, 0f, 0.22f), t, Vector3.one * 0.95f);
                            for (int k = 0; k < 6; k++) { var p = T(R(rnd, -0.7f, 0.1f), 0.672f + k * 0.001f, R(rnd, -0.25f, 0.25f)); var u = t * Quaternion.Euler(0f, R(rnd, -40f, 40f), 0f); s.Flat(CityMaterials.PaintWhite, p + u * new Vector3(-0.1f, 0f, -0.14f), p + u * new Vector3(-0.1f, 0f, 0.14f), p + u * new Vector3(0.1f, 0.002f, 0.14f), p + u * new Vector3(0.1f, 0.002f, -0.14f), 57); }
                        }
                        break;
                    case "Counter":
                    {
                        bool diner = block[0] == 'K'; int e = diner ? -1 : 1;       // the side of the guests
                        string body = diner ? CityMaterials.Enamel : CityMaterials.Planks;
                        B(body, 0f, 0.1f, 0f, z.x - 0.1f, 0.88f, z.z - 0.04f); B(MetalDark, 0f, 0f, 0f, z.x - 0.18f, 0.1f, z.z - 0.1f);
                        for (float d = -z.z * 0.5f + 0.35f; d < z.z * 0.5f - 0.2f; d += 0.6f) { B(diner ? CityMaterials.Steel : Wood, e * (z.x * 0.5f - 0.045f), 0.16f, d, 0.018f, 0.76f, 0.05f, 0f, 0f, 58); if (!diner) B(Wood, e * (z.x * 0.5f - 0.047f), 0.2f, d + 0.3f, 0.012f, 0.64f, 0.44f, 0f, 0f, 60); }
                        B(diner ? CityMaterials.Steel : Wood, 0f, 0.98f, 0f, z.x + 0.04f, 0.045f, z.z + 0.02f, 0f, 0f, 59);
                        M("register", 0f, 1.025f, -z.z * 0.28f, e * 90f); for (int k = 0; k < 4; k++) M(Small[rnd.Next(5)], R(rnd, -0.15f, 0.15f), 1.025f, k * 0.33f - 0.1f, R(rnd, 0f, 360f), 0.9f);
                        if (diner) foreach (float d in new[] { -0.95f, -0.2f, 0.6f }) M("stool", -0.5f, 0f, d, R(rnd, 0f, 90f), 1.02f);
                        break;
                    }
                    case "Gondola": case "GondolaB":
                        B(MetalDark, 0f, 0f, 0f, z.x - 0.04f, 0.13f, z.z); B(Tin, 0f, 0.13f, 0f, 0.03f, z.y - 0.13f, z.z, 0f, 0f, 58);
                        foreach (float d in new[] { -z.z * 0.5f + 0.02f, 0f, z.z * 0.5f - 0.02f }) B(CityMaterials.Trim, 0f, 0.1f, d, 0.06f, z.y - 0.1f, 0.04f);
                        foreach (int e in new[] { -1, 1 })
                        {
                            var f = new Face(P(0f, 0f, -e * z.z * 0.5f), q * new Vector3(0f, 0f, e), q * new Vector3(e, 0f, 0f), z.z); int n = 0;
                            foreach (float h in new[] { 0.13f, 0.5f, 0.86f, 1.2f })
                            {
                                bool fell = e > 0 && ++n == 3; float w = h < 0.2f ? 0.38f : 0.33f; var tilt = q * Quaternion.Euler(0f, 0f, fell ? -e * 22f : 0f);
                                s.Box(CityMaterials.Trim, P(e * w * 0.5f, h, 0f), new Vector3(w, 0.022f, z.z - 0.03f), tilt, 57); if (!fell) { B(CityMaterials.Enamel, e * w, h - 0.02f, 0f, 0.008f, 0.04f, z.z - 0.03f, 0f, 0f, 58); Goods(f, 0.05f, z.z - 0.05f, o.y + h + 0.011f, 0.18f, 0.32f, h < 0.6f ? 0.6f : 0.4f, rnd); }
                            }
                        }
                        break;
                    case "Workbench":
                    {
                        bool x = z.x > z.z; float l = x ? z.x : z.z, w = x ? z.z : z.x; var t = q * Quaternion.Euler(0f, x ? 0f : 90f, 0f); Vector3 T(float a, float y, float d) => o + t * new Vector3(a, y, d);
                        for (int k = 0; k < 4; k++) Board(CityMaterials.Planks, T(0f, 0.825f, (k - 1.5f) * w * 0.25f), new Vector3(l, 0.05f, w * 0.25f - 0.004f), t, 57 + k % 3);
                        foreach (float a in new[] { -l * 0.5f + 0.08f, l * 0.5f - 0.08f }) foreach (int e in new[] { -1, 1 }) s.Box(Wood, T(a, 0.4f, e * (w * 0.5f - 0.05f)), new Vector3(0.08f, 0.8f, 0.08f), t, 57);
                        Board(CityMaterials.Planks, T(0f, 0.22f, 0f), new Vector3(l - 0.1f, 0.03f, w - 0.1f), t, 58); s.Model("carton", T(-0.5f, 0.235f, 0f), t * Quaternion.Euler(0f, 80f, 0f), Vector3.one * 0.85f); s.Model("jerrycan", T(0.35f, 0.235f, 0f), t, Vector3.one * 0.95f);
                        s.Model("can", T(0.2f, 0.85f, -0.1f), t, Vector3.one); s.Model("can", T(0.34f, 0.85f, -0.14f), t, Vector3.one * 0.8f); s.Model("ammo", T(-0.4f, 0.85f, 0.05f), t * Quaternion.Euler(0f, 70f, 0f), Vector3.one); s.Box(MetalRust, T(l * 0.36f, 0.95f, 0.02f), new Vector3(0.2f, 0.2f, 0.14f), t, 57); s.Tube(MetalDark, T(l * 0.36f, 0.95f, 0.05f), T(l * 0.36f, 0.93f, w * 0.5f + 0.02f), 0.012f, 6);
                        Lamp(T(-0.05f, 0.85f, -0.12f), 5200f, 7.5f);
                        break;
                    }
                    case "LockersA": case "LockersB": case "LockersC":
                    {
                        bool x = z.x > z.z; float l = x ? z.x : z.z, w = (x ? z.z : z.x) - 0.02f; var t = q * Quaternion.Euler(0f, x ? 0f : 90f, 0f); int n = Mathf.RoundToInt(l / 0.4f); Vector3 T(float a, float y, float d) => o + t * new Vector3(a, y, d);
                        for (int k = 0; k < n; k++)
                        {
                            float a = -l * 0.5f + 0.2f + k * 0.4f, high = z.y; bool open = rnd.Next(4) == 0; string paint = k == 2 ? CityMaterials.Trim : CityMaterials.Olive2;
                            s.Box(paint, T(a, high * 0.5f + 0.04f, 0f), new Vector3(0.392f, high - 0.08f, w), t, 57 + k % 4); if (open) s.Box("MetalDark", T(a, high * 0.5f + 0.04f, w * 0.5f), new Vector3(0.34f, high - 0.16f, 0.006f), t, 60);
                            var dq = open ? t * Quaternion.Euler(0f, -R(rnd, 60f, 100f), 0f) : t; Vector3 hinge = T(a - 0.185f, high * 0.5f + 0.04f, w * 0.5f + 0.004f); s.Box(paint, hinge + dq * new Vector3(0.185f, 0f, 0.006f), new Vector3(0.366f, high - 0.12f, 0.014f), dq, 57 + k % 3);
                            for (int v = 0; v < 5; v++) s.Box("MetalDark", hinge + dq * new Vector3(0.185f, high * 0.36f - v * 0.028f, 0.0135f), new Vector3(0.2f, 0.007f, 0.003f), dq, 57); s.Box(CityMaterials.Rail, hinge + dq * new Vector3(0.33f, 0.02f, 0.02f), new Vector3(0.022f, 0.10f, 0.016f), dq, 57);
                        }
                        s.Box("MetalDark", T(0f, 0.03f, 0f), new Vector3(l - 0.04f, 0.06f, w - 0.04f), t, 50); s.Model("carton", T(-l * 0.3f, z.y, 0f), t * Quaternion.Euler(0f, 84f, 0f), Vector3.one * 0.8f); s.Model("suitcase", T(l * 0.22f, z.y, 0f), t * Quaternion.Euler(-90f, 4f, 0f) , Vector3.one * 0.8f);
                        break;
                    }
                    case "PalletA": case "PalletB": case "PalletC": case "PalletD":
                    {
                        for (int k = 0; k < 6; k++) Board(CityMaterials.Planks, P(0f, 0.126f, -0.53f + k * 0.212f), new Vector3(1.18f, 0.022f, 0.12f), q, 57 + k % 4); foreach (float x in new[] { -0.52f, 0f, 0.52f }) { B(CityMaterials.Planks, x, 0.02f, 0f, 0.1f, 0.095f, 1.16f); }
                        bool ammo = what == "PalletB" || block == "C1"; int rows = Mathf.Max(1, Mathf.FloorToInt((z.y - 0.13f) / 0.31f));
                        for (int j = 0; j < rows; j++)
                            if (ammo) { for (int e = 0; e < 2; e++) if (j < rows - 1 || e == 0) M("crate", -0.1f + 0.05f * j, 0.137f + j * 0.3f, -0.29f + e * 0.56f, R(rnd, -5f, 5f)); }
                            else for (int e = 0; e < 6; e++) if (j < rows - 1 || rnd.Next(3) > 0) M("carton", -0.37f + (e % 3) * 0.38f, 0.137f + j * 0.305f, -0.28f + (e / 3) * 0.55f, 90f * rnd.Next(1) + R(rnd, -5f, 5f), 0.9f);
                        if (what == "PalletC") { M("jerrycan", 0.45f, 0.137f + (rows - 1) * 0.3f, 0.25f, 30f); }
                        // a sheet of film or a net thrown over one side
                        s.Blob(CityMaterials.Olive, P(-0.28f, z.y - 0.06f, 0.05f), new Vector3(0.62f, 0.14f, 1.16f), q * Quaternion.Euler(0f, 6f, -4f), 0.35f, 14, 5); s.Blob(CityMaterials.Olive, P(-0.575f, z.y * 0.62f, 0.05f), new Vector3(0.05f, z.y * 0.62f, 1.05f), q * Quaternion.Euler(0f, 3f, 0f), 0.4f, 14, 5);
                        break;
                    }
                    case "DrumsA":
                        for (int k = 0; k < 2; k++)
                        {
                            Vector3 a = P(-0.32f + k * 0.63f, 0f, 0f); string paint = k == 0 ? "MetalRust" : CityMaterials.Green; float r = 0.285f, high = z.y - 0.02f; s.Tube(paint, a + Vector3.up * 0.02f, a + Vector3.up * high, r, 20); s.Tube(paint, a + Vector3.up * (high - 0.02f), a + Vector3.up * (high - 0.018f), r, 20, 57, true);
                            foreach (float y in new[] { 0.01f, high * 0.33f, high * 0.66f, high - 0.012f }) s.Tube(paint, a + Vector3.up * y, a + Vector3.up * (y + 0.018f), r + 0.011f, 20, 57, true); s.Tube(MetalDark, a + new Vector3(0.15f, high - 0.01f, 0f), a + new Vector3(0.15f, high + 0.012f, 0f), 0.03f, 8, 57, true);
                        }
                        break;
                    case "Crates": M("crate", -0.36f, 0f, 0f, 3f); M("crate", 0.42f, 0f, 0.02f, -5f, 0.95f); M("crate", -0.32f, 0.3f, 0f, -4f); s.Model("ammo", P(0.35f, 0.28f, 0f), q * Quaternion.Euler(0f, 40f, 0f), Vector3.one); s.Model("ammo", P(0.52f, 0.28f, 0.05f), q * Quaternion.Euler(0f, 20f, 0f), Vector3.one); break;
                    case "Rack":
                        for (int k = -1; k <= 1; k++)
                        {
                            M("rack", k * 0.94f, 0f, 0f, 0f);
                            foreach (float h in new[] { 0.43f, 0.92f, 1.41f }) { if (rnd.Next(4) > 0) M("carton", k * 0.94f - 0.2f, h, 0f, R(rnd, -9f, 9f), 0.9f); if (rnd.Next(3) > 0) M(rnd.Next(2) == 0 ? "ammo" : "jerrycan", k * 0.94f + 0.16f, h, R(rnd, -0.1f, 0.1f), 90f + R(rnd, -15f, 15f), h > 1f ? 0.8f : 0.85f); if (rnd.Next(2) == 0) M("can", k * 0.94f + 0.34f, h, 0.12f, 0f); }
                        }
                        break;
                    case "Nest":
                        for (int row = 0; row < 6; row++) for (int k = 0; k < 4; k++) Sandbag(P(R(rnd, -0.03f, 0.03f), 0.08f + row * 0.152f, -0.84f + k * 0.54f + (row % 2) * 0.12f), turned ? -90f : 90f, rnd);
                        break;
                    case "CotA": case "CotB": case "CotC": case "CotD": Cot(o, (z.x > z.z ? 90f : 0f) + (turned ? 180f : 0f), what == "CotA" ? CityMaterials.Olive : CityMaterials.Blanket, rnd); break;
                    case "Booth": M("table", 0f, 0f, 0f, 0f); foreach (int e in new[] { -1, 1 }) M("chair", 0.3f * e, 0f, e * 0.34f, e > 0 ? 180f : 0f); M("food", -0.3f, 0.77f, 0.1f, 20f, 0.8f); break;
                    case "Prep": B(CityMaterials.Steel, 0f, 0.86f, 0f, z.x, 0.04f, z.z, 0f, 0f, 59); B(CityMaterials.Steel, 0f, 0.2f, 0f, z.x - 0.1f, 0.025f, z.z - 0.1f, 0f, 0f, 58); foreach (int a in new[] { -1, 1 }) foreach (int e in new[] { -1, 1 }) s.Tube(CityMaterials.Steel, P(a * (z.x * 0.5f - 0.05f), 0f, e * (z.z * 0.5f - 0.05f)), P(a * (z.x * 0.5f - 0.05f), 0.88f, e * (z.z * 0.5f - 0.05f)), 0.02f, 8);
                        for (int k = 0; k < 5; k++) { float r = R(rnd, 0.09f, 0.16f), h = R(rnd, 0.1f, 0.24f), x = -0.7f + k * 0.34f, y = k % 2 == 0 ? 0.9f : 0.225f; s.Tube(CityMaterials.Steel, P(x, y, 0.05f), P(x, y + h, 0.05f), r, 12, 59, true); } M("food", 0.3f, 0.9f, -0.2f, 60f); break;
                }
            }
        }

        /// <summary>Where the squads sleep and watch, by hand: the south half and its turn.</summary>
        private static void Squads(CityContext c)
        {
            for (int h = 0; h < 2; h++)
            {
                var rnd = c.Rng("squads" + h); float g = CityPlan.Kerb + 0.012f, f2 = CityPlan.Floor2 + 0.01f, f3 = CityPlan.Floor3 + 0.01f; int half = h;
                Vector3 P(float x, float y, float z) => half == 0 ? new Vector3(x, y, z) : new Vector3(-x, y, -z);
                float Y(float yaw) => yaw + (half == 0 ? 0f : 180f);
                s.Use("Rooms_" + (h == 0 ? "C1" : "C2"), c.Structures);
                // the back room of the shop
                Bedroll(P(-32.2f, g, -24.6f), Y(3f), CityMaterials.Olive, rnd); Bedroll(P(-31.4f, g, -24.5f), Y(-4f), CityMaterials.Blanket, rnd); Bedroll(P(-32.1f, g, -20.1f), Y(178f), CityMaterials.ClothRed, rnd);
                Kit(P(-32.2f, g, -22.6f), Y(90f), rnd); Lamp(P(-25.4f, CityPlan.Kerb + 0.62f, -26.1f), 5200f, 8f);
                // the flat over the shop
                Lamp(P(-23.35f, CityPlan.Floor2 + 0.9f, -25.7f), 4200f, 6.5f); Kit(P(-32.2f, f2, -12.6f), Y(90f), rnd); Bedroll(P(-32.15f, f2, -10.6f), Y(180f), CityMaterials.Blanket, rnd);
                Rug(P(-21.4f, f2, -13.7f), Y(86f), 1.9f, 2.8f, CityMaterials.ClothRed, CityMaterials.Blanket); Rug(P(-17.4f, f2, -24.6f), Y(4f), 2.0f, 3.0f, CityMaterials.Blanket, CityMaterials.ClothRed); Rug(P(-29.6f, f2, -14.6f), Y(-7f), 1.7f, 2.5f, CityMaterials.ClothRed, CityMaterials.Olive); Rug(P(-28.6f, f3, -14.9f), Y(12f), 2.0f, 2.9f, CityMaterials.ClothRed, CityMaterials.Blanket);
                // the watch on the third floor
                Bedroll(P(-23.2f, f3, -22.9f), Y(2f), CityMaterials.Olive, rnd); Bedroll(P(-32.1f, f3, -18.4f), Y(0f), CityMaterials.Blanket, rnd); Kit(P(-15.9f, f3, -18.2f), Y(-90f), rnd); Kit(P(-32.2f, f3, -13f), Y(90f), rnd); s.Model("open", P(-23.1f, CityPlan.Floor3, -15.1f), Quaternion.Euler(0f, Y(90f), 0f), Vector3.one * 0.9f);
                s.Use("Rooms_" + (h == 0 ? "B1" : "B2"), c.Structures);
                Kit(P(-43.2f, f2, -37.6f), Y(90f), rnd); s.Model("crate", P(-43.2f, CityPlan.Floor2, -44.6f), Quaternion.Euler(0f, Y(90f), 0f), Vector3.one); s.Model("crate", P(-43.2f, CityPlan.Floor2 + 0.3f, -44.6f), Quaternion.Euler(0f, Y(86f), 0f), Vector3.one); Lamp(P(-43.2f, CityPlan.Floor2 + 0.6f, -44.5f), 5200f, 8f);
                Lamp(P(-28.6f, CityPlan.Floor2 + 0.67f, -38.1f), 4200f, 7f);
                for (int k = 0; k < 3; k++) { s.Model("crate", P(-43.2f, CityPlan.Kerb + k * 0.3f, -41.2f), Quaternion.Euler(0f, Y(90f + k * 4f), 0f), Vector3.one); s.Model("crate", P(-43.2f, CityPlan.Kerb + k * 0.3f, -42.2f), Quaternion.Euler(0f, Y(88f - k * 3f), 0f), Vector3.one); }
                s.Use("Rooms_" + (h == 0 ? "K1" : "K3"), c.Structures);
                Bedroll(P(20.55f, f2, -21.3f), Y(0f), CityMaterials.Olive, rnd); Kit(P(20.6f, f2, -23.6f), Y(-90f), rnd); Lamp(P(24.4f, CityPlan.Kerb + 0.9f, -24.9f), 5200f, 8f);
            }
        }

        /// <summary>The room side of a window that was closed long ago: casing, boards nailed over it, light in the slits, and what was pushed against them.</summary>
        private static void Barricade(in Face f, float x, float y, float w, float h, float floor, bool heap, System.Random rnd)
        {
            const float In = -0.4f; float a = x - w * 0.5f, b = x + w * 0.5f;
            Slat(f, MetalDark, a, b, y, y + h, In, In - 0.004f, 60);
            Slat(f, CityMaterials.Trim, a - 0.11f, a, y - 0.02f, y + h + 0.11f, In, In - 0.022f); Slat(f, CityMaterials.Trim, b, b + 0.11f, y - 0.02f, y + h + 0.11f, In, In - 0.022f); Slat(f, CityMaterials.Trim, a, b, y + h, y + h + 0.11f, In, In - 0.022f); Slat(f, CityMaterials.Trim, a - 0.14f, b + 0.14f, y - 0.03f, y, In, In - 0.07f, 58);
            var q = Quaternion.LookRotation(f.n);
            for (float v = y + 0.06f; v < y + h - 0.1f;)
            {
                float t = R(rnd, 0.13f, 0.2f), roll = R(rnd, -4f, 4f);
                s.Box(rnd.Next(5) == 0 ? CityMaterials.Green : CityMaterials.Planks, f.P(x + R(rnd, -0.04f, 0.04f), v + t * 0.5f, In - 0.036f - 0.01f * rnd.Next(2)), new Vector3(t, w + R(rnd, 0.1f, 0.3f), 0.022f), q * Quaternion.Euler(0f, 0f, 90f + roll), 57 + rnd.Next(3)); v += t + R(rnd, 0.01f, 0.07f);
            }
            if (!heap || y - floor < 0.6f) return;
            var inner = new Face(f.P(f.width, 0f, In), -f.r, -f.n, f.width); float m = f.width - x;
            if (!Fits(inner, m - 0.55f, m + 0.55f, floor, floor + 1f, 0.46f)) return;
            for (int row = 0; row < 4; row++) for (int k = 0; k < 2; k++) Sandbag(inner.P(m - 0.27f + k * 0.53f + (row % 2) * 0.05f, floor + 0.085f + row * 0.155f, 0.17f), Mathf.Atan2(-inner.r.z, inner.r.x) * Mathf.Rad2Deg, rnd);
        }
    }
}
