using UnityEngine;
using Faces = LR2.World.Detail.DetailKit.Faces;

namespace LR2.World.Detail
{
    /// <summary>Carpentry for one level at a time, cheaper than the boards of the kit: used by crates, goods and furniture.</summary>
    internal static class DetailWood
    {
        /// <summary>Sawn piece with +z of <paramref name="q"/> as its face, length along x, width along y. <paramref name="jag"/>: how uneven its
        /// ends are; <paramref name="cut"/>: chamfer round the face. 2 to 20 triangles.</summary>
        public static void Plank(DetailSink s, int level, Vector3 c, Quaternion q, Vector3 size, int seed, float jag = 0f, float cut = 0f, Faces skip = Faces.Back)
        {
            if (!s.Level(level)) return;
            var r = new DetailRng(seed, 17);
            Vector3 h = size * 0.5f;
            Grain(s, seed, h.x, h.y, size.z, false);
            float l0 = -h.x + jag * r.Next(), l1 = -h.x + jag * r.Next(), r0 = h.x - jag * r.Next(), r1 = h.x - jag * r.Next();
            bool L = (skip & Faces.Left) == 0, R = (skip & Faces.Right) == 0, B = (skip & Faces.Bottom) == 0, T = (skip & Faces.Top) == 0;
            float cl = L ? cut : 0f, cr = R ? cut : 0f, cb = B ? cut : 0f, ct = T ? cut : 0f;
            Vector3 a = new Vector3(l0, -h.y, h.z), b = new Vector3(r0, -h.y, h.z), d = new Vector3(r1, h.y, h.z), e = new Vector3(l1, h.y, h.z);
            Vector3 fa = a + new Vector3(cl, cb, 0f), fb = b + new Vector3(-cr, cb, 0f), fd = d + new Vector3(-cr, -ct, 0f), fe = e + new Vector3(cl, -ct, 0f), dn = new Vector3(0f, 0f, -cut);
            Vector3 deep = new Vector3(0f, 0f, -size.z);
            if ((skip & Faces.Front) == 0) Face(fa, fb, fd, fe, Vector3.forward);
            if ((skip & Faces.Back) == 0) Face(a + deep, b + deep, d + deep, e + deep, Vector3.back);
            Side(B, a, b, fa, fb, Vector3.down); Side(T, d, e, fd, fe, Vector3.up); Side(R, b, d, fb, fd, Vector3.right); Side(L, e, a, fe, fa, Vector3.left);

            void Side(bool on, Vector3 p, Vector3 o, Vector3 fp, Vector3 fo, Vector3 n)
            {
                if (!on) return;
                bool c2 = cut > 0f && (skip & Faces.Front) == 0;
                Vector3 lo = c2 ? dn : Vector3.zero;
                Face(p + deep, o + deep, o + lo, p + lo, n);
                if (c2) Face(p + dn, o + dn, fo, fp, n + Vector3.forward);
            }
            void Face(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 n) => s.Q(V(p0, n), V(p1, n), V(p2, n), V(p3, n));
            int V(Vector3 p, Vector3 n)
            {
                // the picture goes round the edge
                float w = h.z - p.z;
                Vector2 uv = Mathf.Abs(n.z) > 0.9f ? new Vector2(p.x, p.y) : new Vector2(p.x + (Mathf.Abs(n.x) > 0.5f ? n.x * w : 0f), p.y + (Mathf.Abs(n.y) > 0.5f ? Mathf.Sign(n.y) * w : 0f));
                return s.V(c + q * p, q * n, uv);
            }
        }

        /// <summary>As the grain of the kit, but a raw crate takes a stretch of the plank picture with no painted nail and no joint in it.
        /// <paramref name="mid"/>: middle of the piece along x, for outlines that are not centred.</summary>
        public static void Grain(DetailSink s, int seed, float halfLength, float halfWidth, float thick, bool alongY, float mid = 0f)
        {
            if (s.MatNow != DetailMat.Wood || s.Host == null || s.Host.Kind != HostKind.Crate) { DetailKit.Grain(s, seed, halfLength, halfWidth, thick, alongY); return; }
            Clean(s, seed, mid - halfLength - thick, mid + halfLength + thick, -halfWidth - thick, halfWidth + thick, alongY);
        }

        /// <summary>Lays the clean stretch of one row of the pallet plank picture over x0..x1 and y0..y1. Row 5 has a joint there.</summary>
        public static void Clean(DetailSink s, int seed, float x0, float x1, float y0, float y1, bool alongY = false)
        {
            var r = new DetailRng(seed, 91);
            int row = r.Int(0, 7);
            if (row > 4) row++;
            float u0 = 0.52f, u1 = 0.74f, v0 = 1f - (row + 0.9f) / 8f, v1 = 1f - (row + 0.1f) / 8f;
            if (r.Chance(0.5f)) { float t = u0; u0 = u1; u1 = t; }
            var scale = new Vector2((u1 - u0) / (x1 - x0), (v1 - v0) / (y1 - y0));
            s.Uv(scale, new Vector2(u0 - scale.x * x0, v0 - scale.y * y0), alongY);
        }

