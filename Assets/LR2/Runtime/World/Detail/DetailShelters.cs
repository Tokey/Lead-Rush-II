using UnityEngine;
using Faces = LR2.World.Detail.DetailKit.Faces;

namespace LR2.World.Detail
{
    /// <summary>
    /// Plank walls and shelters. The walls open cell by cell, so everything on them is an add-on in pieces of about a metre that go with the
    /// cells behind: real boards on one face, studs and plates on the other. Posts and roofs go as a whole and are drawn anew.
    /// </summary>
    internal sealed partial class DetailShelters : DetailFamily
    {
        private const float Stud = 0.036f, StudWide = 0.046f;
        private static readonly Quaternion Turned = new Quaternion(0f, 1f, 0f, 0f);

        public override string Id => "shelters";
        public override int Budget => 80000;

        private static bool Post(DetailHost h) => h.Kind == HostKind.Shelter && h.Name.Contains("ShelterPost");
        private static bool Roof(DetailHost h) => h.Kind == HostKind.Shelter && h.Name.Contains("ShelterRoof");
        private static bool Planks(DetailHost h) => h.Breakable && h.Has("FloorPlanks") && h.Thick < 0.45f && h.Length > 0.8f && h.Height > 0.6f
                                                    && (h.Kind == HostKind.Panel || h.Name.StartsWith("Workbench_Booth", System.StringComparison.Ordinal));

        public override bool Takes(DetailHost h, DetailMap map) => Planks(h) || Cover(h) || h.Materials.Length > 0 && (Post(h) || Roof(h));
        public override bool Replaces(DetailHost h) => !h.Breakable && (Post(h) || Roof(h));

        public override void Draw(DetailHost h, DetailMap map, DetailSink s)
        {
            if (Post(h)) DrawPost(h, map, s);
            else if (Roof(h)) TimberRoof(h, map, s);
            else if (Cover(h)) WindowCover(h, s);
            else DrawWall(h, map, s);
        }

        /// <summary>One sawn piece on all levels, <paramref name="c"/> is the middle of its face: the edges are broken near by, far off only the face is left.</summary>
        private static void Wood(DetailSink s, Vector3 c, Quaternion q, Vector3 size, int seed, float jag, Faces skip = Faces.Back, float cut = 0.0025f, Faces keep = Faces.None, int last = 9, float full = 0f, float off = 0f)
        {
            c -= q * Vector3.forward * (size.z * 0.5f);
            for (int l = 0; l < s.Levels && l <= last; l++)
            {
                float e = s.Error(l);
                if (size.y < e * 0.6f) return;
                bool flat = size.z < e * 0.9f;
                Timber(s, l, c, q, size, seed, jag > e ? jag : 0f, cut > e ? cut : 0f, flat ? skip | Faces.Back | ((Faces.Ends | Faces.Top | Faces.Bottom) & ~keep) : size.z < e * 2.2f ? skip | (Faces.Ends & ~keep) : skip, full, off);
            }
        }

        /// <summary>The plank of the wood picture as <see cref="DetailKit.Grain"/> lays it, but only its middle: near its edges the picture has
        /// printed nail heads that read as square holes beside the real ones.</summary>
        private static void WoodGrain(DetailSink s, int seed, float halfLength, float halfWidth, float thick, bool alongY)
        {
            if (s.MatNow != DetailMat.Wood) return;
            var r = new DetailRng(seed, 91);
            int row = r.Int(0, 8);
            float v0 = 1f - (row + 0.69f) / 8f, v1 = 1f - (row + 0.31f) / 8f, u0 = s_clean[row * 2], u1 = s_clean[row * 2 + 1];
            float l = halfLength + thick, w = halfWidth + thick;
            if (r.Chance(0.5f)) { float t = u0; u0 = u1; u1 = t; }
            s.Uv(new Vector2((u1 - u0) / (2f * l), (v1 - v0) / (2f * w)), new Vector2((u0 + u1) * 0.5f, (v0 + v1) * 0.5f), alongY);
        }

        // the stretch of each plank row between two joints of the picture
        private static readonly float[] s_clean = { 0.285f, 0.755f, 0.405f, 0.99f, 0.325f, 0.745f, 0.39f, 0.875f, 0.37f, 0.945f, 0.17f, 0.58f, 0.37f, 0.895f, 0.44f, 0.895f };

        /// <summary>A sawn piece on one level, <paramref name="c"/> is its middle. <paramref name="full"/> and <paramref name="off"/>: a length of a
        /// longer piece, the picture goes on from one length to the next.</summary>
        private static void Timber(DetailSink s, int level, Vector3 c, Quaternion q, Vector3 size, int seed, float jag, float cut, Faces skip, float full = 0f, float off = 0f)
        {
            if (!s.Level(level)) return;
            WoodGrain(s, seed, full > 0f ? full : size.x * 0.5f, size.y * 0.5f, size.z, false);
            var r = new DetailRng(seed, 17);
            Shape(s, c, q, size, ref r, skip, jag, jag, cut, 0f, 0f, off);
        }

        private static void Nails(DetailSink s, Vector3 a, Vector3 b, Quaternion q, float d = 0.009f)
        {
            if (!s.Level(0)) return;
            s.Mat(DetailMat.Rust);
            DetailWood.Nail(s, a, q, d); DetailWood.Nail(s, b, q, d);
            s.Mat(DetailMat.Wood);
        }

        // ---------------------------------------------------------------- walls

