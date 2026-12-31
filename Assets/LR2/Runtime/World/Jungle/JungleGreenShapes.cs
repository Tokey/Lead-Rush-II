using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>Mesh under construction for plants: curved and folded leaves, bent tubes, cards.</summary>
    public sealed class GreenMesh
    {
        public readonly List<Vector3> v = new List<Vector3>(2048), n = new List<Vector3>(2048);
        public readonly List<Vector2> uv = new List<Vector2>(2048);
        public readonly List<int> t = new List<int>(4096);

        public void Clear() { v.Clear(); n.Clear(); uv.Clear(); t.Clear(); }
        public int Tris => t.Count / 3;

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }

        private void Vert(Vector3 p, Vector3 normal, float u, float w)
        {
            v.Add(p); n.Add(normal); uv.Add(new Vector2(u, w));
        }

        private void Strip(int first, int rows, int cols)
        {
            for (int r = 0; r < rows - 1; r++)
                for (int k = 0; k < cols - 1; k++)
                {
                    int i = first + r * cols + k;
                    t.Add(i); t.Add(i + cols); t.Add(i + 1);
                    t.Add(i + 1); t.Add(i + cols); t.Add(i + cols + 1);
                }
        }

        /// <summary>
        /// A leaf from its stalk: the midrib leaves along <paramref name="dir"/>, bends down by <paramref name="droop"/> (radians over the
        /// whole length), and the two halves stand up from it by <paramref name="fold"/>. Three points across, the outline is in the sheet.
        /// </summary>
        public void Blade(Vector3 root, Vector3 dir, float length, float width, float droop, float fold, int segs, Leaf cell, float twist = 0f, bool flat = false)
        {
            var r = JungleGreenAtlas.Uv(cell);
            dir.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            if (side.sqrMagnitude < 0.001f) side = Vector3.right;
            side.Normalize();
            if (twist != 0f) side = Quaternion.AngleAxis(twist, dir) * side;
            int first = v.Count, cols = flat ? 2 : 3;
            Vector3 p = root, d = dir;
            float step = length / segs;
            for (int i = 0; i <= segs; i++)
            {
                float s = i / (float)segs;
                Vector3 up = Vector3.Cross(d, side).normalized;
                if (up.y < 0f) up = -up;
                // lit mostly as part of the crown: the normal leans up, or half of all leaves are black
                Vector3 nm = (up + Vector3.up * 0.55f).normalized;
                float half = width * 0.5f;
                Vector3 lift = up * (fold * half);
                if (cols == 3)
                {
                    Vert(p - side * half + lift, (nm - side * fold * 0.4f).normalized, r.xMin, r.yMin + r.height * s);
                    Vert(p, nm, r.center.x, r.yMin + r.height * s);
                    Vert(p + side * half + lift, (nm + side * fold * 0.4f).normalized, r.xMax, r.yMin + r.height * s);
                }
                else
                {
                    Vert(p - side * half, nm, r.xMin, r.yMin + r.height * s);
                    Vert(p + side * half, nm, r.xMax, r.yMin + r.height * s);
                }
                if (i == segs) break;
                p += d * step;
                d = Vector3.RotateTowards(d, Vector3.down, droop / segs, 0f);
            }
            Strip(first, segs + 1, cols);
        }

        /// <summary>A bent stem through the points; atlas cell repeated along every segment, or metres in UV for bark materials.</summary>
        public void Tube(IList<Vector3> pts, float r0, float r1, int sides, Leaf? cell, float uRange = 1f)
        {
            float along = 0f;
            Vector3 side = Vector3.right;
            var rect = cell.HasValue ? JungleGreenAtlas.Uv(cell.Value) : default;
            for (int i = 0; i < pts.Count - 1; i++)
            {
                Vector3 a = pts[i], b = pts[i + 1];
                float len = (b - a).magnitude;
                int first = v.Count;
                for (int e = 0; e < 2; e++)
                {
                    int k = i + e;
                    Vector3 d = (pts[Mathf.Min(pts.Count - 1, k + 1)] - pts[Mathf.Max(0, k - 1)]).normalized;
                    Vector3 x = Vector3.Cross(d, Vector3.forward);
                    if (x.sqrMagnitude < 0.05f) x = Vector3.Cross(d, Vector3.right);
                    x.Normalize();
                    Vector3 z = Vector3.Cross(x, d);
                    float rad = Mathf.Lerp(r0, r1, k / (float)(pts.Count - 1));
                    float round = Mathf.PI * 2f * (r0 + r1) * 0.5f;
                    for (int s = 0; s <= sides; s++)
                    {
                        float an = s / (float)sides * Mathf.PI * 2f;
                        Vector3 o = x * Mathf.Cos(an) + z * Mathf.Sin(an);
                        if (cell.HasValue) Vert(pts[k] + o * rad, o, rect.xMin + rect.width * s / sides * uRange, e == 0 ? rect.yMin : rect.yMax);
                        else Vert(pts[k] + o * rad, o, s / (float)sides * round, along + e * len);
                    }
                }
                Strip(first, 2, sides + 1);
                along += len;
            }
        }

        /// <summary>
        /// A thick trunk near the eye: ridges and furrows in the shape itself, the bark cell mirrored round and along it so no seam shows.
        /// </summary>
        public void Trunk(IList<Vector3> pts, float r0, float r1, int sides, float ridge, int seed, float tile = 0.9f)
        {
            var rect = JungleGreenAtlas.Uv(Leaf.Bark);
            var path = new List<Vector3> { pts[0] };
            for (int i = 0; i < pts.Count - 1; i++)
            {
                int cuts = Mathf.Max(1, Mathf.CeilToInt((pts[i + 1] - pts[i]).magnitude / tile));
                for (int k = 1; k <= cuts; k++) path.Add(Vector3.Lerp(pts[i], pts[i + 1], k / (float)cuts));
            }
            var g = new System.Random(seed);
            var flute = new float[sides];
            for (int s = 0; s < sides; s++) flute[s] = (s % 2 == 0 ? ridge : -ridge) * (0.4f + (float)g.NextDouble());
            int first = v.Count;
            for (int i = 0; i < path.Count; i++)
            {
                Vector3 d = (path[Mathf.Min(path.Count - 1, i + 1)] - path[Mathf.Max(0, i - 1)]).normalized;
                Vector3 x = Vector3.Cross(d, Vector3.forward);
                if (x.sqrMagnitude < 0.05f) x = Vector3.Cross(d, Vector3.right);
                x.Normalize();
                Vector3 z = Vector3.Cross(x, d);
                float rad = Mathf.Lerp(r0, r1, i / (float)(path.Count - 1));
                for (int s = 0; s <= sides; s++)
                {
                    int k = s % sides;
                    float an = s / (float)sides * Mathf.PI * 2f;
                    Vector3 o = x * Mathf.Cos(an) + z * Mathf.Sin(an);
                    Vector3 o2 = x * -Mathf.Sin(an) + z * Mathf.Cos(an);
                    float rr = rad * (1f + flute[k] + ((float)g.NextDouble() - 0.5f) * ridge * 0.7f);
                    // the normal tips to the side on the flanks of a ridge
                    Vector3 nm = (o + o2 * (flute[(k + sides - 1) % sides] - flute[(k + 1) % sides]) * 2.2f).normalized;
                    float u = Mathf.PingPong(s / 4f, 1f);
                    Vert(path[i] + o * rr, nm, rect.xMin + rect.width * u, i % 2 == 0 ? rect.yMin : rect.yMax);
                }
            }
            Strip(first, path.Count, sides + 1);
        }

        /// <summary>A bent card of a leaf spray, facing <paramref name="face"/>; the normals lean out and up, so a crown reads as a ball.</summary>
        public void Card(Vector3 centre, Vector3 face, float w, float h, float roll, Vector3 outward, Leaf cell, bool bent)
        {
            var r = JungleGreenAtlas.Uv(cell);
            var q = Quaternion.LookRotation(face.normalized, Mathf.Abs(face.normalized.y) > 0.95f ? Vector3.forward : Vector3.up) * Quaternion.Euler(0f, 0f, roll);
            Vector3 x = q * Vector3.right * (w * 0.5f), y = q * Vector3.up * (h * 0.5f), z = face.normalized;
            Vector3 nm = (outward.normalized + Vector3.up * 0.7f).normalized;
            int first = v.Count, cells = bent ? 2 : 1;
            for (int j = 0; j <= cells; j++)
                for (int i = 0; i <= cells; i++)
                {
                    float a = i / (float)cells, b = j / (float)cells;
                    float bow = bent ? (0.25f - (a - 0.5f) * (a - 0.5f) - (b - 0.5f) * (b - 0.5f)) * w * 0.55f : 0f;
                    Vert(centre + x * (a * 2f - 1f) + y * (b * 2f - 1f) + z * bow, nm, r.xMin + r.width * a, r.yMin + r.height * b);
                }
            Strip(first, cells + 1, cells + 1);
        }

        /// <summary>A lumpy low dome (moss, a mushroom cap).</summary>
        public void Dome(Vector3 at, float rx, float ry, float rz, int sides, int rings, Leaf cell, System.Random rng)
        {
            var r = JungleGreenAtlas.Uv(cell);
            int first = v.Count;
            for (int j = 0; j <= rings; j++)
            {
                float phi = j / (float)rings * Mathf.PI * 0.5f;
                for (int i = 0; i <= sides; i++)
                {
                    float th = i / (float)sides * Mathf.PI * 2f;
                    float k = 1f + (j == 0 || j == rings || i == sides || i == 0 ? 0f : ((float)rng.NextDouble() - 0.5f) * 0.45f);
                    var o = new Vector3(Mathf.Cos(th) * Mathf.Cos(phi), Mathf.Sin(phi), Mathf.Sin(th) * Mathf.Cos(phi));
                    Vert(at + new Vector3(o.x * rx * k, o.y * ry * k, o.z * rz * k), o, r.xMin + r.width * i / sides, r.yMin + r.height * j / rings);
                }
            }
            Strip(first, rings + 1, sides + 1);
        }

        /// <summary>Points of a stem that leaves <paramref name="from"/> along dir and bends toward <paramref name="toward"/>.</summary>
        public static Vector3[] Arc(Vector3 from, Vector3 dir, float length, Vector3 toward, float bend, int segs)
        {
            var p = new Vector3[segs + 1];
            p[0] = from;
            Vector3 d = dir.normalized;
            for (int i = 1; i <= segs; i++)
            {
                p[i] = p[i - 1] + d * (length / segs);
                d = Vector3.RotateTowards(d, toward, bend / segs, 0f);
            }
            return p;
        }
    }
}
