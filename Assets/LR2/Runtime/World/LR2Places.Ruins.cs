using UnityEngine;

namespace LR2.World
{
    public static partial class LR2Places
    {
        // submeshes of a ruin
        private const int Skin = 0, Deck = 1, Trim = 2, Soot = 3, Grime = 4, Heap = 5;
        private const float Storey = 3.2f, Thick = 0.32f;

        /// <summary>
        /// A gutted building with depth: walls with real thickness and window openings, piers and spandrels blown out here and
        /// there, the floors seen inside, the top broken off unevenly with bars standing out, soot above the openings and runs of
        /// dirt below them, a heap at its foot. Size in metres, origin in the middle of its foot.
        /// </summary>
        private static Mesh RuinMesh(string name, int seed, float wide, float deep, int floors, float damage, bool heap)
        {
            var b = new Builder(RuinParts, seed);
            float ox = b.R(0f, 40f);
            int bx = Mathf.Max(2, Mathf.RoundToInt(wide / 2.7f)), bz = Mathf.Max(2, Mathf.RoundToInt(deep / 2.7f));
            float full = floors * Storey;
            // one corner or side has come down furthest
            var hurt = new Vector2(b.R(-0.5f, 0.5f) < 0f ? -0.5f : 0.5f, b.R(-0.5f, 0.5f));
            float Top(float u, float w)      // u, w in -0.5..0.5 over the plan
            {
                float d = Mathf.Clamp01(1f - Vector2.Distance(new Vector2(u, w), hurt) * 1.15f);
                float n = Mathf.PerlinNoise(u * 4.5f + ox, w * 4.5f + ox * 0.7f);
                float lost = damage * full * (d * d * 1.1f + Mathf.Max(0f, n - 0.42f) * 1.5f);
                return Mathf.Max(Storey * 0.55f, full + 0.55f - lost);
            }

            // ---- the four fronts
            for (int side = 0; side < 4; side++)
            {
                bool alongX = side < 2;
                int bays = alongX ? bx : bz;
                float len = alongX ? wide : deep, other = alongX ? deep : wide, bay = len / bays;
                var turn = Quaternion.Euler(0f, side == 0 ? 0f : side == 1 ? 180f : side == 2 ? 90f : 270f, 0f);
                // local: x along the front, z = outer face
                Vector3 P(float x, float y, float z) => turn * new Vector3(x, y, z - other * 0.5f);
                float TopAt(float x)
                {
                    Vector3 p = P(x, 0f, 0.1f);
                    return Top(p.x / wide, p.z / deep);
                }
                void Piece(int sub, float x0, float x1, float y0, float y1, float z0, float z1)
                {
                    if (x1 - x0 < 0.02f || y1 - y0 < 0.02f) return;
                    b.Box(sub, P((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), new Vector3(x1 - x0, y1 - y0, z1 - z0), turn);
                }
                // a piece cut by the broken top: ragged in narrow steps
                void Broken(float x0, float x1, float y0, float y1)
                {
                    float lo = Mathf.Min(TopAt(x0), Mathf.Min(TopAt(x1), TopAt((x0 + x1) * 0.5f)));
                    if (y1 <= lo - 0.3f) { Piece(Skin, x0, x1, y0, y1, 0f, Thick); return; }
                    float solid = Mathf.Min(y1, lo - 0.3f);
                    if (solid > y0) Piece(Skin, x0, x1, y0, solid, 0f, Thick);
                    float x = x0;
                    while (x < x1 - 0.02f)
                    {
                        float next = Mathf.Min(x1, x + b.R(0.16f, 0.45f));
                        if (x1 - next < 0.12f) next = x1;
                        float t = Mathf.Min(y1, TopAt((x + next) * 0.5f) + b.R(-0.22f, 0.22f));
                        float from = Mathf.Max(y0, solid);
                        if (t > from + 0.05f)
                        {
                            Piece(Skin, x, next, from, t, b.R(0f, 0.06f), Thick - b.R(0f, 0.06f));
                            if (t < y1 - 0.05f && b.rng.Next(7) == 0)
                            {
                                var p0 = P((x + next) * 0.5f, t - 0.1f, Thick * 0.5f);
                                var p1 = p0 + Vector3.up * b.R(0.25f, 0.7f) + turn * new Vector3(b.R(-0.2f, 0.2f), 0f, b.R(-0.3f, 0.1f));
                                b.Bar(Trim, 0.016f, p0, p1, p1 + new Vector3(b.R(-0.3f, 0.3f), b.R(-0.25f, 0.15f), b.R(-0.3f, 0.3f)));
                            }
                        }
                        x = next;
                    }
                }
                for (int i = 0; i <= bays; i++)
                {
                    float c = -len * 0.5f + i * bay;
                    float half = i == 0 || i == bays ? 0.32f : 0.3f;
                    float x0 = Mathf.Max(-len * 0.5f, c - half), x1 = Mathf.Min(len * 0.5f, c + half);
                    if (!alongX) { x0 = Mathf.Max(x0, -len * 0.5f + Thick); x1 = Mathf.Min(x1, len * 0.5f - Thick); }
                    for (int f = 0; f < floors; f++) Broken(x0, x1, f * Storey, f == floors - 1 ? full + 0.55f : (f + 1) * Storey);
                }
                for (int i = 0; i < bays; i++)
                {
                    float c = -len * 0.5f + i * bay;
                    float x0 = c + (i == 0 ? 0.32f : 0.3f), x1 = c + bay - (i == bays - 1 ? 0.32f : 0.3f);
                    for (int f = 0; f < floors; f++)
                    {
                        float y = f * Storey, sill = y + 0.95f, lintel = y + 2.5f;
                        bool blown = b.R(0f, 1f) < damage * 0.2f;
                        bool door = f == 0 && b.R(0f, 1f) < 0.3f;
                        if (!blown && !door) Broken(x0, x1, y, sill);
                        else if (blown) Broken(x0, x0 + (x1 - x0) * b.R(0.1f, 0.35f), y, y + b.R(0.3f, 0.8f));
                        Broken(x0, x1, lintel, f == floors - 1 ? full + 0.55f : y + Storey);
                        if (TopAt((x0 + x1) * 0.5f) < lintel + 0.2f) continue;
                        float look = b.R(0f, 1f);
                        if (!blown && !door)
                        {
                            Piece(Deck, x0 - 0.1f, x1 + 0.1f, sill - 0.09f, sill, -0.07f, 0.1f);     // the sill stands out
                            if (look < 0.3f)
                            {
                                // what is left of the frame
                                Piece(Trim, x0, x0 + 0.06f, sill, lintel, 0.18f, 0.24f);
                                Piece(Trim, x1 - 0.06f, x1, sill, lintel, 0.18f, 0.24f);
                                Piece(Trim, x0, x1, lintel - 0.06f, lintel, 0.18f, 0.24f);
                                if (look < 0.18f) Piece(Trim, (x0 + x1) * 0.5f - 0.025f, (x0 + x1) * 0.5f + 0.025f, sill, lintel, 0.19f, 0.23f);
                            }
                            else if (look < 0.42f)
                                for (int k = 0; k < 4; k++)                                          // boarded up
                                    b.Box(Deck, P((x0 + x1) * 0.5f + b.R(-0.06f, 0.06f), sill + 0.2f + k * 0.38f + b.R(-0.04f, 0.04f), 0.14f),
                                        new Vector3((x1 - x0) * b.R(0.9f, 1.08f), 0.24f, 0.04f), turn * Quaternion.Euler(0f, 0f, b.R(-5f, 5f)));
                            // a run of dirt under the sill
                            for (int k = b.rng.Next(3); k > 0; k--)
                            {
                                float u = b.R(x0, x1 - 0.2f), w = b.R(0.06f, 0.24f), drop = b.R(0.3f, 0.9f);
                                b.Quad(Grime, P(u, sill - 0.1f - drop, -0.004f), P(u + 0.02f, sill - 0.09f, -0.004f), P(u + w, sill - 0.09f, -0.004f), P(u + w * 0.5f, sill - 0.1f - drop * b.R(0.7f, 1f), -0.004f));
                            }
                        }
                        // where it burned: a tongue of soot up the wall from the opening
                        if (b.R(0f, 1f) < 0.2f)
                        {
                            float lean = b.R(-0.3f, 0.3f);
                            float high = Mathf.Min(TopAt((x0 + x1) * 0.5f) - 0.3f - lintel, b.R(0.35f, 1.3f));
                            if (high > 0.15f)
                            {
                                const int Steps = 5;
                                var l = new float[Steps + 1];
                                var r = new float[Steps + 1];
                                for (int k = 0; k <= Steps; k++)
                                {
                                    float t = k / (float)Steps, pull = (x1 - x0) * 0.3f * t;
                                    l[k] = x0 + pull + lean * t + b.R(-0.22f, 0.22f);
                                    r[k] = Mathf.Max(l[k] + 0.08f, x1 - pull + lean * t + b.R(-0.22f, 0.22f));
                                }
                                for (int k = 0; k < Steps; k++)
                                {
                                    float ya = lintel + high * k / Steps, yb = lintel + high * (k + 1) / Steps;
                                    b.Quad(Soot, P(l[k], ya, -0.005f), P(l[k + 1], yb + b.R(-0.06f, 0.1f), -0.005f), P(r[k + 1], yb + b.R(-0.06f, 0.1f), -0.005f), P(r[k], ya, -0.005f));
                                }
                            }
                        }
                    }
                }
            }

            // ---- floors and roof, what is left of them, and a few walls across
            for (int f = 1; f <= floors; f++)
                for (int i = 0; i < bx; i++)
                    for (int j = 0; j < bz; j++)
                    {
                        float u = (i + 0.5f) / bx - 0.5f, w = (j + 0.5f) / bz - 0.5f, y = f * Storey;
                        if (Top(u, w) < y + 0.25f || b.R(0f, 1f) < damage * 0.22f) continue;
                        float cw = (wide - 2f * Thick) / bx, cd = (deep - 2f * Thick) / bz;
                        bool sag = b.R(0f, 1f) < damage * 0.18f;
                        b.Box(Deck, new Vector3(u * (wide - 2f * Thick), y - 0.12f - (sag ? 0.55f : 0f), w * (deep - 2f * Thick)),
                            new Vector3(cw + 0.02f, 0.22f, cd + 0.02f), sag ? Quaternion.Euler(b.R(-28f, 28f), 0f, b.R(-28f, 28f)) : Quaternion.identity, sag ? 0.12f : 0f);
                    }
            // a long wall down the middle and the stair core: the sky does not show through like through a cage
            for (int i = 0; i < bx; i++)
                for (int f = 0; f < floors; f++)
                {
                    float cw = (wide - 2f * Thick) / bx, x = -(wide - 2f * Thick) * 0.5f + (i + 0.5f) * cw;
                    float top = Mathf.Min((f + 1) * Storey - 0.22f, Top(x / wide, 0.05f) - 0.25f);
                    if (top < f * Storey + 0.4f) continue;
                    // a doorway in it
                    float gap = b.R(0.3f, 0.6f) * cw, side = b.rng.Next(2) == 0 ? -1f : 1f;
                    b.Box(Deck, new Vector3(x + side * gap * 0.5f, (f * Storey + top) * 0.5f, deep * 0.05f), new Vector3(cw - gap, top - f * Storey, 0.18f), Quaternion.identity);
                    if (top > f * Storey + 2.4f) b.Box(Deck, new Vector3(x - side * (cw - gap) * 0.5f, f * Storey + 2.55f, deep * 0.05f), new Vector3(gap, 0.5f, 0.18f), Quaternion.identity);
                }
            {
                float x = b.R(-0.2f, 0.2f) * wide, high = Mathf.Max(Storey, Top(x / wide, 0f) + b.R(-0.6f, 0.9f));
                b.Box(Skin, new Vector3(x, high * 0.5f, -deep * 0.12f), new Vector3(2.6f, high, 2.4f), Quaternion.identity, 0.02f);
            }
            for (int i = 1; i < bx; i += 1 + b.rng.Next(2))
                for (int f = 0; f < floors; f++)
                {
                    float x = -wide * 0.5f + i * wide / bx, z = b.R(-deep * 0.25f, deep * 0.25f);
                    float top = Mathf.Min((f + 1) * Storey - 0.22f, Top(x / wide, z / deep) - 0.2f);
                    if (top < f * Storey + 0.4f) continue;
                    b.Box(Deck, new Vector3(x, (f * Storey + top) * 0.5f, z), new Vector3(0.18f, top - f * Storey, deep * b.R(0.35f, 0.62f)), Quaternion.identity);
                }

            if (LR2BigDetail.On) RuinLife(b, wide, deep, floors, damage, Top);
            if (heap)
                for (int k = 0; k < (int)((wide + deep) * 3.2f); k++)
                {
                    int side = b.rng.Next(4);
                    float t = b.R(-0.5f, 0.5f), out_ = b.R(0f, 1f);
                    out_ *= out_;
                    var at = side < 2 ? new Vector3(t * wide, 0f, (side == 0 ? -1f : 1f) * (deep * 0.5f + out_ * 2.6f))
                        : new Vector3((side == 2 ? -1f : 1f) * (wide * 0.5f + out_ * 2.6f), 0f, t * deep);
                    float s = Mathf.Lerp(1.5f, 0.25f, out_) * b.R(0.5f, 1.2f);
                    at.y = Mathf.Lerp(0.55f, 0f, out_) * b.R(0f, 1.6f);
                    b.Slab(Heap, at, s, b.R(0.1f, 0.3f), s * b.R(0.5f, 0.9f), Quaternion.Euler(b.R(-35f, 35f), b.R(0f, 360f), b.R(-35f, 35f)));
                }
            return b.Make(name);
        }
    }
}