        private static void DrawWall(DetailHost h, DetailMap map, DetailSink s)
        {
            var r = new DetailRng(h.Seed);
            float L = h.Length, H = h.Height, half = h.Thick * 0.5f;
            bool roofed = false, thick = h.Thick > 0.25f, low = H < 1.3f, booth = h.Name.Contains("Booth");
            float side = r.Chance(0.5f) ? 1f : -1f;
            s.At = h.WallSpace;
            DetailHost roof = null;
            if (map != null)
            {
                // the studs are on the inside of a shelter
                Matrix4x4 back = DetailSink.Inverse(h.WallSpace);
                foreach (var o in map.Near(h.Centre, 2.4f))
                    if (Roof(o)) { roofed = true; roof = o; side = back.MultiplyPoint3x4(h.Local(o.Centre)).z > 0f ? -1f : 1f; }
                if (!roofed && booth) side = back.MultiplyPoint3x4(h.Local(new Vector3(0f, h.Centre.y, 0f))).z > 0f ? -1f : 1f;
            }

            if (roofed && !thick && !low && Shed(h)) { ShedWall(h, map, s, r, side, roof); return; }

            CoverWall(h, s, r, side, roofed);
        }

        /// <summary>Repair on the boards: a rusty sheet or two crossed boards.</summary>
        private static void Patch(DetailHost h, DetailSink s, ref DetailRng r, float f)
        {
            float L = h.Length, H = h.Height, half = h.Thick * 0.5f;
            Rect In(float x0, float y0, float x1, float y1) => Rect.MinMaxRect(Mathf.Clamp(x0, 0f, L - 0.02f), Mathf.Clamp(y0, 0f, H - 0.02f), Mathf.Clamp(x1, 0.02f, L), Mathf.Clamp(y1, 0.02f, H));
            Vector3 P(float side, float x, float y, float z) => new Vector3(x, y, side * (half + z));
            Quaternion Q(float side, float turn) => (side > 0f ? Quaternion.identity : Turned) * Quaternion.AngleAxis(turn * side, Vector3.forward);
            float x = L * r.Range(0.28f, 0.72f), y = H * r.Range(0.32f, 0.68f);
            Quaternion q = Q(f, r.Bell() * 7f);
            if (r.Chance(0.55f))
            {
                Vector2 z = new Vector2(r.Range(0.42f, 0.7f), r.Range(0.34f, 0.5f));
                s.Begin(DetailMat.Rust);
                s.Fix(In(x - z.x * 0.5f, y - z.y * 0.5f, x + z.x * 0.5f, y + z.y * 0.5f));
                Vector3 c = P(f, x, y, 0.0275f);
                float cx = z.x * 0.5f, cy = z.y * 0.5f, k = r.Range(0.03f, 0.07f);
                DetailKit.Slab(s, new[] { new Vector2(-cx, -cy), new Vector2(cx - k, -cy), new Vector2(cx, -cy + k * 1.4f), new Vector2(cx, cy), new Vector2(-cx + k * 0.6f, cy), new Vector2(-cx, cy - k) }, 0.003f, c, q, 0f, false);
                if (s.Level(0))
                    for (int i = 0; i < 6; i++)
                        DetailWood.Nail(s, c + q * new Vector3((i % 3 - 1) * (cx - 0.05f), (i / 3 * 2 - 1) * (cy - 0.045f), 0.0016f), q, 0.013f);
                s.End();
                return;
            }
            float turn = r.Range(14f, 38f) * (r.Chance(0.5f) ? 1f : -1f), len = Mathf.Min(1.15f, L * 0.45f);
            Quaternion p = Q(f, turn);
            Vector3 m = P(f, Mathf.Clamp(x, len * 0.5f, L - len * 0.5f), Mathf.Clamp(y, 0.45f, H - 0.45f), 0.044f), X = p * Vector3.right, Y = p * Vector3.up;
            s.Begin(DetailMat.Wood);
            s.Fix(In(m.x - len * 0.45f, m.y - 0.2f, m.x + len * 0.45f, m.y + 0.2f));
            Wood(s, m, p, new Vector3(len, 0.13f, 0.02f), h.Seed + 400, 0.014f, Faces.None);
            float g = len * 0.5f - 0.05f;
            Nails(s, m - X * g - Y * 0.03f, m - X * (g - 0.02f) + Y * 0.032f, p);
            Nails(s, m + X * g - Y * 0.03f, m + X * (g - 0.02f) + Y * 0.032f, p);
            s.End();
        }

        // ---------------------------------------------------------------- posts

        private static void DrawPost(DetailHost h, DetailMap map, DetailSink s)
        {
            Vector3 z = h.Size;
            float foot = -z.y * 0.5f, w = z.x;
            if (h.Has("RustPaint"))
            {
                // square tube on a bolted plate, a head plate welded on under the roof
                s.Begin(DetailMat.Host);
                DetailKit.Box(s, new Vector3(0f, 0.004f, 0f), new Vector3(w, z.y - 0.016f, w), 0.008f, Faces.Bottom | Faces.Top);
                DetailKit.FootPlate(s, new Vector3(0f, foot, 0f), Vector3.up, Vector3.right, new Vector2(w + 0.14f, w + 0.14f), 0.012f, 0.018f);
                DetailKit.Box(s, new Vector3(0f, -foot - 0.006f, 0f), new Vector3(w + 0.10f, 0.012f, w + 0.10f), 0.002f, Faces.Top);
                for (int i = 0; i < 4; i++)
                {
                    Quaternion q = Quaternion.AngleAxis(i * 90f, Vector3.up);
                    // stiffeners at the foot
                    DetailKit.Slab(s, new[] { new Vector2(0f, 0f), new Vector2(0.055f, 0f), new Vector2(0.055f, 0.012f), new Vector2(0.012f, 0.09f), new Vector2(0f, 0.09f) }, 0.008f, new Vector3(0f, foot + 0.012f, 0f) + q * new Vector3(w * 0.5f, 0f, 0f), q);
                }
                s.End();
                return;
            }
            TimberPost(h, map, s);
        }
    }
}
