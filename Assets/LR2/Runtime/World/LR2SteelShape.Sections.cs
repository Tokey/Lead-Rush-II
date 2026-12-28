using UnityEngine;

namespace LR2.World
{
    /// <summary>B420: the sections real steelwork is made of, with eased edges that catch the light: angles, channels, round rods,
    /// bolt and rivet heads, gusset plates. Same rules as the rest of the class: closed parts, texture coordinates in metres.</summary>
    internal sealed partial class LR2SteelShape
    {
        internal static bool Fine => LR2BigDetail.On;

        /// <summary>A flat triangle seen from the side <paramref name="n"/> points to, with its own normals if given.</summary>
        public void Tri(int part, Vector3 a, Vector3 b, Vector3 c, Vector3 n)
        {
            Vector3 t = (b - a).normalized;
            Vert(a, n, t, new Vector2(Vector3.Dot(a, t), a.y));
            Vert(b, n, t, new Vector2(Vector3.Dot(b, t), b.y));
            Vert(c, n, t, new Vector2(Vector3.Dot(c, t), c.y));
            int k = V.Count - 3;
            bool right = Vector3.Dot(Vector3.Cross(b - a, c - a), n) >= 0f;
            Part[part].Add(k); Part[part].Add(right ? k + 1 : k + 2); Part[part].Add(right ? k + 2 : k + 1);
        }

        /// <summary>A level triangle whose picture lies on it from above (the floor of a basin), not along its height.</summary>
        public void Level(int part, Vector3 a, Vector3 b, Vector3 c)
        {
            Vert(a, Vector3.up, Vector3.right, new Vector2(a.x, a.z));
            Vert(b, Vector3.up, Vector3.right, new Vector2(b.x, b.z));
            Vert(c, Vector3.up, Vector3.right, new Vector2(c.x, c.z));
            int k = V.Count - 3;
            bool right = Vector3.Dot(Vector3.Cross(b - a, c - a), Vector3.up) >= 0f;
            Part[part].Add(k); Part[part].Add(right ? k + 1 : k + 2); Part[part].Add(right ? k + 2 : k + 1);
        }

        private int Vert(Vector3 p, Vector3 n, Vector3 t, Vector2 uv)
        {
            V.Add(p); N.Add(n); Uv.Add(uv);
            // the second direction of the picture runs up the surface
            T.Add(new Vector4(t.x, t.y, t.z, Vector3.Dot(Vector3.Cross(n, t), Vector3.up) >= 0f ? 1f : -1f));
            return V.Count - 1;
        }

        /// <summary>Four corners with their own normals and places in the picture, seen from the side the normals point to.</summary>
        public void Patch(int part, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Vector3 ta, Vector3 tb)
        {
            int k = Vert(a, na, ta, ua);
            Vert(b, nb, tb, ub); Vert(c, nc, tb, uc); Vert(d, nd, ta, ud);
            var into = Part[part];
            if (Vector3.Dot(Vector3.Cross(b - a, c - a) + Vector3.Cross(c - a, d - a), na + nc) >= 0f) { into.Add(k); into.Add(k + 1); into.Add(k + 2); into.Add(k); into.Add(k + 2); into.Add(k + 3); }
            else { into.Add(k); into.Add(k + 2); into.Add(k + 1); into.Add(k); into.Add(k + 3); into.Add(k + 2); }
        }

        /// <summary>A box whose twelve edges are eased by <paramref name="e"/>: each catches the light as a bright line.</summary>
        public void Eased(int part, Vector3 c, Vector3 size, Quaternion q, float e)
        {
            Vector3 h = size * 0.5f;
            var ax = new[] { q * Vector3.right, q * Vector3.up, q * Vector3.forward };
            Vector3 P(int i, int j, int k, int full) =>     // a corner, on the face across axis "full"
                c + ax[0] * (i * (h.x - (full == 0 ? 0f : e))) + ax[1] * (j * (h.y - (full == 1 ? 0f : e))) + ax[2] * (k * (h.z - (full == 2 ? 0f : e)));
            for (int f = -1; f <= 1; f += 2)
            {
                Quad(part, P(f, -1, -1, 0), P(f, 1, -1, 0), P(f, 1, 1, 0), P(f, -1, 1, 0), ax[0] * f);
                Quad(part, P(-1, f, -1, 1), P(1, f, -1, 1), P(1, f, 1, 1), P(-1, f, 1, 1), ax[1] * f);
                Quad(part, P(-1, -1, f, 2), P(1, -1, f, 2), P(1, 1, f, 2), P(-1, 1, f, 2), ax[2] * f);
            }
            void Edge(Vector3 a, Vector3 b, Vector3 cc, Vector3 d, Vector3 n0, Vector3 n1)     // a, b on the face of n0, cc, d on that of n1
            {
                Vector3 t = (b - a).normalized;
                Patch(part, a, b, cc, d, n0, n0, n1, n1, new Vector2(Vector3.Dot(a, t), a.y), new Vector2(Vector3.Dot(b, t), b.y), new Vector2(Vector3.Dot(cc, t), cc.y + e), new Vector2(Vector3.Dot(d, t), d.y + e), t, t);
            }
            for (int i = -1; i <= 1; i += 2)
                for (int j = -1; j <= 1; j += 2)
                {
                    Edge(P(i, j, -1, 0), P(i, j, 1, 0), P(i, j, 1, 1), P(i, j, -1, 1), ax[0] * i, ax[1] * j);
                    Edge(P(i, -1, j, 0), P(i, 1, j, 0), P(i, 1, j, 2), P(i, -1, j, 2), ax[0] * i, ax[2] * j);
                    Edge(P(-1, i, j, 1), P(1, i, j, 1), P(1, i, j, 2), P(-1, i, j, 2), ax[1] * i, ax[2] * j);
                    for (int k = -1; k <= 1; k += 2) Tri(part, P(i, j, k, 0), P(i, j, k, 1), P(i, j, k, 2), (ax[0] * i + ax[1] * j + ax[2] * k).normalized);
                }
        }

