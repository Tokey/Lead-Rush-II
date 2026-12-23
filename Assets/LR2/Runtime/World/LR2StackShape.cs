using UnityEngine;

namespace LR2.World
{
    /// <summary>
    /// 12-22: the shapes of <see cref="LR2OldStack"/>: a round brick shaft of four sections, each of them whole, broken as it lies on the
    /// ground, or in pieces, and the hole it makes in a flat roof. Numbers only (checked outside the game: closed, facing outwards).
    /// </summary>
    internal static class LR2StackShape
    {
        public const int Sections = 4, Around = 28, Up = 14, PieceCount = 11;
        public const float SectionHeight = 2.75f, Height = Sections * SectionHeight, Thick = 0.24f, FootRadius = 0.96f, TopRadius = 0.76f;
        private const int Seed = 4711;
        /// <summary>The bricks are 24 cm long: the way round is a whole number of them.</summary>
        private const float Girth = 22 * 0.24f;
        /// <summary>Where it breaks, it breaks between bricks: half bricks of 12 cm round the shaft, courses of 7.6 cm (7.1 and the joint).</summary>
        private const int Halves = 44, Courses = 36;

        public static float RadiusAt(float y) => Mathf.Lerp(FootRadius, TopRadius, Mathf.Clamp01(y / Height));
        public static float RadiusOf(int section) => RadiusAt((section + 0.5f) * SectionHeight);

        /// <summary>Corner of the shaft's grid; y from the shaft's foot. The same for the whole shaft and all its pieces.</summary>
        private static LR2ShellMesh.Node Corner(int i, int row)
        {
            int ii = i % Around;
            float a = i + (LR2ShellMesh.Rnd(ii, row, Seed) - 0.5f) * 0.62f, y = row + (LR2ShellMesh.Rnd(ii, row, Seed + 1) - 0.5f) * 0.62f;
            // the joint between two sections breaks along a wavy line, a few courses up and down
            if (row % Up == 0) y += (LR2ShellMesh.Rnd(ii / 3, row, Seed + 2) - 0.5f) * 1.1f;
            if (row <= 0) y = 0f;
            else if (row >= Up * Sections) y = Up * Sections;
            y *= SectionHeight / Up;
            float t = a * Mathf.PI * 2f / Around, r = RadiusAt(y);
            var n = new Vector3(Mathf.Cos(t), 0f, Mathf.Sin(t));
            return new LR2ShellMesh.Node
            {
                outer = n * r + Vector3.up * y, inner = n * (r - Thick) + Vector3.up * y,
                normal = new Vector3(n.x, (FootRadius - TopRadius) / Height, n.z).normalized,
                // the seam is at a = 0; column "Around" is the same corner with the whole girth added
                uv = new Vector2(a / Around * Girth, y)
            };
        }

        /// <summary>Corner of the brickwork: no wobble, only the tilt of single bricks.</summary>
        private static LR2ShellMesh.Node Joint(int i, int row)
        {
            float t = i * Mathf.PI * 2f / Halves, y = row * SectionHeight / Courses, r = RadiusAt(y) + (LR2ShellMesh.Rnd(i % Halves, row, Seed + 3) - 0.5f) * 0.006f;
            var n = new Vector3(Mathf.Cos(t), 0f, Mathf.Sin(t));
            return new LR2ShellMesh.Node
            {
                outer = n * r + Vector3.up * y, inner = n * (r - Thick) + Vector3.up * y,
                normal = new Vector3(n.x, (FootRadius - TopRadius) / Height, n.z).normalized, uv = new Vector2(i / (float)Halves * Girth, y)
            };
        }

        /// <summary>The half brick at which the whole brick begins that this cell belongs to: every second course is half a brick further.</summary>
        private static int BrickOf(int i, int j) => ((i + (j & 1)) >> 1 << 1) - (j & 1);

        private static Vector3 Middle(int section) => Vector3.up * ((section + 0.5f) * SectionHeight);