        /// <summary>One clean point of the pallet plank picture, for small raw parts whose points are not centred.</summary>
        public static void Bare(DetailSink s) => s.Uv(Vector2.zero, new Vector2(0.63f, 0.9375f));

        /// <summary>Flat head of a nail or screw, a hair over the surface.</summary>
        public static void Nail(DetailSink s, Vector3 at, Quaternion q, float d)
        {
            Vector3 x = q * Vector3.right * (d * 0.5f), y = q * Vector3.up * (d * 0.5f), n = q * Vector3.forward, p = at + n * 0.0007f;
            s.Q(s.V(p - x - y * 0.6f, n, new Vector2(0f, 0f)), s.V(p + x * 0.6f - y, n, new Vector2(d, 0f)), s.V(p + x + y * 0.6f, n, new Vector2(d, d)), s.V(p - x * 0.6f + y, n, new Vector2(0f, d)));
        }

        /// <summary>All points the same picture place: the black joint between two planks, for what lies in the dark behind the boards.</summary>
        public static void Dark(DetailSink s, bool crate) => s.Uv(Vector2.zero, crate ? new Vector2(0.3f, 0.7495f) : new Vector2(0.55f, 0.8745f));

        // strokes of a stencil sign: top, middle, bottom, left up, right up, left low, right low, centre up, centre low
        private static int Strokes(char c)
        {
            switch (c)
            {
                case '0': case 'O': case 'D': return 0b001111101;
                case '1': case 'I': return 0b110000000;
                case '2': case 'Z': return 0b000110111;
                case '3': return 0b001010111;
                case '4': return 0b001011010;
                case '5': case 'S': return 0b001001111;
                case '6': case 'G': return 0b001101111;
                case '7': return 0b001010001;
                case '8': case 'B': return 0b001111111;
                case '9': return 0b001011111;
                case 'A': case 'R': return 0b001111011;
                case 'C': return 0b000101101;
                case 'E': return 0b000101111;
                case 'F': return 0b000101011;
                case 'H': case 'X': return 0b001111010;
                case 'L': return 0b000101100;
                case 'N': case 'M': return 0b001111001;
                case 'P': return 0b000111011;
                case 'T': return 0b110000001;
                case 'U': return 0b001111100;
                case '-': return 0b000000010;
                default: return 0;
            }
        }

        /// <summary>Painted letters, 2 triangles a stroke, with the bridges of a stencil. <paramref name="at"/>: left end of the foot line on the surface,
        /// as the reader sees it; +z of <paramref name="q"/> points at the reader.</summary>
        public static void Stencil(DetailSink s, string text, Vector3 at, Quaternion q, float height)
        {
            float w = height * 0.56f, t = height * 0.15f, step = height * 0.74f, g = t * 0.22f, m = height * 0.5f;
            Vector3 n = q * Vector3.forward;
            for (int i = 0; i < text.Length; i++)
            {
                int k = Strokes(text[i]);
                float x = i * step;
                if ((k & 1) != 0) { float side = (k & 24) == 0 ? 0f : t + g; Bar(x + side, x + w - side, height - t, height); }
                if ((k & 2) != 0) Bar(x + t + g, x + w - t - g, m - t * 0.5f, m + t * 0.5f);
                if ((k & 4) != 0) Bar(x + t + g, x + w - t - g, 0f, t);
                // the outer corners of the letter are cut at 45 degrees
                if ((k & 8) != 0) Bar(x, x + t, m + g, height, tl: t);
                if ((k & 16) != 0) Bar(x + w - t, x + w, m + g, height, tr: t);
                if ((k & 32) != 0) Bar(x, x + t, 0f, m - g, bl: t);
                if ((k & 64) != 0) Bar(x + w - t, x + w, 0f, m - g, br: t);
                if ((k & 128) != 0) Bar(x + (w - t) * 0.5f, x + (w + t) * 0.5f, m + g, height - ((k & 1) != 0 ? t + g : 0f));
                if ((k & 256) != 0) Bar(x + (w - t) * 0.5f, x + (w + t) * 0.5f, 0f, m - g);
            }
            void Bar(float x0, float x1, float y0, float y1, float bl = 0f, float br = 0f, float tr = 0f, float tl = 0f)
            {
                int P(float x, float y) => s.V(at + q * new Vector3(-x, y, 0.0006f), n, new Vector2(x, y));
                s.Q(P(x0, y0 + bl), P(x1, y0 + br), P(x1, y1 - tr), P(x0, y1 - tl));
            }
        }
        /// <summary>Width of the letters for a height of 1.</summary>
        public static float StencilWidth(string text) => text.Length * 0.74f - 0.18f;
    }
}