        /// <summary>A flat strip from a to b: <paramref name="wide"/> across <paramref name="across"/>, <paramref name="thick"/> the other way.</summary>
        public void Flat(int part, Vector3 a, Vector3 b, Vector3 across, float wide, float thick)
        {
            Vector3 d = b - a;
            float l = d.magnitude;
            if (l < 1e-3f) return;
            d /= l;
            Vector3 u = (across - d * Vector3.Dot(across, d)).normalized;
            if (u.sqrMagnitude < 0.5f) u = Vector3.Cross(Mathf.Abs(d.y) > 0.9f ? Vector3.forward : Vector3.up, d).normalized;
            Sides(part, (a + b) * 0.5f, u * (wide * 0.5f), Vector3.Cross(d, u) * (thick * 0.5f), d * (l * 0.5f));
        }

        /// <summary>An angle iron along a-b: two flanges from the corner line, one towards <paramref name="p"/>, one towards <paramref name="q"/>.</summary>
        public void Angle(int part, Vector3 a, Vector3 b, Vector3 p, Vector3 q, float leg, float thick)
        {
            p = p.normalized; q = q.normalized;
            Flat(part, a + p * (leg * 0.5f), b + p * (leg * 0.5f), p, leg, thick);
            Flat(part, a + q * (leg * 0.5f + thick * 0.5f), b + q * (leg * 0.5f + thick * 0.5f), q, leg - thick, thick);
        }

        /// <summary>A channel along a-b: a web standing along <paramref name="up"/> and two flanges towards <paramref name="out_"/>.</summary>
        public void Channel(int part, Vector3 a, Vector3 b, Vector3 up, Vector3 out_, float deep, float flange, float thick)
        {
            up = up.normalized; out_ = out_.normalized;
            Flat(part, a, b, up, deep, thick);
            for (int e = -1; e <= 1; e += 2)
            {
                Vector3 at = up * (e * (deep - thick) * 0.5f) + out_ * (flange * 0.5f);
                Flat(part, a + at, b + at, out_, flange, thick);
            }
        }

        /// <summary>A round rod or pipe, lit round.</summary>
        public void Rod(int part, Vector3 a, Vector3 b, float r, int sides = 6)
        {
            Vector3 d = b - a;
            if (d.sqrMagnitude < 1e-6f) return;
            Vector3 ax = d.normalized, u = Vector3.Cross(Mathf.Abs(ax.y) > 0.9f ? Vector3.forward : Vector3.up, ax).normalized, v = Vector3.Cross(ax, u);
            float l = d.magnitude;
            for (int i = 0; i < sides; i++)
            {
                float g0 = i * Mathf.PI * 2f / sides, g1 = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 n0 = u * Mathf.Cos(g0) + v * Mathf.Sin(g0), n1 = u * Mathf.Cos(g1) + v * Mathf.Sin(g1);
                Patch(part, a + n0 * r, a + n1 * r, b + n1 * r, b + n0 * r, n0, n1, n1, n0,
                    new Vector2(g0 * r, a.y), new Vector2(g1 * r, a.y), new Vector2(g1 * r, a.y + l), new Vector2(g0 * r, a.y + l),
                    Vector3.Cross(ax, n0), Vector3.Cross(ax, n1));
            }
        }