        /// <summary>One section; its own middle is the origin, y along the shaft. The broken one has lost bites at both ends and has a hole
        /// in its flank, round the direction <paramref name="hole"/> (radians, 0 along x, a quarter turn along z).</summary>
        public static LR2ShellMesh Section(int section, bool broken, float hole = 0f)
        {
            var m = new LR2ShellMesh();
            m.Frame(Middle(section), Vector3.right, Vector3.up, Vector3.forward);
            int low = section * Up;
            if (broken) m.Add(Halves, Courses, true, (i, j) => Left(section, BrickOf(i, j), j, hole), (i, j) => Joint(i, section * Courses + j), false);
            else m.Add(Around, Up, true, (i, j) => true, (i, j) => Corner(i, low + j), false);
            if (section == Sections - 1 && !broken)       // two courses that stand out under the rim
                m.Ring(Vector3.up * (Height - 0.42f), TopRadius - 0.02f, TopRadius + 0.09f, 0.3f, Around, _ => 0f, m.Skin);
            return m;
        }

        /// <summary>The cells a section keeps when it lands in one piece.</summary>
        private static bool Left(int section, int i, int j, float hole)
        {
            // how many courses the edge has lost: slow waves round the shaft
            float at = Mathf.Repeat(i + 1f, Halves) / Halves * Around;
            float bite(int end)
            {
                int lump = (int)(at / 4f);
                float a = LR2ShellMesh.Rnd(lump, section, 90 + end), b = LR2ShellMesh.Rnd((lump + 1) % (Around / 4), section, 90 + end);
                return 10.8f * Mathf.Pow(Mathf.Lerp(a, b, at / 4f - lump), 1.4f) + 1.6f * LR2ShellMesh.Rnd(i + Halves, j, section + 40);
            }
            if (j < bite(0) || j >= Courses - bite(1)) return false;
            float cj = Courses * (0.35f + 0.3f * LR2ShellMesh.Rnd(section, 6, 6));
            float x = Mathf.Repeat(at - hole / (Mathf.PI * 2f) * Around + Around * 0.5f, Around) - Around * 0.5f;
            x /= 2.6f;
            float y = (j + 0.5f - cj) / 5.9f;
            return x * x + y * y > 0.75f + 0.5f * LR2ShellMesh.Rnd(i + Halves, j, section);
        }

        /// <summary>One piece of a section that broke up: x and y along its face, z out of it, round its own middle.</summary>
        public static LR2ShellMesh Piece(int section, int[] of, int piece, out Vector3 middle, out Vector3 outward)
        {
            int low = section * Courses, n = 0;
            Vector3 sum = Vector3.zero;
            for (int j = 0; j < Courses; j++)
                for (int i = 0; i < Halves; i++)
                {
                    if (of[j * Halves + i] != piece) continue;
                    var c = Joint(i, low + j);
                    sum += (c.outer + c.inner) * 0.5f;
                    n++;
                }
            var m = new LR2ShellMesh();
            middle = outward = Vector3.zero;
            if (n == 0) return null;
            sum /= n;
            outward = new Vector3(sum.x, 0f, sum.z);
            outward = outward.sqrMagnitude > 1e-4f ? outward.normalized : Vector3.forward;
            m.Frame(sum, Vector3.Cross(Vector3.up, outward), Vector3.up, outward);
            m.Add(Halves, Courses, true, (i, j) => of[j * Halves + i] == piece, (i, j) => Joint(i, low + j), false);
            middle = sum - Middle(section);
            return m;
        }

        public static int[] PiecesOf(int section)
        {
            var of = LR2ShellMesh.Pieces(Halves, Courses, true, Girth / Halves, SectionHeight / Courses, PieceCount, 300 + section, (i, j) => true);
            var whole = new int[of.Length];
            for (int j = 0; j < Courses; j++)
                for (int i = 0; i < Halves; i++)
                {
                    // a brick goes with one piece; every sixth along a border has come loose and flies by itself (LR2Fallout)
                    int b = (BrickOf(i, j) + Halves) % Halves, own = of[j * Halves + b];
                    bool border = own != of[j * Halves + (b + 1) % Halves] || j > 0 && own != of[(j - 1) * Halves + b] || j < Courses - 1 && own != of[(j + 1) * Halves + b];
                    whole[j * Halves + i] = border && LR2ShellMesh.Rnd(b, j, section + 60) < 0.17f ? -1 : own;
                }
            return whole;
        }

        // ------------------------------------------------------------------------------------------------ a roof with a hole

        /// <summary>A flat roof (box <paramref name="roof"/>) through which something long fell.</summary>
        public sealed class Roof
        {
            public Bounds roof;
            public float[] xs, zs;
            private bool[] _gone;
            private int[] _of;
            public int Pieces { get; private set; }

            private int Nu => xs.Length - 1;
            private int Nv => zs.Length - 1;

