// The sight rails and the red dot's riser as real machined parts (user 12-24: "the raisers need grooves and textures like
// rails"). One maker for the editor (saved as mesh assets in the prefabs, LR2RailRebuild) and for the run time (fallback riser).
// Metres, gun axes: x right, y up, z to the muzzle. A rail's origin is the middle of its top: the lands are at y = 0 exactly,
// slots, groove and chamfers only take away. Flat shaded, closed solids, no texture coordinates of its own (the surface bake
// lays them out). Kept free of engine objects down to ToMesh, so that it can be checked without Unity (LR2_RAIL_OFFLINE).
using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.Weapons
{
    public static class LR2RailGeo
    {
        /// <summary>The rail that carries the sights on a gun without one of its own.</summary>
        public struct Rail
        {
            public float z0, z1, top;        // weapon-root
            public float jawDepth;           // how far the clamps reach down from the top, to the sides of the cover
            public float jawA, jawB;         // where the two clamps sit, weapon-root z
        }

        // top: what the old flat block had, so sight heights and eye points stay
        public static readonly Rail AK74N = new Rail { z0 = -0.155f, z1 = 0.095f, top = 0.0450f, jawDepth = 0.0130f, jawA = -0.133f, jawB = 0.030f };
        public static readonly Rail FAL = new Rail { z0 = -0.105f, z1 = 0.155f, top = 0.0320f, jawDepth = 0.0150f, jawA = -0.083f, jawB = 0.118f };
        public static readonly Rail SVD = new Rail { z0 = -0.155f, z1 = 0.080f, top = 0.0275f, jawDepth = 0.0125f, jawA = -0.134f, jawB = 0.058f };

        public static bool TryRail(string gun, out Rail r)
        {
            r = gun == "AK74N" ? AK74N : gun == "FAL" ? FAL : gun == "SVD" ? SVD : default;
            return r.z1 > r.z0;
        }

        /// <summary>How far the red dot goes up on this gun (user 12-18: the thumb showed in its window). 0 = it stays.</summary>
        public static float RiserHeight(string gun) => gun == "SVD" ? 0.016f : gun == "Mk18" || gun == "MK18" ? 0.012f : 0f;

        /// <summary>A sight sits this far into the top of its rail (LR2ScopeBuilder's ySink for the red dot).</summary>
        public const float RedDotSink = 0.0028f;

        /// <summary>The top of the cover under a rail is pressed to this far below the lands: under the slot floors.</summary>
        public const float CoverBelowTop = 0.0033f;

        // MIL-STD-1913
        public const float HalfWidest = 0.0106f, Pitch = 0.010f, Slot = 0.0052f, SlotDepth = 0.0030f, Height = 0.008f;
        private const float HalfTop = 0.00782f, FlankEnd = 0.00278f, LandChamfer = 0.0004f, EndChamfer = 0.0006f;
        private const float GrooveDepth = 0.0007f;

        public sealed class Shape
        {
            public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            public readonly List<int> body = new List<int>(), mark = new List<int>();   // mark: the painted slot numbers
            private readonly Dictionary<long, int> _weld = new Dictionary<long, int>();
            private readonly List<Vector3> _solid = new List<Vector3>();

            public void Tri(Vector3 a, Vector3 b, Vector3 c) { _solid.Add(a); _solid.Add(b); _solid.Add(c); }
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) { Tri(a, b, c); Tri(a, c, d); }

            /// <summary>Closes one solid: turns it right side out, whatever way round it was built.</summary>
            public void Seal(bool painted = false, bool keepTurn = false)
            {
                double volume = 0;
                for (int i = 0; i + 2 < _solid.Count; i += 3) volume += Vector3.Dot(_solid[i], Vector3.Cross(_solid[i + 1], _solid[i + 2]));
                bool flip = !keepTurn && volume < 0;
                var list = painted ? mark : body;
                for (int i = 0; i + 2 < _solid.Count; i += 3)
                {
                    Vector3 a = _solid[i], b = _solid[i + (flip ? 2 : 1)], c = _solid[i + (flip ? 1 : 2)];
                    Vector3 cross = Vector3.Cross(b - a, c - a);
                    float len = cross.magnitude;
                    if (len < 1e-10f) continue;   // two corners on one another, or three in a line
                    Vector3 normal = cross / len;
                    list.Add(Vertex(a, normal)); list.Add(Vertex(b, normal)); list.Add(Vertex(c, normal));
                }
                _solid.Clear();
            }

            private int Vertex(Vector3 p, Vector3 normal)
            {
                long h = 1469598103934665603L;
                void Add(float f, float step) { unchecked { h = (h ^ Mathf.RoundToInt(f / step)) * 1099511628211L; } }
                Add(p.x, 1e-6f); Add(p.y, 1e-6f); Add(p.z, 1e-6f); Add(normal.x, 0.01f); Add(normal.y, 0.01f); Add(normal.z, 0.01f);
                if (_weld.TryGetValue(h, out int i)) return i;
                _weld[h] = i = v.Count;
                v.Add(p); n.Add(normal);
                return i;
            }

            public int Triangles => (body.Count + mark.Count) / 3;
        }

        // ------------------------------------------------------------------ the rail's cross section

        private const int HalfPoints = 11;

        /// <summary>
        /// The right half of the section, from the middle of the top round to the middle of the bottom, with everything above
        /// <paramref name="cut"/> taken off (0 = a land, -3 mm = a slot). <paramref name="inset"/> shrinks it for an end chamfer.
        /// </summary>
        private static void Half(Vector3[] into, float cut, float inset, float depth, float z, float lift)
        {
            float bottom = -depth;
            void Put(int i, float x, float y, bool flank)
            {
                if (y > cut)
                {
                    y = cut;
                    if (flank) x = Mathf.Min(HalfTop - cut, HalfWidest);
                }
                into[i] = new Vector3(Mathf.Max(0f, x - inset), Mathf.Max(y, bottom + inset) + lift, z);
            }
            Put(0, 0f, -GrooveDepth, false);
            Put(1, 0.0012f, -GrooveDepth, false);
            Put(2, 0.0019f, 0f, false);
            Put(3, HalfTop - 0.00035f, 0f, false);
            Put(4, HalfTop + 0.00025f, -0.00025f, true);
            Put(5, HalfWidest, -FlankEnd, true);
            Put(6, HalfWidest, -0.0036f, true);
            Put(7, 0.0083f, -0.0059f, true);
            Put(8, 0.0083f, Mathf.Min(-0.0059f, bottom + 0.0005f), false);
            Put(9, 0.0078f, bottom, false);
            Put(10, 0f, bottom, false);
        }

        private static Vector3 Mirror(Vector3 p) => new Vector3(-p.x, p.y, p.z);

        /// <summary>One rail from z0 to z1 (mesh space), lands at y = lift. Returns where the slots begin.</summary>
        private static List<float> AddRail(Shape s, float z0, float z1, float depth, float lift)
        {
            float length = z1 - z0;
            int slots = Mathf.Max(0, Mathf.FloorToInt((length - (Pitch - Slot)) / Pitch + 1e-4f));
            float endLand = (length - slots * Slot - Mathf.Max(0, slots - 1) * (Pitch - Slot)) * 0.5f;
            var stations = new List<Vector3>();   // (z, cut, inset)
            var starts = new List<float>(slots);
            stations.Add(new Vector3(z0, -EndChamfer, EndChamfer));
            stations.Add(new Vector3(z0 + EndChamfer, 0f, 0f));
            float at = z0 + endLand;
            for (int k = 0; k < slots; k++)
            {
                starts.Add(at);
                stations.Add(new Vector3(at - LandChamfer, 0f, 0f));
                stations.Add(new Vector3(at, -LandChamfer, 0f));
                stations.Add(new Vector3(at, -SlotDepth, 0f));
                stations.Add(new Vector3(at + Slot, -SlotDepth, 0f));
                stations.Add(new Vector3(at + Slot, -LandChamfer, 0f));
                stations.Add(new Vector3(at + Slot + LandChamfer, 0f, 0f));
                at += Pitch;
            }
            stations.Add(new Vector3(z1 - EndChamfer, 0f, 0f));
            stations.Add(new Vector3(z1, -EndChamfer, EndChamfer));

            var a = new Vector3[HalfPoints];
            var b = new Vector3[HalfPoints];
            var mid = new Vector3(0f, -Mathf.Min(0.0045f, depth * 0.75f) + lift, 0f);
            Half(a, stations[0].y, stations[0].z, depth, stations[0].x, lift);
            void Cap(Vector3[] p, bool front)
            {
                var c = new Vector3(0f, mid.y, p[0].z);
                for (int i = 0; i + 1 < HalfPoints; i++)
                {
                    if (front) { s.Tri(c, p[i + 1], p[i]); s.Tri(c, Mirror(p[i]), Mirror(p[i + 1])); }
                    else { s.Tri(c, p[i], p[i + 1]); s.Tri(c, Mirror(p[i + 1]), Mirror(p[i])); }
                }
            }
            Cap(a, false);
            for (int k = 1; k < stations.Count; k++)
            {
                Half(b, stations[k].y, stations[k].z, depth, stations[k].x, lift);
                for (int i = 0; i + 1 < HalfPoints; i++)
                {
                    s.Tri(a[i], b[i + 1], a[i + 1]); s.Tri(a[i], b[i], b[i + 1]);
                    s.Tri(Mirror(a[i]), Mirror(a[i + 1]), Mirror(b[i + 1])); s.Tri(Mirror(a[i]), Mirror(b[i + 1]), Mirror(b[i]));
                }
                var t = a; a = b; b = t;
            }
            Cap(a, true);
            s.Seal();
            return starts;
        }

        // ------------------------------------------------------------------ clamps, bolts, numbers

        private static bool Inside(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Turn(a, b, p), d2 = Turn(b, c, p), d3 = Turn(c, a, p);
            return !((d1 < 0f || d2 < 0f || d3 < 0f) && (d1 > 0f || d2 > 0f || d3 > 0f));
        }

        private static float Turn(Vector2 a, Vector2 b, Vector2 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);

        /// <summary>A flat outline (no holes) cut into triangles by taking off ears.</summary>
        private static List<int> Ears(Vector2[] p)
        {
            var left = new List<int>(p.Length);
            for (int i = 0; i < p.Length; i++) left.Add(i);
            float area = 0f;
            for (int i = 0; i < p.Length; i++) { Vector2 a = p[i], b = p[(i + 1) % p.Length]; area += a.x * b.y - b.x * a.y; }
            float way = area >= 0f ? 1f : -1f;
            var tris = new List<int>((p.Length - 2) * 3);
            for (int guard = 0; left.Count > 3 && guard < 500; guard++)
            {
                for (int i = 0; i < left.Count; i++)
                {
                    int ia = left[(i + left.Count - 1) % left.Count], ib = left[i], ic = left[(i + 1) % left.Count];
                    if (Turn(p[ia], p[ib], p[ic]) * way <= 0f) continue;
                    bool clear = true;
                    foreach (int j in left)
                        if (j != ia && j != ib && j != ic && Inside(p[j], p[ia], p[ib], p[ic])) { clear = false; break; }
                    if (!clear) continue;
                    tris.Add(ia); tris.Add(ib); tris.Add(ic);
                    left.RemoveAt(i);
                    break;
                }
            }
            if (left.Count == 3) { tris.Add(left[0]); tris.Add(left[1]); tris.Add(left[2]); }
            return tris;
        }

        private static Vector2[] Shrink(Vector2[] p, float by)
        {
            // each corner moved in along the two edges that meet there
            float area = 0f;
            for (int i = 0; i < p.Length; i++) { Vector2 a = p[i], b = p[(i + 1) % p.Length]; area += a.x * b.y - b.x * a.y; }
            float way = area >= 0f ? 1f : -1f;
            var q = new Vector2[p.Length];
            for (int i = 0; i < p.Length; i++)
            {
                Vector2 d0 = p[i] - p[(i + p.Length - 1) % p.Length], d1 = p[(i + 1) % p.Length] - p[i];
                d0 = d0 / Mathf.Max(1e-9f, d0.magnitude); d1 = d1 / Mathf.Max(1e-9f, d1.magnitude);
                var n0 = new Vector2(-d0.y * way, d0.x * way); var n1 = new Vector2(-d1.y * way, d1.x * way);
                float dot = 1f + n0.x * n1.x + n0.y * n1.y;
                Vector2 m = (n0 + n1) * (by / Mathf.Max(0.35f, dot));
                q[i] = p[i] + m;
            }
            return q;
        }

        /// <summary>A flat outline drawn out from w0 to w1 with both end faces chamfered. <paramref name="axis"/> 2: outline in (x, y), along z; 0: outline in (z, y), along x.</summary>
        private static void Extrude(Shape s, Vector2[] outline, int axis, float w0, float w1, float chamfer)
        {
            Vector3 At(Vector2 q, float w) => axis == 2 ? new Vector3(q.x, q.y, w) : new Vector3(w, q.y, q.x);
            float dir = w1 > w0 ? 1f : -1f;
            Vector2[] small = Shrink(outline, chamfer);
            var tris = Ears(small);
            Vector2[][] ring = { small, outline, outline, small };
            float[] w = { w0, w0 + dir * chamfer, w1 - dir * chamfer, w1 };
            for (int i = 0; i + 2 < tris.Count; i += 3)
            {
                s.Tri(At(small[tris[i]], w0), At(small[tris[i + 2]], w0), At(small[tris[i + 1]], w0));
                s.Tri(At(small[tris[i]], w1), At(small[tris[i + 1]], w1), At(small[tris[i + 2]], w1));
            }
            for (int k = 0; k < 3; k++)
                for (int i = 0; i < outline.Length; i++)
                {
                    int j = (i + 1) % outline.Length;
                    s.Quad(At(ring[k][i], w[k]), At(ring[k][j], w[k]), At(ring[k + 1][j], w[k + 1]), At(ring[k + 1][i], w[k + 1]));
                }
            s.Seal();
        }

        private static Vector2[] Round(float u, float v, float r, int sides, float turn = 0f)
        {
            var p = new Vector2[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = turn + i * Mathf.PI * 2f / sides;
                p[i] = new Vector2(u + r * Mathf.Cos(a), v + r * Mathf.Sin(a));
            }
            return p;
        }

        /// <summary>The cross bolt of a clamp: washer and hex head on the left, washer, nut and the bolt's end on the right.</summary>
        private static void Bolt(Shape s, float face, float y, float z)
        {
            Extrude(s, Round(z, y, 0.0035f, 12), 0, -face + 0.0002f, -face - 0.0006f, 0.00015f);
            Extrude(s, Round(z, y, 0.0029f, 6, 0.2f), 0, -face - 0.0004f, -face - 0.0024f, 0.00035f);
            Extrude(s, Round(z, y, 0.0011f, 6, 0.6f), 0, -face - 0.0023f, -face - 0.0027f, 0.00015f);   // the socket's boss
            Extrude(s, Round(z, y, 0.0035f, 12), 0, face - 0.0002f, face + 0.0006f, 0.00015f);
            Extrude(s, Round(z, y, 0.0029f, 6, 0.55f), 0, face + 0.0004f, face + 0.0022f, 0.00035f);
            Extrude(s, Round(z, y, 0.0014f, 10), 0, face + 0.0020f, face + 0.0030f, 0.0003f);
        }

        private const float JawOuter = 0.0132f;

        /// <summary>One jaw of a clamp on the right side (side -1: left), hooked under the rail's lower flank; lands at y = lift.</summary>
        private static void Jaw(Shape s, float side, float lift, float depth, float top, float z0, float z1)
        {
            // the inner top corner sits just inside the rail's own face, so no light shows between them
            var p = new[]
            {
                new Vector2(0.0104f, lift + top), new Vector2(0.01075f, lift - 0.0038f), new Vector2(0.0085f, lift - 0.00605f),
                new Vector2(0.0085f, lift - depth), new Vector2(JawOuter - 0.001f, lift - depth), new Vector2(JawOuter, lift - depth + 0.001f),
                new Vector2(JawOuter, lift + top - 0.001f), new Vector2(JawOuter - 0.001f, lift + top)
            };
            for (int i = 0; i < p.Length; i++) p[i] = new Vector2(p[i].x * side, p[i].y);
            Extrude(s, p, 2, z0, z1, 0.0008f);
        }

        private static readonly string[] Segments = { "abcdef", "bc", "abged", "abgcd", "fgbc", "afgcd", "afgedc", "abc", "abcdefg", "abcdfg" };

        /// <summary>A painted digit lying on a slot floor, upright for the man behind the gun.</summary>
        private static void Digit(Shape s, int d, float x, float y, float z)
        {
            const float w = 0.0017f, h = 0.0032f, t = 0.00040f;
            void Bar(float x0, float z0, float x1, float z1)
            {
                s.Quad(new Vector3(x + x0, y, z + z0), new Vector3(x + x0, y, z + z1), new Vector3(x + x1, y, z + z1), new Vector3(x + x1, y, z + z0));
                s.Seal(painted: true, keepTurn: true);
            }
            foreach (char c in Segments[d])
            {
                if (c == 'a') Bar(0f, h - t, w, h);
                else if (c == 'g') Bar(0f, (h - t) * 0.5f, w, (h + t) * 0.5f);
                else if (c == 'd') Bar(0f, 0f, w, t);
                else if (c == 'f') Bar(0f, h * 0.5f, t, h - t);
                else if (c == 'b') Bar(w - t, h * 0.5f, w, h - t);
                else if (c == 'e') Bar(0f, t, t, h * 0.5f);
                else Bar(w - t, t, w, h * 0.5f);
            }
        }

        // ------------------------------------------------------------------ the parts

        /// <summary>A gun's rail: origin at the middle of its top.</summary>
        public static Shape BuildRail(in Rail r)
        {
            var s = new Shape();
            float mid = (r.z0 + r.z1) * 0.5f, half = (r.z1 - r.z0) * 0.5f;
            var starts = AddRail(s, -half, half, Height, 0f);
            for (int k = 0; k < 2; k++)
            {
                float z = (k == 0 ? r.jawA : r.jawB) - mid;
                Jaw(s, 1f, 0f, r.jawDepth, -0.0022f, z - 0.009f, z + 0.009f);
                Jaw(s, -1f, 0f, r.jawDepth, -0.0022f, z - 0.009f, z + 0.009f);
                Bolt(s, JawOuter, -0.0072f, z);
            }
            // every second slot is numbered, from the rear; on the right of the middle, clear of the flanks
            for (int k = 1; k < starts.Count; k += 2)
            {
                int number = k + 1;
                float z = starts[k] + (Slot - 0.0032f) * 0.5f;
                if (number >= 10) { Digit(s, number / 10 % 10, 0.0028f, -SlotDepth + 0.00004f, z); Digit(s, number % 10, 0.0051f, -SlotDepth + 0.00004f, z); }
                else Digit(s, number, 0.0040f, -SlotDepth + 0.00004f, z);
            }
            return s;
        }

        /// <summary>Riser under the red dot, z range from the sight's own origin.</summary>
        private const float RiserZ0 = -0.023f, RiserZ1 = 0.027f;

        /// <summary>A side frame of the riser's body around one lightening window, full width, the window cut right through.</summary>
        private static void Frame(Shape s, float z0, float z1, float y0, float y1, float wz0, float wz1, float wy0, float wy1)
        {
            const float w = 0.0096f, edge = 0.0006f, lip = 0.0008f;
            float c = Mathf.Min((wy1 - wy0) * 0.32f, 0.0022f), o = 0.0005f;
            Vector2[] Eight(float a0, float a1, float b0, float b1, float k) => new[]
            {
                new Vector2(a0 + k, b0), new Vector2(a1 - k, b0), new Vector2(a1, b0 + k), new Vector2(a1, b1 - k),
                new Vector2(a1 - k, b1), new Vector2(a0 + k, b1), new Vector2(a0, b1 - k), new Vector2(a0, b0 + k)
            };
            Vector2[] outer = Eight(z0, z1, y0, y1, o), face = Eight(z0 + edge, z1 - edge, y0 + edge, y1 - edge, o),
                wide = Eight(wz0, wz1, wy0, wy1, c), narrow = Eight(wz0 + lip, wz1 - lip, wy0 + lip * 0.6f, wy1 - lip * 0.6f, c * 0.8f);
            // once round the frame's own section: tunnel, window chamfer, face, edge chamfer, outer rim, and back on the other face
            Vector2[][] ring = { narrow, wide, face, outer, outer, face, wide, narrow, narrow };
            float xi = w - 0.0010f;
            float[] x = { -xi, -w, -w, -w + edge, w - edge, w, w, xi, -xi };
            for (int k = 0; k + 1 < ring.Length; k++)
                for (int i = 0; i < 8; i++)
                {
                    int j = (i + 1) % 8;
                    s.Quad(new Vector3(x[k], ring[k][i].y, ring[k][i].x), new Vector3(x[k], ring[k][j].y, ring[k][j].x),
                           new Vector3(x[k + 1], ring[k + 1][j].y, ring[k + 1][j].x), new Vector3(x[k + 1], ring[k + 1][i].y, ring[k + 1][i].x));
                }
            s.Seal();
        }

        /// <summary>
        /// The riser: a machined block with a claw on the gun's rail, lightening cuts through its sides, a cross bolt with a nut
        /// and a rail of its own on top. Origin on the top of the gun's rail under the sight; the sight's rail is at y = height.
        /// </summary>
        public static Shape BuildRiser(float height)
        {
            var s = new Shape();
            const float head = 0.0062f;
            AddRail(s, RiserZ0, RiserZ1, head, height);
            float top = height - head + 0.0004f, foot = 0.0018f;
            float zm = (RiserZ0 + RiserZ1) * 0.5f;
            float wy0 = foot + 0.0006f, wy1 = height - head - 0.0007f;
            Frame(s, RiserZ0 + 0.0008f, zm, foot - 0.0004f, top, RiserZ0 + 0.0065f, zm - 0.0025f, wy0, wy1);
            Frame(s, zm, RiserZ1 - 0.0008f, foot - 0.0004f, top, zm + 0.0025f, RiserZ1 - 0.0065f, wy0, wy1);
            // the foot plate, and the jaws down around the gun's rail
            var plate = new[]
            {
                new Vector2(-JawOuter + 0.0008f, 0f), new Vector2(JawOuter - 0.0008f, 0f), new Vector2(JawOuter, 0.0008f), new Vector2(JawOuter - 0.0016f, foot),
                new Vector2(-JawOuter + 0.0016f, foot), new Vector2(-JawOuter, 0.0008f)
            };
            Extrude(s, plate, 2, RiserZ0, RiserZ1, 0.0006f);
            Jaw(s, 1f, 0f, 0.0070f, 0.0008f, RiserZ0 + 0.0030f, RiserZ1 - 0.0030f);
            Jaw(s, -1f, 0f, 0.0070f, 0.0008f, RiserZ0 + 0.0030f, RiserZ1 - 0.0030f);
            Bolt(s, JawOuter, -0.0030f, zm);
            return s;
        }

        /// <summary>A plain box, what these parts were before (-lr2NoRailMesh).</summary>
        public static Shape BuildBox(Vector3 lo, Vector3 hi)
        {
            var s = new Shape();
            var p = new[] { new Vector2(lo.x, lo.y), new Vector2(hi.x, lo.y), new Vector2(hi.x, hi.y), new Vector2(lo.x, hi.y) };
            Extrude(s, p, 2, lo.z, hi.z, 0f);
            return s;
        }

#if !LR2_RAIL_OFFLINE
        /// <summary>A readable mesh (the blood on a gun measures its top from the vertices). Two submeshes when it has numbers.</summary>
        public static Mesh ToMesh(Shape s, string name)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(s.v);
            mesh.SetNormals(s.n);
            var uv = new Vector2[s.v.Count];
            for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(s.v[i].z * 8f, (s.v[i].x + s.v[i].y) * 8f);
            mesh.uv = uv;
            mesh.subMeshCount = s.mark.Count > 0 ? 2 : 1;
            mesh.SetTriangles(s.body, 0, true);
            if (s.mark.Count > 0) mesh.SetTriangles(s.mark, 1, true);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
#endif
    }
}