        /// <summary>The head of a bolt or rivet standing on a surface.</summary>
        public void Stud(int part, Vector3 at, Vector3 n, float r, float high, int sides = 5)
        {
            n = n.normalized;
            Vector3 u = Vector3.Cross(Mathf.Abs(n.y) > 0.9f ? Vector3.forward : Vector3.up, n).normalized, v = Vector3.Cross(n, u), top = at + n * high;
            for (int i = 0; i < sides; i++)
            {
                float g0 = i * Mathf.PI * 2f / sides, g1 = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 a = u * Mathf.Cos(g0) + v * Mathf.Sin(g0), b = u * Mathf.Cos(g1) + v * Mathf.Sin(g1);
                Vector3 m = (a + b).normalized;
                Quad(part, at + a * r, at + b * r, top + b * (r * 0.6f), top + a * (r * 0.6f), (m * 0.8f + n * 0.6f).normalized);
                Tri(part, top, top + a * (r * 0.6f), top + b * (r * 0.6f), n);
            }
        }

        /// <summary>A gusset plate in the plane of <paramref name="u"/> and <paramref name="v"/> with its bolts on both sides.</summary>
        public void Gusset(int part, Vector3 c, Vector3 u, Vector3 v, float wide, float high, float thick = 0.016f)
        {
            u = u.normalized; v = (v - u * Vector3.Dot(v, u)).normalized;
            Vector3 n = Vector3.Cross(u, v);
            Sides(part, c, u * (wide * 0.5f), v * (high * 0.5f), n * (thick * 0.5f));
            for (int i = -1; i <= 1; i += 2)
                for (int j = -1; j <= 1; j += 2)
                    for (int f = -1; f <= 1; f += 2)
                        Stud(part, c + u * (i * wide * 0.32f) + v * (j * high * 0.32f) + n * (f * thick * 0.5f), n * f, Mathf.Min(0.022f, wide * 0.08f), 0.016f);
        }

        /// <summary>A girder as steel builders put one up: four angle irons, flat braces, a bolted plate at every joint.</summary>
        private void Girder(int part, Vector3 a, Vector3 b, float w, float d, int panels, float chord, float brace, Vector3 upHint, float torn)
        {
            Vector3 ax = (b - a).normalized, side = Vector3.Cross(upHint, ax).normalized, up = Vector3.Cross(ax, side).normalized;
            var o = new Vector3[4];
            for (int k = 0; k < 4; k++)
            {
                float x = k == 0 || k == 3 ? 1f : -1f, y = k < 2 ? 1f : -1f;
                o[k] = side * (x * w * 0.5f) + up * (y * d * 0.5f);
                Vector3 corner = o[k] + side * (x * chord * 0.5f) + up * (y * chord * 0.5f);
                // the torn ends bend away, each its own way
                Vector3 bend = o[k].normalized * (torn * 0.7f);
                Angle(part, a + corner, b + corner, -side * x, -up * y, chord * 1.35f, chord * 0.16f);
                if (torn > 0f)
                {
                    Flat(part, a + corner, a + corner - ax * torn + bend, side, chord, chord * 0.16f);
                    Flat(part, b + corner, b + corner + ax * torn - bend * 0.5f, up, chord, chord * 0.16f);
                }
            }
            float plate = Mathf.Min(0.34f, Mathf.Min(w, d) * 0.26f), length = (b - a).magnitude;
            for (int i = 0; i <= panels; i++)
            {
                Vector3 p0 = Vector3.Lerp(a, b, i / (float)panels);
                Vector3 p1 = Vector3.Lerp(a, b, Mathf.Min(i + 1, panels) / (float)panels);
                for (int k = 0; k < 4; k++)
                {
                    int k2 = (k + 1) % 4;
                    Vector3 face = (o[k] + o[k2]).normalized, along = (o[k2] - o[k]).normalized, lift = face * (chord * 0.55f);
                    Flat(part, p0 + o[k] + lift, p0 + o[k2] + lift, ax, brace * 1.5f, brace * 0.3f);
                    Vector3 to = i == 0 ? ax : i == panels ? -ax : Vector3.zero;
                    Vector3 shift = to * (plate * 0.42f);
                    Gusset(part, p0 + o[k] + along * (plate * 0.38f) + shift + face * (chord * 0.62f), along, ax, plate, plate * 1.15f, 0.012f);
                    Gusset(part, p0 + o[k2] - along * (plate * 0.38f) + shift + face * (chord * 0.62f), along, ax, plate, plate * 1.15f, 0.012f);
                    if (i == panels) continue;
                    Vector3 from = (i & 1) == 0 ? p0 + o[k] : p0 + o[k2], end = (i & 1) == 0 ? p1 + o[k2] : p1 + o[k];
                    // one diagonal in nine is shot away and hangs from its lower bolt
                    int roll = Mathf.Abs(Mathf.RoundToInt(from.x * 13.7f + from.y * 7.1f + end.z * 5.3f + k * 3f));
                    if (roll % 9 == 0 && length > 4f) end = from + (Vector3.down * 0.75f + face * 0.25f + along * 0.2f).normalized * ((end - from).magnitude * 0.62f);
                    Flat(part, from + face * (chord * 0.78f), end + face * (chord * 0.78f), Vector3.Cross(face, end - from), brace * 1.5f, brace * 0.3f);
                }
            }
        }
    }
}