            /// <param name="at">middle of the hole</param><param name="along">its long way, flat</param>
            public Roof(Bounds roof, Vector3 at, Vector3 along, float halfLong, float halfWide, int pieces)
            {
                this.roof = roof;
                const float cell = 0.3f;
                float reach = halfLong + 0.9f;
                xs = Lines(roof.min.x, roof.max.x, at.x, reach, cell);
                zs = Lines(roof.min.z, roof.max.z, at.z, reach, cell);
                _gone = new bool[Nu * Nv];
                Vector3 side = Vector3.Cross(Vector3.up, along);
                int all = 0;
                for (int j = 0; j < Nv; j++)
                    for (int i = 0; i < Nu; i++)
                    {
                        if (xs[i + 1] - xs[i] > cell * 1.9f || zs[j + 1] - zs[j] > cell * 1.9f) continue;
                        var c = new Vector3((xs[i] + xs[i + 1]) * 0.5f, 0f, (zs[j] + zs[j + 1]) * 0.5f) - new Vector3(at.x, 0f, at.z);
                        float l = Vector3.Dot(c, along) / halfLong, w = Vector3.Dot(c, side) / halfWide;
                        // teeth of about 60 cm along the edge, and small ones on them
                        float rag = 0.72f + 0.34f * LR2ShellMesh.Rnd(i / 2, j / 2, 17) + 0.16f * LR2ShellMesh.Rnd(i, j, 18);
                        if (l * l * l * l + w * w < rag * rag) { _gone[j * Nu + i] = true; all++; }
                    }
                Pieces = all == 0 ? 0 : pieces;
                _of = LR2ShellMesh.Pieces(Nu, Nv, false, cell, cell, Pieces, 77, (i, j) => _gone[j * Nu + i]);
            }

            /// <summary>Lines from a to b: close together round the hole, only the ends outside.</summary>
            private static float[] Lines(float a, float b, float mid, float reach, float cell)
            {
                var l = new System.Collections.Generic.List<float> { a };
                float from = Mathf.Max(a, mid - reach), to = Mathf.Min(b, mid + reach);
                int n = Mathf.Max(1, Mathf.RoundToInt((to - from) / cell));
                for (int k = 0; k <= n; k++)
                {
                    float v = Mathf.Lerp(from, to, k / (float)n);
                    if (v - l[l.Count - 1] > 0.02f) l.Add(v);
                }
                if (b - l[l.Count - 1] > 0.02f) l.Add(b); else l[l.Count - 1] = b;
                return l.ToArray();
            }

            private LR2ShellMesh.Node Corner(int i, int j)
            {
                float x = xs[i], z = zs[j];
                bool fine = i > 1 && i < Nu - 1 && j > 0 && j < Nv - 1;
                if (fine) { x += (LR2ShellMesh.Rnd(i, j, 31) - 0.5f) * 0.18f; z += (LR2ShellMesh.Rnd(i, j, 32) - 0.5f) * 0.18f; }
                return new LR2ShellMesh.Node { outer = new Vector3(x, roof.max.y, z), inner = new Vector3(x, roof.min.y, z), normal = Vector3.up, uv = new Vector2(x, z) };
            }

            public bool Gone(int i, int j) => _gone[j * Nu + i];

            public LR2ShellMesh Rest()
            {
                var m = new LR2ShellMesh();
                m.Frame(roof.center, Vector3.right, Vector3.up, Vector3.forward);
                m.Add(Nu, Nv, false, (i, j) => !_gone[j * Nu + i], Corner, true);
                return m;
            }

            public LR2ShellMesh Piece(int k, out Vector3 middle)
            {
                Vector3 sum = Vector3.zero;
                int n = 0;
                for (int j = 0; j < Nv; j++)
                    for (int i = 0; i < Nu; i++)
                        if (_of[j * Nu + i] == k) { sum += new Vector3((xs[i] + xs[i + 1]) * 0.5f, roof.center.y, (zs[j] + zs[j + 1]) * 0.5f); n++; }
                middle = Vector3.zero;
                if (n == 0) return null;
                middle = sum / n;
                var m = new LR2ShellMesh();
                m.Frame(middle, Vector3.right, Vector3.up, Vector3.forward);
                m.Add(Nu, Nv, false, (i, j) => _of[j * Nu + i] == k, Corner, true);
                return m;
            }
        }
    }
}
