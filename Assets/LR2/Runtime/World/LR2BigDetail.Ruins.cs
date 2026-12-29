using System;
using UnityEngine;

namespace LR2.World
{
    public static partial class LR2Places
    {
        // further submeshes of a ruin (B420): cloth, and two colours of room
        private const int Cloth = 6, RoomA = 7, RoomB = 8;
        private static int RuinParts => LR2BigDetail.On ? 9 : 6;

        /// <summary>The materials of a ruin with those of its rooms and curtains behind them.</summary>
        private static Material[] RuinMats(Scene_ map, Material[] mats)
        {
            if (!LR2BigDetail.On) return mats;
            var src = mats[1];
            var all = new Material[9];
            mats.CopyTo(all, 0);
            all[Cloth] = map.Tinted(src, new Color(1.15f, 0.42f, 0.34f), 0.1f);
            all[RoomA] = map.Tinted(src, new Color(0.68f, 0.92f, 0.98f), 0.1f);     // faded blue green
            all[RoomB] = map.Tinted(src, new Color(1.25f, 0.98f, 0.72f), 0.1f);       // faded ochre
            return all;
        }

        /// <summary>
        /// B420 (owner: every house the same box): depth and a story for each one: rooms behind the openings in their own colours,
        /// curtains left hanging, burnt window heads, a stair that lost its middle, floors that hang out of the torn corner with
        /// their bars.
        /// </summary>
        private static void RuinLife(Builder b, int seed, float wide, float deep, int floors, float damage, Func<float, float, float> Top)
        {
            for (int side = 0; side < 4; side++)
            {
                bool alongX = side < 2;
                int bays = Mathf.Max(2, Mathf.RoundToInt((alongX ? wide : deep) / 2.7f));
                float len = alongX ? wide : deep, other = alongX ? deep : wide, bay = len / bays;
                var turn = Quaternion.Euler(0f, side == 0 ? 0f : side == 1 ? 180f : side == 2 ? 90f : 270f, 0f);
                Vector3 P(float x, float y, float z) => turn * new Vector3(x, y, z - other * 0.5f);
                float TopAt(float x) { var p = P(x, 0f, 0.1f); return Top(p.x / wide, p.z / deep); }
                for (int i = 0; i < bays; i++)
                {
                    float c = -len * 0.5f + (i + 0.5f) * bay, x0 = c - bay * 0.5f + 0.3f, x1 = c + bay * 0.5f - 0.3f;
                    for (int f = 0; f < floors; f++)
                    {
                        float y = f * Storey;
                        float cell0 = c - bay * 0.5f + 0.3f, cell1 = c + bay * 0.5f - 0.3f;
                        x0 = cell0; x1 = cell1;
                        bool open = Opening(seed, side, i, f, ref x0, ref x1, out float sill, out float lintel);
                        Bite(seed, side, bays, floors, damage, out int bi0, out int bi1, out int bf0, out int bf1);
                        bool gone = i >= bi0 && i <= bi1 && f >= bf0 && f <= bf1;
                        if (TopAt(c) < lintel + 0.3f) continue;
                        float roll = b.R(0f, 1f);
                        // a room: its back wall and one side wall, painted as somebody had painted it
                        if (roll < 0.55f)
                        {
                            int colour = roll < 0.2f ? RoomA : roll < 0.34f ? RoomB : roll < 0.45f ? 1 : 3;
                            float back = b.R(1f, 2.1f);
                            b.Box(colour, P(c, y + Storey * 0.5f - 0.1f, back), new Vector3(bay - 0.2f, Storey - 0.24f, 0.08f), turn);
                            b.Box(colour == 3 ? 1 : colour, P(c - bay * 0.5f + 0.1f, y + Storey * 0.5f - 0.1f, (Thick + back) * 0.5f), new Vector3(0.08f, Storey - 0.24f, back - Thick), turn);
                            if (colour != 3 && b.rng.Next(3) == 0) b.Box(3, P(c + b.R(-0.6f, 0.6f), y + 0.55f, back - 0.35f), new Vector3(b.R(0.5f, 1.2f), b.R(0.4f, 1f), 0.5f), turn * Quaternion.Euler(0f, b.R(-20f, 20f), b.R(-12f, 12f)));
                        }
                        if (!open || gone) continue;
                        // the burnt window head: charred lintel and the black that rolled out above it
                        if (b.R(0f, 1f) < 0.24f)
                        {
                            b.Box(3, P(c, lintel + 0.07f, -0.012f), new Vector3(x1 - x0 + 0.14f, 0.16f, 0.03f), turn);
                            float high = Mathf.Min(TopAt(c) - 0.2f - lintel, b.R(0.6f, 1.7f)), lean = b.R(-0.35f, 0.35f);
                            // one patch with a ragged upper edge
                            const int Steps = 6;
                            var low = new Vector3[Steps + 1];
                            var up = new Vector3[Steps + 1];
                            for (int k = 0; k <= Steps; k++)
                            {
                                float s = k / (float)Steps, u = x0 - 0.1f + (x1 - x0 + 0.2f) * s;
                                float h = Mathf.Max(0.04f, high * (0.3f + 0.6f * Mathf.Sin(Mathf.PI * s)) * b.R(0.65f, 1.05f));
                                low[k] = P(u, lintel, -0.007f);
                                up[k] = P(u + lean * h, lintel + h, -0.007f);
                            }
                            for (int k = 0; k < Steps; k++) b.Quad(3, low[k], up[k], up[k + 1], low[k + 1]);
                        }
                        // a curtain nobody took in: in folds, torn off unevenly, some blown out of the window
                        else if (b.R(0f, 1f) < 0.16f)
                        {
                            float from = b.R(0f, 1f) < 0.5f ? x0 : x1 - 0.6f, out_ = b.R(0f, 1f) < 0.4f ? -b.R(0.15f, 0.5f) : 0.12f;
                            int colour = b.rng.Next(3) == 0 ? RoomA : Cloth;
                            const int Folds = 6;
                            float hem = sill + b.R(-0.5f, 0.5f);
                            var bottom = new Vector3[Folds + 1];
                            var top = new Vector3[Folds + 1];
                            for (int k = 0; k <= Folds; k++)
                            {
                                float u = from + k * 0.6f / Folds, fold = (k % 2 == 0 ? 0f : 0.07f);
                                top[k] = P(u, lintel, 0.1f + fold);
                                bottom[k] = P(u + b.R(-0.04f, 0.04f) + (out_ < 0f ? 0.25f : 0f), hem + b.R(-0.3f, 0.2f), out_ + fold);
                            }
                            for (int k = 0; k < Folds; k++)
                            {
                                b.Quad(colour, bottom[k], top[k], top[k + 1], bottom[k + 1]);
                                b.Quad(colour, bottom[k + 1], top[k + 1], top[k], bottom[k]);
                            }
                        }
                    }
                }
            }
            // a stair in the open, on the face that looks at -z: flights that go back and forth, one broken off
            {
                float x = b.R(-0.25f, 0.25f) * wide, z = -deep * 0.5f + 1.1f;
                for (int f = 0; f < floors; f++)
                {
                    if (Top(x / wide, z / deep) < (f + 1) * Storey) break;
                    float dir = f % 2 == 0 ? 1f : -1f;
                    bool broken = b.rng.Next(3) == 0;
                    for (int k = 0; k < 14; k++)
                    {
                        if (broken && k > 4 && k < 10) continue;
                        b.Box(1, new Vector3(x + dir * (-1.5f + k * 0.22f), f * Storey + 0.1f + k * Storey / 14f, z), new Vector3(0.26f, 0.16f, 1f), Quaternion.identity);
                    }
                    if (broken) b.Bar(2, 0.018f, new Vector3(x + dir * -0.4f, f * Storey + 1.15f, z), new Vector3(x + dir * 0.1f, f * Storey + 1.25f, z - 0.15f), new Vector3(x + dir * 0.35f, f * Storey + 0.7f, z - 0.25f));
                }
            }
            // floors torn loose: they hang by their bars out of the openings of the faces
            int hang = 2 + b.rng.Next(3 + (int)(damage * 6f));
            for (int k = 0; k < hang; k++)
            {
                int side = b.rng.Next(4);
                float t = b.R(-0.4f, 0.4f);
                var turn = Quaternion.Euler(0f, side * 90f, 0f);
                float len = side % 2 == 0 ? wide : deep, other = side % 2 == 0 ? deep : wide;
                var mid = turn * new Vector3(t * len, 0f, -other * 0.5f);
                float top = Top(mid.x / wide * 0.95f, mid.z / deep * 0.95f);
                int f = 1 + b.rng.Next(Mathf.Max(1, floors - 1));
                float y = f * Storey;
                if (top < y - 0.3f) continue;
                float w = b.R(1.1f, 2.4f), reach = b.R(0.6f, 1.5f), droop = b.R(35f, 78f);
                var q = turn * Quaternion.Euler(-droop, b.R(-8f, 8f), b.R(-10f, 10f));
                var edge = turn * new Vector3(t * len, y - 0.1f, -other * 0.5f - 0.05f);
                b.Box(1, edge + q * new Vector3(0f, 0f, -reach * 0.5f), new Vector3(w, 0.18f, reach), q, 0.08f);
                for (int r = 0; r < 4; r++)
                {
                    var p0 = edge + turn * new Vector3((r - 1.5f) * w * 0.26f, 0.05f, 0f);
                    var p1 = p0 + q * new Vector3(b.R(-0.15f, 0.15f), 0.1f, -b.R(0.3f, 0.6f));
                    b.Bar(2, 0.017f, p0, p1, p1 + new Vector3(b.R(-0.25f, 0.25f), -b.R(0.2f, 0.7f), b.R(-0.25f, 0.25f)));
                }
            }
        }
    }
}
