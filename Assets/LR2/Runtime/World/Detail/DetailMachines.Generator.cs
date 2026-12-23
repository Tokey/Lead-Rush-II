using UnityEngine;
using Faces = LR2.World.Detail.DetailKit.Faces;

namespace LR2.World.Detail
{
    /// <summary>
    /// Diesel set of about 80 kVA under a sound hood: C channel skid with real fork pockets, set back doors in a frame with shadow gaps,
    /// pressed louvres, a control window, radiator, intake door with outlet box and an exhaust with a rain flap.
    /// Levels are written by hand: 0 all, 1 no small heads, 2 flat stand-ins, 3 frame and dark fields, 4 boxes.
    /// </summary>
    internal sealed partial class DetailMachines
    {
        /// <summary>Which of the two sets a host shows: by its place, so that both stand in each hall of the foundry.</summary>
        private static int GeneratorMake(DetailHost h)
        {
            var at = h.ToWorld.GetColumn(3);
            return (at.x > 0f) != (at.z > 0f) ? 1 : 0;
        }

        /// <summary>A flat frame on the set: x along the face, y up, z out of it.</summary>
        private struct Side
        {
            public Vector3 O, X, Y, Z;
            public Side(Vector3 o, Vector3 x, Vector3 z) { O = o; X = x; Y = Vector3.up; Z = z; }
            public Vector3 P(float x, float y, float z) => O + X * x + Y * y + Z * z;
            public Vector3 D(float x, float y, float z) => X * x + Y * y + Z * z;
            public Quaternion Q => Quaternion.LookRotation(Z, Y);
            /// <summary>The same face with its origin moved, turned a little in its own plane.</summary>
            public Side At(float x, float y, float twist = 0f)
            {
                var t = Quaternion.AngleAxis(twist, Z);
                return new Side { O = P(x, y, 0f), X = t * X, Y = t * Y, Z = Z };
            }
        }

        private static bool On(DetailSink s, int l) => l < s.Levels && s.Level(l);

        /// <summary>Flat rectangle facing out, from level lo to hi.</summary>
        private static void Flat(DetailSink s, in Side f, int lo, int hi, float x0, float y0, float x1, float y1, float z)
        {
            for (int l = lo; l <= hi; l++)
                if (On(s, l)) s.Quad(f.P(x0, y0, z), f.P(x1, y0, z), f.P(x1, y1, z), f.P(x0, y1, z), f.Z);
        }

        /// <summary>The four faces between a rectangle wa x ha at depth za and one wb x hb at zb, both about (cx, cy). From a wider one to a
        /// narrower one further out: a chamfer. Same size, from the front to the back: the walls of a hole.</summary>
        private static void Slope(DetailSink s, in Side f, int lo, int hi, float cx, float cy, float wa, float ha, float za, float wb, float hb, float zb)
        {
            float a = wa * 0.5f, b = ha * 0.5f, c = wb * 0.5f, d = hb * 0.5f, rise = zb - za;
            var face = f;
            for (int l = lo; l <= hi; l++)
            {
                if (!On(s, l)) continue;
                Vector3 A(int i, int j) => face.P(cx + i * a, cy + j * b, za);
                Vector3 B(int i, int j) => face.P(cx + i * c, cy + j * d, zb);
                for (int i = -1; i <= 1; i += 2)
                {
                    s.Quad(A(i, -1), A(i, 1), B(i, 1), B(i, -1), f.D(i * rise, 0f, a - c).normalized);
                    s.Quad(A(-1, i), A(1, i), B(1, i), B(-1, i), f.D(0f, i * rise, b - d).normalized);
                }
            }
        }

        /// <summary>Plate that stands on depth z0 with its face at z1 and a chamfer round it.</summary>
        private static void Plate(DetailSink s, in Side f, int lo, int hi, float cx, float cy, float w, float h, float z0, float z1, float chamfer)
        {
            float c = Mathf.Min(chamfer, (z1 - z0) * 0.9f);
            if (z1 - c - z0 > 0.0005f) Slope(s, f, lo, hi, cx, cy, w, h, z0, w, h, z1 - c);
            Slope(s, f, lo, hi, cx, cy, w, h, z1 - c, w - c * 2f, h - c * 2f, z1);
            Flat(s, f, lo, hi, cx - w * 0.5f + c, cy - h * 0.5f + c, cx + w * 0.5f - c, cy + h * 0.5f - c, z1);
        }

        /// <summary>Flat face x0..x1, y0..y1 with a rectangle left open in it.</summary>
        private static void Around(DetailSink s, in Side f, int lo, int hi, float x0, float y0, float x1, float y1, float hx0, float hy0, float hx1, float hy1, float z)
        {
            Flat(s, f, lo, hi, x0, y0, x1, hy0, z);
            Flat(s, f, lo, hi, x0, hy1, x1, y1, z);
            Flat(s, f, lo, hi, x0, hy0, hx0, hy1, z);
            Flat(s, f, lo, hi, hx1, hy0, x1, hy1, z);
        }

        /// <summary>Turned shape: (radius, height along the axis), from the foot over the outside to the top. Own levels, fixed sides.</summary>
        private static void Turn(DetailSink s, int lo, int hi, Vector3 at, Vector3 axis, int sides, params Vector2[] p)
        {
            Quaternion q = DetailKit.Along(axis);
            for (int l = lo; l <= hi; l++)
            {
                if (!On(s, l)) continue;
                for (int i = 0; i + 1 < p.Length; i++)
                {
                    Vector2 d = p[i + 1] - p[i];
                    Vector2 m = new Vector2(d.y, -d.x).normalized;
                    for (int k = 0; k < sides; k++)
                    {
                        float a0 = k * Mathf.PI * 2f / sides, a1 = (k + 1) * Mathf.PI * 2f / sides;
                        int C(Vector2 r, float a) { float c = Mathf.Cos(a), z = Mathf.Sin(a); return s.V(at + q * new Vector3(r.x * c, r.y, r.x * z), q * new Vector3(m.x * c, m.y, m.x * z), new Vector2(a * p[i].x, r.y + r.x)); }
                        if (p[i].x < 1e-5f) s.T(C(p[i], a0), C(p[i + 1], a1), C(p[i + 1], a0));
                        else if (p[i + 1].x < 1e-5f) s.T(C(p[i], a0), C(p[i], a1), C(p[i + 1], a0));
                        else s.Q(C(p[i], a0), C(p[i], a1), C(p[i + 1], a1), C(p[i + 1], a0));
                    }
                }
            }
        }
        private static Vector2 R(float r, float h) => new Vector2(r, h);

        /// <summary>Small pan head, level 0 only.</summary>
        private static void Head(DetailSink s, in Side f, float x, float y, float z, float d = 0.009f)
            => Turn(s, 0, 0, f.P(x, y, z), f.Z, 6, R(d * 0.5f, 0f), R(0f, d * 0.42f));

        /// <summary>Box at some levels only, without cut edges.</summary>
        private static void Block(DetailSink s, int lo, int hi, Vector3 c, Vector3 size, Quaternion q, Faces skip = Faces.None)
        {
            for (int l = lo; l <= hi; l++) if (l < s.Levels) DetailKit.One(s, l, c, size, q, skip);
        }

        /// <summary>Lift and turn hinge: a split barrel over the gap, a leaf on the door with its crank, a leaf on the frame.
        /// x: middle of the gap; <paramref name="door"/> is the way to the door leaf; the leaf lies at z = 0, the frame at z = frame.</summary>
        private static void HingeAt(DetailSink s, in Side f, float x, float y, float door, float frame)
        {
            const float r = 0.011f;
            s.Mat(DetailMat.DarkMetal);
            Vector3 foot = f.P(x, y - 0.05f, frame + 0.001f);
            Turn(s, 0, 0, foot, f.Y, 6, R(0f, 0f), R(r, 0f), R(r, 0.048f), R(r * 0.5f, 0.050f), R(r, 0.052f), R(r, 0.100f), R(0f, 0.100f));
            Turn(s, 1, 1, foot, f.Y, 6, R(0f, 0f), R(r, 0f), R(r, 0.100f), R(0f, 0.100f));
            // the leaves are painted with the set
            s.Mat(DetailMat.Host2);
            float a = x + door * 0.024f, b = x - door * 0.022f;
            Slope(s, f, 0, 1, a, y, 0.040f, 0.096f, 0f, 0.037f, 0.093f, 0.004f);
            Flat(s, f, 0, 1, a - 0.0185f, y - 0.0465f, a + 0.0185f, y + 0.0465f, 0.004f);
            Block(s, 0, 1, f.P(x + door * 0.0085f, y, (frame + 0.002f) * 0.5f), new Vector3(0.007f, 0.092f, frame + 0.002f), f.Q, Faces.Back);
            Slope(s, f, 0, 1, b, y, 0.034f, 0.096f, frame, 0.031f, 0.093f, frame + 0.004f);
            Flat(s, f, 0, 1, b - 0.0155f, y - 0.0465f, b + 0.0155f, y + 0.0465f, frame + 0.004f);
            s.Mat(DetailMat.DarkMetal);
            for (int k = -1; k <= 1; k += 2) { Head(s, f, x + door * 0.030f, y + k * 0.030f, 0.004f, 0.010f); Head(s, f, x - door * 0.028f, y + k * 0.030f, frame + 0.004f, 0.010f); }
            Block(s, 2, 2, f.P(x + door * 0.006f, y, frame * 0.5f + 0.004f), new Vector3(0.022f, 0.100f, frame), f.Q, Faces.Back);
        }

        /// <summary>Recessed paddle latch, its middle at the origin of <paramref name="f"/> on the door face. <paramref name="pop"/>: degrees the
        /// paddle stands out.</summary>
        private static void SlamLatch(DetailSink s, in Side f, float pop = 4f)
        {
            s.Mat(DetailMat.DarkMetal);
            Slope(s, f, 0, 1, 0f, 0f, 0.094f, 0.136f, 0f, 0.084f, 0.126f, 0.007f);
            Slope(s, f, 0, 1, 0f, 0f, 0.084f, 0.126f, 0.007f, 0.064f, 0.106f, 0.007f);
            Slope(s, f, 0, 0, 0f, 0f, 0.064f, 0.106f, 0.007f, 0.062f, 0.104f, 0.001f);
            Flat(s, f, 0, 1, -0.032f, -0.053f, 0.032f, 0.053f, 0.0012f);
            var q = f.Q * Quaternion.AngleAxis(-pop, Vector3.right);
            Vector3 top = f.P(0f, 0.014f, 0.004f);
            Block(s, 0, 1, top + q * new Vector3(0f, -0.030f, 0f), new Vector3(0.042f, 0.060f, 0.006f), q, Faces.Back);
            s.Mat(DetailMat.Paint);
            Turn(s, 0, 0, f.P(0f, 0.034f, 0.001f), f.Z, 8, R(0.010f, 0f), R(0.010f, 0.005f), R(0.008f, 0.007f), R(0f, 0.007f));
            s.Mat(DetailMat.DarkMetal);
            Block(s, 0, 0, f.P(0f, 0.034f, 0.0086f), new Vector3(0.003f, 0.011f, 0.001f), f.Q * Quaternion.AngleAxis(20f, Vector3.forward), Faces.Back);
            Flat(s, f, 2, 2, -0.042f, -0.063f, 0.042f, 0.063f, 0.0015f);
        }

        /// <summary>Louvres pressed out of the sheet: hood lips over dark slots, on the face at depth z0, the group about (cx, cy).
        /// <paramref name="bent"/>: that lip is pushed in at one end.</summary>
        private static void Pressed(DetailSink s, in Side f, float cx, float cy, float width, int count, float pitch, float z0, int bent = -1)
        {
            float w = width * 0.5f, high = count * pitch, out_ = 0.016f, drop = 0.022f;
            float Top(int i) => cy + high * 0.5f - 0.006f - i * pitch;
            for (int l = 0; l < 2; l++)
            {
                if (!On(s, l)) continue;
                for (int i = 0; i < count; i++)
                {
                    float y = Top(i), a = cx - w, b = cx + w, lift = i == bent ? 0.012f : 0f;
                    s.Mat(DetailMat.DarkMetal);
                    s.Quad(f.P(a + 0.004f, y - 0.035f, z0 + 0.001f), f.P(b - 0.004f, y - 0.035f, z0 + 0.001f), f.P(b - 0.004f, y - 0.010f, z0 + 0.001f), f.P(a + 0.004f, y - 0.010f, z0 + 0.001f), f.Z);
                    Vector3 p0 = f.P(a, y, z0), p1 = f.P(b, y, z0), p2 = f.P(b - 0.006f, y - drop + lift, z0 + out_ - lift * 0.4f), p3 = f.P(a + 0.006f, y - drop, z0 + out_);
                    Vector3 up = f.D(0f, out_, drop).normalized;
                    s.Mat(DetailMat.Host2);
                    s.Quad(p0, p1, p2, p3, up);
                    s.Mat(DetailMat.DarkMetal);
                    s.Quad(p0, p1, p2, p3, -up);
                    s.Mat(DetailMat.Host2);
                    if (l != 0) continue;
                    Vector3 c0 = f.P(a + 0.006f, y - drop, z0), c1 = f.P(b - 0.006f, y - drop + lift, z0);
                    s.Tri(p0, p3, c0, -f.X);
                    s.Tri(p1, p2, c1, f.X);
                    // the insides of the cheeks, seen under the hood
                    s.Mat(DetailMat.DarkMetal);
                    s.Tri(p0, p3, c0, f.X);
                    s.Tri(p1, p2, c1, -f.X);
                    s.Mat(DetailMat.Host2);
                }
            }
            // further out a few thin bars: the same share of dark as the slots, never a black block
            s.Mat(DetailMat.DarkMetal);
            Bars(s, f, 2, cx - w, cx + w, cy, high, 4, 0.055f, z0 + 0.002f);
            Bars(s, f, 3, cx - w, cx + w, cy, high, 3, 0.070f, z0 + 0.004f);
            s.Mat(DetailMat.Host2);
        }

        /// <summary>Flat dark bars over a louvre group at one level, each <paramref name="share"/> of its height.</summary>
        private static void Bars(DetailSink s, in Side f, int level, float x0, float x1, float cy, float high, int count, float share, float z)
        {
            for (int k = 0; k < count; k++)
            {
                float y = cy + high * ((count - 1) * 0.5f - k) / count, half = high * share * 0.5f;
                Flat(s, f, level, level, x0, y - half, x1, y + half, z);
            }
        }

        /// <summary>Riveted name or warning plate with lines of print.</summary>
        private static void Label(DetailSink s, in Side f, float w, float h, float z, int lines, int seed)
        {
            var r = new DetailRng(seed);
            s.Mat(DetailMat.Paint);
            Plate(s, f, 0, 1, 0f, 0f, w, h, z, z + 0.003f, 0.001f);
            Flat(s, f, 2, 2, -w * 0.5f, -h * 0.5f, w * 0.5f, h * 0.5f, z + 0.002f);
            s.Mat(DetailMat.DarkMetal);
            for (int i = 0; i < lines; i++)
            {
                float y = h * 0.5f - (i + 1f) * h / (lines + 1f), x0 = -w * 0.38f, x1 = x0 + w * (i == 0 ? 0.76f : r.Range(0.4f, 0.74f)), t = i == 0 ? 0.008f : 0.004f;
                Flat(s, f, 0, 1, x0, y - t, x1, y + t, z + 0.0036f);
            }
            for (int k = 0; k < 4; k++) Head(s, f, ((k & 1) * 2 - 1) * (w * 0.5f - 0.009f), ((k & 2) - 1) * (h * 0.5f - 0.009f), z + 0.003f, 0.008f);
        }

        /// <summary>Round instrument on depth z: dark rim, pale dial, marks and a needle at <paramref name="at"/> degrees.</summary>
        private static void Dial(DetailSink s, Side f, float z, float r, float at)
        {
            s.Mat(DetailMat.DarkMetal);
            Turn(s, 0, 1, f.P(0f, 0f, z), f.Z, 14, R(r * 1.12f, 0f), R(r * 1.04f, 0.015f), R(r * 0.88f, 0.016f), R(r * 0.85f, 0.008f));
            s.Mat(DetailMat.Paint);
            Turn(s, 0, 2, f.P(0f, 0f, z), f.Z, 14, R(r * 0.86f, 0.009f), R(0f, 0.009f));
            s.Mat(DetailMat.DarkMetal);
            if (!On(s, 0)) return;
            for (int i = 0; i <= 8; i++) Mark(-135f + i * 33.75f, r * 0.58f, r * 0.78f, r * 0.035f, 0.0095f);
            Mark(at, -r * 0.18f, r * 0.66f, r * 0.045f, 0.0115f);
            void Mark(float deg, float a, float b, float w, float lift)
            {
                var t = f.At(0f, 0f, -deg);
                s.Quad(t.P(-w, a, z + lift), t.P(w, a, z + lift), t.P(w * 0.6f, b, z + lift), t.P(-w * 0.6f, b, z + lift), f.Z);
            }
        }

        /// <summary>Instrument bay sunk behind a rubber gasket: controller with screen and buttons, two gauges; emergency stop and data plate
        /// under it. The origin of <paramref name="f"/> is the middle of the window on the door face, the dark board lies at z = back.</summary>
        private static void ControlBay(DetailSink s, in Side f, float back, int seed)
        {
            const float w = 0.42f, h = 0.38f;
            s.Mat(DetailMat.DarkMetal);
            Slope(s, f, 0, 2, 0f, 0f, w, h, 0f, w, h, back);
            Flat(s, f, 0, 2, -w * 0.5f, -h * 0.5f, w * 0.5f, h * 0.5f, back);
            Flat(s, f, 3, 3, -w * 0.5f, -h * 0.5f, w * 0.5f, h * 0.5f, 0.002f);
            // gasket round the pane
            s.Mat(DetailMat.Rubber);
            Slope(s, f, 0, 2, 0f, 0f, w + 0.034f, h + 0.034f, 0f, w + 0.024f, h + 0.024f, 0.012f);
            Slope(s, f, 0, 2, 0f, 0f, w + 0.024f, h + 0.024f, 0.012f, w - 0.022f, h - 0.022f, 0.012f);
            Slope(s, f, 0, 0, 0f, 0f, w - 0.022f, h - 0.022f, 0.012f, w - 0.026f, h - 0.026f, 0.003f);
            for (int k = 0; k < 4; k++) Head(s, f, ((k & 1) * 2 - 1) * (w * 0.5f + 0.001f), ((k & 2) - 1) * (h * 0.5f + 0.001f), 0.012f, 0.009f);
            // controller: pale bezel, screen, a row of buttons, two lamps
            float face = -0.005f, cy = -0.074f;
            s.Mat(DetailMat.DarkMetal);
            Plate(s, f, 0, 1, 0f, cy, 0.245f, 0.184f, back, face, 0.004f);
            s.Mat(DetailMat.Paint);
            Slope(s, f, 0, 1, 0f, cy, 0.245f, 0.184f, face, 0.235f, 0.174f, face + 0.006f);
            Slope(s, f, 0, 1, 0f, cy, 0.235f, 0.174f, face + 0.006f, 0.215f, 0.154f, face + 0.006f);
            Slope(s, f, 0, 0, 0f, cy, 0.215f, 0.154f, face + 0.006f, 0.213f, 0.152f, face);
            Flat(s, f, 0, 2, -0.062f, cy - 0.012f, 0.062f, cy + 0.060f, face + 0.001f);
            for (int k = 0; k < 5; k++) Turn(s, 0, 1, f.P(-0.076f + k * 0.038f, cy - 0.046f, face), f.Z, 8, R(0.011f, 0f), R(0.010f, 0.005f), R(0f, 0.006f));
            for (int k = 0; k < 2; k++)
            {
                s.Mat(k == 0 ? DetailMat.Host : DetailMat.Host2);
                Turn(s, 0, 0, f.P(0.086f, cy + 0.045f - k * 0.030f, face), f.Z, 8, R(0.007f, 0f), R(0.005f, 0.006f), R(0f, 0.007f));
            }
            var g = new DetailRng(seed, 5);
            for (int k = -1; k <= 1; k += 2) Dial(s, f.At(k * 0.093f, 0.100f), back, 0.042f, g.Range(-110f, 50f));
            // the board between them
            s.Mat(DetailMat.Paint);
            Flat(s, f, 0, 1, -0.155f, 0.026f, -0.035f, 0.040f, back + 0.001f);
            Flat(s, f, 0, 1, 0.035f, 0.026f, 0.155f, 0.040f, back + 0.001f);
            Turn(s, 0, 1, f.P(0f, 0.100f, back), f.Z, 8, R(0.015f, 0f), R(0.015f, 0.008f), R(0f, 0.008f));
            s.Mat(DetailMat.DarkMetal);
            Block(s, 0, 0, f.P(0f, 0.100f, back + 0.014f), new Vector3(0.006f, 0.026f, 0.012f), f.Q * Quaternion.AngleAxis(-35f, Vector3.forward), Faces.Back);

            // emergency stop in its guard ring
            var e = f.At(0f, -0.285f);
            Turn(s, 0, 1, e.O, e.Z, 14, R(0.046f, 0f), R(0.046f, 0.016f), R(0.043f, 0.020f), R(0.038f, 0.017f), R(0.038f, 0.001f));
            s.Mat(DetailMat.Paint);
            Turn(s, 0, 1, e.O, e.Z, 14, R(0.037f, 0.001f), R(0.035f, 0.007f), R(0f, 0.007f));
            s.Mat(DetailMat.Host);
            Turn(s, 0, 1, e.O, e.Z, 12, R(0.013f, 0.007f), R(0.013f, 0.019f), R(0.027f, 0.022f), R(0.027f, 0.031f), R(0.018f, 0.039f), R(0f, 0.040f));
            s.Mat(DetailMat.Host);
            Turn(s, 2, 2, e.O, e.Z, 6, R(0.040f, 0f), R(0.040f, 0.018f), R(0f, 0.018f));
        }

        private static void Generator(DetailHost h, DetailSink s)
        {
            Vector3 z = h.Size;
            int make = GeneratorMake(h);
            float foot = -z.y * 0.5f, y0 = foot + 0.15f, tall = z.y * 0.7f, y1 = y0 + tall, mid = (y0 + y1) * 0.5f;
            float x0 = -z.x * 0.48f, rad = z.x * 0.49f, ex = z.x * 0.5f, sk = z.z * 0.5f, zf = z.z * 0.45f;
            // depths of the long sides: dark core just outside the old faces, door leaves, the frame round them
            float zc = zf + 0.005f, zl = zf + 0.025f, zs = zf + 0.042f;
            const int bays = 5;
            const float gap = 0.010f, mullion = 0.040f, post0 = 0.100f, post1 = 0.098f;
            float dw = (rad - x0 - post0 - post1 - (bays - 1) * mullion - bays * gap * 2f) / bays;
            float dy0 = y0 + 0.12f + gap, dy1 = y1 - 0.04f - gap, dh = dy1 - dy0, dcy = (dy0 + dy1) * 0.5f;
            float Bay(int k) => x0 + post0 + gap + dw * 0.5f + k * (dw + gap * 2f + mullion);
            var r = new DetailRng(h.Seed);

            s.Begin(DetailMat.DarkMetal);
            // ---------------- long sides: dark core, frame, doors
            for (int side = -1; side <= 1; side += 2)
            {
                var n = new Vector3(0f, 0f, side);
                var core = new Side(new Vector3(0f, 0f, side * zc), Vector3.right, n);
                var fr = new Side(new Vector3(0f, 0f, side * zs), Vector3.right, n);
                s.Mat(DetailMat.DarkMetal);
                Flat(s, core, 0, 3, x0, y0, rad, y1, 0f);

                s.Mat(DetailMat.Host2);
                float hy0 = y0 + 0.12f, hy1 = y1 - 0.04f, hh = hy1 - hy0, hc = (hy0 + hy1) * 0.5f, hw = dw + gap * 2f, deep = zc - zs;
                const float cut = 0.004f;
                Flat(s, fr, 0, 1, x0, y0, rad, hy0 - cut, 0f); Flat(s, fr, 0, 1, x0, hy1 + cut, rad, y1, 0f);
                Flat(s, fr, 2, 3, x0, y0, rad, hy0, 0f); Flat(s, fr, 2, 3, x0, hy1, rad, y1, 0f);
                for (int k = 0; k <= bays; k++)
                {
                    float a = k == 0 ? x0 : Bay(k - 1) + hw * 0.5f, b = k == bays ? rad : Bay(k) - hw * 0.5f;
                    Flat(s, fr, 0, 1, a + (k == 0 ? 0f : cut), hy0 - cut, b - (k == bays ? 0f : cut), hy1 + cut, 0f);
                    Flat(s, fr, 2, 3, a, hy0, b, hy1, 0f);
                }
                for (int k = 0; k < bays; k++)
                {
                    Slope(s, fr, 0, 1, Bay(k), hc, hw + cut * 2f, hh + cut * 2f, 0f, hw, hh, -cut);
                    Slope(s, fr, 0, 1, Bay(k), hc, hw, hh, -cut, hw, hh, deep);
                    Slope(s, fr, 2, 3, Bay(k), hc, hw, hh, 0f, hw, hh, deep);
                }

                for (int k = 0; k < bays; k++)
                {
                    bool ajar = side > 0 && k == 1 + make, panel = side < 0 && k == 0;
                    var d = new Side(new Vector3(Bay(k), dcy, side * zl), Vector3.right, n);
                    if (ajar)
                    {
                        // one door is not shut: it swings out on its hinges at the low end, the seal shows behind it
                        s.Mat(DetailMat.Rubber);
                        Around(s, core, 0, 1, Bay(k) - hw * 0.5f, hy0, Bay(k) + hw * 0.5f, hy1, Bay(k) - hw * 0.5f + 0.022f, hy0 + 0.022f, Bay(k) + hw * 0.5f - 0.022f, hy1 - 0.022f, 0.006f);
                        const float open = 4f * Mathf.Deg2Rad;
                        Vector3 pin = d.P(-dw * 0.5f, 0f, 0f), along = Vector3.right * Mathf.Cos(open) + n * Mathf.Sin(open);
                        d = new Side(pin + along * (dw * 0.5f), along, n * Mathf.Cos(open) - Vector3.right * Mathf.Sin(open));
                    }
                    float back = -(zl - zc);
                    if (ajar)
                    {
                        s.Mat(DetailMat.DarkMetal);
                        for (int l = 0; l <= 3; l++)
                            if (On(s, l)) s.Quad(d.P(-dw * 0.5f, -dh * 0.5f, back), d.P(dw * 0.5f, -dh * 0.5f, back), d.P(dw * 0.5f, dh * 0.5f, back), d.P(-dw * 0.5f, dh * 0.5f, back), -d.Z);
                        Slope(s, d, 3, 3, 0f, 0f, dw, dh, back, dw, dh, 0f);
                    }
                    s.Mat(DetailMat.Host2);
                    bool low = side < 0 ? k >= 3 : k % 2 == 0, louvred = !panel && (side > 0 || k >= 2);
                    if (panel)
                    {
                        // door face round the window
                        float wy = -0.02f - dcy, ww = 0.42f, wh = 0.38f;
                        Slope(s, d, 0, 1, 0f, 0f, dw, dh, back, dw, dh, -0.004f);
                        Slope(s, d, 0, 1, 0f, 0f, dw, dh, -0.004f, dw - 0.008f, dh - 0.008f, 0f);
                        Slope(s, d, 2, 2, 0f, 0f, dw, dh, back, dw, dh, 0f);
                        Around(s, d, 0, 1, -dw * 0.5f + 0.004f, -dh * 0.5f + 0.004f, dw * 0.5f - 0.004f, dh * 0.5f - 0.004f, -ww * 0.5f, wy - wh * 0.5f, ww * 0.5f, wy + wh * 0.5f, 0f);
                        Around(s, d, 2, 3, -dw * 0.5f, -dh * 0.5f, dw * 0.5f, dh * 0.5f, -ww * 0.5f, wy - wh * 0.5f, ww * 0.5f, wy + wh * 0.5f, 0f);
                        ControlBay(s, d.At(0f, wy), back + 0.002f, h.Seed);
                        Label(s, d.At(r.Range(-0.004f, 0.004f), -0.44f - dcy, r.Range(-1.2f, 1.2f)), 0.18f, 0.11f, 0f, 4, h.Seed + 3);
                    }
                    else
                    {
                        Slope(s, d, 0, 1, 0f, 0f, dw, dh, back, dw, dh, -0.004f);
                        Slope(s, d, 0, 1, 0f, 0f, dw, dh, -0.004f, dw - 0.008f, dh - 0.008f, 0f);
                        Slope(s, d, 2, 2, 0f, 0f, dw, dh, back, dw, dh, 0f);
                        Flat(s, d, 0, 1, -dw * 0.5f + 0.004f, -dh * 0.5f + 0.004f, dw * 0.5f - 0.004f, dh * 0.5f - 0.004f, 0f);
                        Flat(s, d, 2, 3, -dw * 0.5f, -dh * 0.5f, dw * 0.5f, dh * 0.5f, 0f);
                        // pressed field: a shallow tray shape raised out of the sheet
                        float fw = louvred ? 0.42f : 0.36f, fh = louvred ? 0.46f : 1.00f, fy = louvred ? (low ? 0.20f - dcy : -0.44f - dcy) : 0f;
                        Plate(s, d, 0, 1, 0f, fy, fw, fh, 0f, 0.008f, 0.008f);
                        if (!louvred) Plate(s, d, 0, 0, 0f, fy, fw - 0.08f, fh - 0.08f, 0.008f, 0.012f, 0.004f);
                    }
                    if (louvred) Pressed(s, d, 0f, (low ? -0.42f : 0.20f) - dcy, 0.42f, 9, 0.048f, 0f, make == 0 && side < 0 && k == 3 ? 3 : -1);
                    // the dark fields that are left far away lie on the hood box
                    s.Mat(DetailMat.DarkMetal);
                    if (louvred) Bars(s, fr, 4, Bay(k) - 0.21f, Bay(k) + 0.21f, low ? -0.42f : 0.20f, 0.43f, 2, 0.055f, 0.002f);
                    if (panel) Flat(s, fr, 4, 4, Bay(k) - 0.21f, -0.21f, Bay(k) + 0.21f, 0.17f, 0.002f);
                    s.Mat(DetailMat.Host2);
                    if (side < 0 && k == 1) Label(s, d.At(0f, 0.447f - dcy, r.Range(-1.2f, 1.2f)), 0.24f, 0.086f, 0f, 3, h.Seed + 9);
                    if (make == 1 && side > 0 && k == 3)
                    {
                        // a repair plate over a hole
                        var patch = d.At(-0.035f, -0.40f - dcy, 3f);
                        s.Mat(DetailMat.Host);
                        Plate(s, patch, 0, 1, 0f, 0f, 0.22f, 0.16f, 0.008f, 0.011f, 0.001f);
                        Flat(s, patch, 2, 3, -0.11f, -0.08f, 0.11f, 0.08f, 0.010f);
                        s.Mat(DetailMat.DarkMetal);
                        for (int e = 0; e < 8; e++) Head(s, patch, (e < 6 ? (e % 3 - 1) * 0.095f : (e * 2 - 13) * 0.095f), e < 6 ? (e < 3 ? -0.065f : 0.065f) : 0f, 0.011f, 0.011f);
                    }
                    // latch at the free edge, two hinges at the low end of the door
                    SlamLatch(s, d.At(dw * 0.5f - 0.056f + r.Range(-0.002f, 0.002f), (panel ? -0.55f : -0.12f) - dcy, r.Range(-1.2f, 1.2f)), ajar ? 24f : 4f);
                    for (int e = -1; e <= 1; e += 2) HingeAt(s, d, -dw * 0.5f - gap * 0.5f, e * 0.42f + r.Range(-0.002f, 0.002f), 1f, zs - zl);
                }

                // drip rail over the doors
                s.Mat(DetailMat.Host2);
                for (int l = 0; l <= 2; l++)
                {
                    if (!On(s, l)) continue;
                    float hi = y1 - 0.028f, lo = y1 - 0.038f, lip = 0.024f;
                    Vector3 a = fr.P(x0, hi, 0f), b = fr.P(rad, hi, 0f), c = fr.P(rad, lo, lip), d = fr.P(x0, lo, lip), down = Vector3.up * -0.007f;
                    Vector3 up = fr.D(0f, lip, hi - lo).normalized;
                    s.Quad(a, b, c, d, up);
                    s.Quad(d, c, c + down, d + down, fr.Z);
                    s.Quad(d + down, c + down, b + down, a + down, -up);
                    s.Quad(a, d, d + down, a + down, -fr.X);
                    s.Quad(b, c, c + down, b + down, fr.X);
                }
                // screws of the canopy through the sill rail, and down the end posts
                s.Mat(DetailMat.DarkMetal);
                for (int k = 0; k < 8; k++) DetailKit.Bolt(s, fr.P(x0 + 0.16f + k * 0.42f, y0 + 0.055f, 0f), fr.Z, 0.012f, false, 0f, k * 0.9f);
                for (int k = 0; k < 5; k++)
                {
                    float y = Mathf.Lerp(y0 + 0.18f, y1 - 0.09f, k / 4f);
                    Head(s, fr, x0 + 0.028f, y, 0f, 0.012f); Head(s, fr, rad - 0.028f, y, 0f, 0.012f);
                }
            }

            // ---------------- roof: slab with a rounded edge and three raised joints
            s.Mat(DetailMat.Host2);
            float rx0 = x0 - 0.040f, rx1 = rad + 0.030f, roof = y1 + 0.032f, rz = zf + 0.052f;
            DetailKit.Box(s, new Vector3((rx0 + rx1) * 0.5f, y1 + 0.014f, 0f), new Vector3(rx1 - rx0, 0.036f, rz * 2f), 0.012f);
            for (int k = 0; k < 3; k++) DetailKit.Box(s, new Vector3(-0.45f + k * 0.70f, roof + 0.006f, 0f), new Vector3(0.030f, 0.012f, rz * 2f - 0.026f), 0.004f, Faces.Bottom);

            // ---------------- radiator end: end wall, proud frame, upright fins over a dark core, rain hood
            {
                var end = new Side(new Vector3(rad, 0f, 0f), Vector3.back, Vector3.right);
                float gw = zf * 2f - 0.16f, gh = tall - 0.18f, w = zs * 2f;
                s.Mat(DetailMat.Host2);
                Slope(s, end, 0, 3, 0f, mid, w, tall, -0.012f, w, tall, 0.001f);
                Slope(s, end, 0, 1, 0f, mid, w, tall, 0.001f, w - 0.008f, tall - 0.008f, 0.005f);
                Around(s, end, 0, 1, -w * 0.5f + 0.004f, y0 + 0.004f, w * 0.5f - 0.004f, y1 - 0.004f, -gw * 0.5f, mid - gh * 0.5f, gw * 0.5f, mid + gh * 0.5f, 0.005f);
                Around(s, end, 2, 3, -w * 0.5f, y0, w * 0.5f, y1, -gw * 0.5f, mid - gh * 0.5f, gw * 0.5f, mid + gh * 0.5f, 0.001f);
                float proud = ex - rad - 0.010f;
                Slope(s, end, 0, 1, 0f, mid, gw + 0.034f, gh + 0.034f, 0.005f, gw + 0.016f, gh + 0.016f, proud);
                Slope(s, end, 2, 2, 0f, mid, gw + 0.034f, gh + 0.034f, 0.001f, gw + 0.016f, gh + 0.016f, proud);
                Slope(s, end, 0, 2, 0f, mid, gw + 0.016f, gh + 0.016f, proud, gw - 0.084f, gh - 0.084f, proud);
                Slope(s, end, 0, 2, 0f, mid, gw - 0.084f, gh - 0.084f, proud, gw - 0.084f, gh - 0.084f, -0.002f);
                Slope(s, end, 3, 3, 0f, mid, gw, gh, 0.001f, gw, gh, -0.003f);
                s.Mat(DetailMat.Rubber);
                Flat(s, end, 0, 3, -gw * 0.5f, mid - gh * 0.5f, gw * 0.5f, mid + gh * 0.5f, -0.003f);
                Flat(s, end, 4, 4, -gw * 0.5f, mid - gh * 0.5f, gw * 0.5f, mid + gh * 0.5f, 0.002f);
                s.Mat(DetailMat.DarkMetal);
                float fin = gw - 0.084f;
                for (int k = 1; k < 30; k++) Block(s, 0, 1, end.P(-fin * 0.5f + fin * k / 30f, mid, 0.006f), new Vector3(0.010f, gh - 0.074f, 0.016f), end.Q, Faces.Back | Faces.Top | Faces.Bottom);
                // the bars of the core are bare steel, so that it reads as a radiator and not as a black hole
                s.Mat(DetailMat.Paint);
                for (int k = 1; k < 4; k++) Block(s, 0, 2, end.P(0f, mid - gh * 0.5f + gh * k / 4f, 0.018f), new Vector3(fin, 0.024f, 0.008f), end.Q, Faces.Back | Faces.Ends);
                s.Mat(DetailMat.DarkMetal);
                for (int k = 0; k < 8; k++)
                {
                    int i = k < 3 ? k - 1 : k < 6 ? k - 4 : 0;
                    float u = k < 6 ? (k < 3 ? -1f : 1f) * (gw * 0.5f - 0.017f) : 0f, y = k < 6 ? mid + i * gh * 0.40f : mid + (k == 6 ? -1f : 1f) * (gh * 0.5f - 0.017f);
                    DetailKit.Bolt(s, end.P(u, y, proud), end.Z, 0.010f, false, 0f, k);
                }
                // filler hood of the coolant over the fins
                s.Mat(DetailMat.Host2);
                for (int l = 0; l <= 2; l++)
                {
                    if (!On(s, l)) continue;
                    float u = gw * 0.5f + 0.03f, a = mid + gh * 0.5f + 0.060f, b = mid + gh * 0.5f + 0.028f, o = ex - rad - 0.001f;
                    Vector3 p0 = end.P(-u, a, 0.004f), p1 = end.P(u, a, 0.004f), p2 = end.P(u, b, o), p3 = end.P(-u, b, o), down = Vector3.up * -0.008f;
                    Vector3 up = end.D(0f, o, a - b).normalized;
                    s.Quad(p0, p1, p2, p3, up);
                    s.Quad(p3, p2, p2 + down, p3 + down, end.Z);
                    s.Quad(p3 + down, p2 + down, p1 + down, p0 + down, -up);
                    s.Tri(p0, p3, p3 + down, -end.X); s.Tri(p0, p3 + down, p0 + down, -end.X);
                    s.Tri(p1, p2, p2 + down, end.X); s.Tri(p1, p2 + down, p1 + down, end.X);
                }
            }

            // ---------------- other end: a wide service door with slots, the outlet box and its cables
            {
                var end = new Side(new Vector3(x0, 0f, 0f), Vector3.forward, Vector3.left);
                float w = zs * 2f, lw = 1.28f, lh = 1.24f, ly = y0 + 0.11f + lh * 0.5f, ow = lw + gap * 2f, oh = lh + gap * 2f, face = 0.033f, door = 0.018f;
                s.Mat(DetailMat.Host2);
                Slope(s, end, 0, 3, 0f, mid, w, tall, -0.004f, w, tall, face - 0.004f);
                Slope(s, end, 0, 1, 0f, mid, w, tall, face - 0.004f, w - 0.008f, tall - 0.008f, face);
                Around(s, end, 0, 1, -w * 0.5f + 0.004f, y0 + 0.004f, w * 0.5f - 0.004f, y1 - 0.004f, -ow * 0.5f, ly - oh * 0.5f, ow * 0.5f, ly + oh * 0.5f, face);
                Around(s, end, 2, 3, -w * 0.5f, y0, w * 0.5f, y1, -ow * 0.5f, ly - oh * 0.5f, ow * 0.5f, ly + oh * 0.5f, face - 0.004f);
                Slope(s, end, 0, 1, 0f, ly, ow, oh, face, ow, oh, 0.002f);
                Slope(s, end, 2, 3, 0f, ly, ow, oh, face - 0.004f, ow, oh, 0.002f);
                s.Mat(DetailMat.DarkMetal);
                Flat(s, end, 0, 3, -ow * 0.5f, ly - oh * 0.5f, ow * 0.5f, ly + oh * 0.5f, 0.002f);
                s.Mat(DetailMat.Host2);
                var d = end.At(0f, ly);
                Plate(s, d, 0, 1, 0f, 0f, lw, lh, 0.002f, door, 0.004f);
                Flat(s, d, 2, 3, -lw * 0.5f, -lh * 0.5f, lw * 0.5f, lh * 0.5f, door);
                Pressed(s, d, 0f, 0.27f, 0.92f, 11, 0.050f, door);
                var leaf = end.At(0f, ly); leaf.O += end.Z * door;
                for (int e = -1; e <= 1; e += 2) HingeAt(s, leaf, -lw * 0.5f - gap * 0.5f, e * 0.42f, 1f, face - door);
                SlamLatch(s, leaf.At(lw * 0.5f - 0.07f, -0.20f, r.Range(-1.2f, 1.2f)));
                Label(s, leaf.At(0.22f, -0.20f, r.Range(-1.2f, 1.2f)), 0.20f, 0.12f, 0f, 4, h.Seed + 17);

                // outlet box with a lid that hangs a little open
                var box = leaf.At(-0.33f, -0.42f);
                s.Mat(DetailMat.DarkMetal);
                Plate(s, box, 0, 2, 0f, 0f, 0.34f, 0.22f, 0f, 0.034f, 0.004f);
                Flat(s, box, 3, 3, -0.17f, -0.11f, 0.17f, 0.11f, 0.034f);
                var lid = box.Q * Quaternion.AngleAxis(-2f, Vector3.right);
                Vector3 hang = box.P(0f, 0.098f, 0.038f);
                s.Mat(DetailMat.Paint);
                Block(s, 0, 2, hang + lid * new Vector3(0f, -0.096f, 0f), new Vector3(0.30f, 0.19f, 0.004f), lid, Faces.Back);
                s.Mat(DetailMat.DarkMetal);
                for (int e = -1; e <= 1; e += 2) Turn(s, 0, 1, hang + box.X * (e * 0.10f - 0.02f), box.X, 6, R(0f, 0f), R(0.007f, 0f), R(0.007f, 0.040f), R(0f, 0.040f));
                Block(s, 0, 0, hang + lid * new Vector3(0f, -0.175f, 0.002f), new Vector3(0.05f, 0.018f, 0.006f), lid, Faces.Back);
                s.Mat(DetailMat.Rubber);
                float lie = foot + 0.016f, over = -ex - 0.015f;
                for (int k = 0; k < 3; k++)
                {
                    Vector3 p = box.P(-0.09f + k * 0.09f, -0.11f, 0.018f);
                    Turn(s, 0, 1, p + Vector3.up * 0.004f, Vector3.down, 8, R(0f, 0f), R(0.021f, 0f), R(0.021f, 0.012f), R(0.016f, 0.016f), R(0.016f, 0.034f), R(0f, 0.034f));
                    // down past the end beam, then loose over the floor and away along the front
                    float h0 = lie + k * 0.003f;
                    var lay = k == 0 ? new[] { new Vector2(over - 0.07f, p.z - 0.12f), new Vector2(over - 0.13f, -sk + 0.16f), new Vector2(over - 0.01f, -sk - 0.11f), new Vector2(x0 + 0.34f, -sk - 0.17f), new Vector2(x0 + 0.78f, -sk - 0.10f), new Vector2(x0 + 0.98f, -sk + 0.03f) }
                        : k == 1 ? new[] { new Vector2(over - 0.08f, p.z - 0.05f), new Vector2(over - 0.25f, p.z - 0.31f), new Vector2(over - 0.20f, -sk - 0.13f), new Vector2(x0 + 0.12f, -sk - 0.30f), new Vector2(x0 + 0.52f, -sk - 0.19f), new Vector2(x0 + 0.66f, -sk + 0.03f) }
                        : new[] { new Vector2(over - 0.09f, p.z + 0.11f), new Vector2(over - 0.33f, p.z - 0.02f), new Vector2(over - 0.42f, -sk + 0.11f), new Vector2(over - 0.25f, -sk - 0.27f), new Vector2(x0 + 0.20f, -sk - 0.48f) };
                    for (int i = 0; i < lay.Length; i++) lay[i] += new Vector2(r.Range(-0.025f, 0.025f), r.Range(-0.025f, 0.025f));
                    var path = new Vector3[5 + (lay.Length - 1) * 4 + 1];
                    path[0] = p; path[1] = p + Vector3.down * 0.07f; path[2] = new Vector3(over, y0 + 0.02f, p.z); path[3] = new Vector3(over - 0.008f, foot + 0.11f, p.z); path[4] = new Vector3(over - 0.04f, h0 + 0.012f, p.z + (k - 1) * 0.05f);
                    for (int i = 0; i + 1 < lay.Length; i++)
                        for (int e = 0; e < 4; e++)
                        {
                            // a smooth line through the places it was dropped at
                            Vector2 before = lay[Mathf.Max(0, i - 1)], from = lay[i], to = lay[i + 1], after = lay[Mathf.Min(lay.Length - 1, i + 2)];
                            float t = e * 0.25f;
                            Vector2 q = 0.5f * (2f * from + (to - before) * t + (2f * before - 5f * from + 4f * to - after) * (t * t) + (3f * from - before - 3f * to + after) * (t * t * t));
                            path[5 + i * 4 + e] = new Vector3(q.x, h0, q.y);
                        }
                    path[path.Length - 1] = new Vector3(lay[lay.Length - 1].x, h0, lay[lay.Length - 1].y);
                    // every point close by, fewer of them further out
                    Vector3[] Thin(int every)
                    {
                        var o = new System.Collections.Generic.List<Vector3> { path[0], path[1], path[2], path[4] };
                        for (int i = 4 + every; i < path.Length - 1; i += every) o.Add(path[i]);
                        o.Add(path[path.Length - 1]);
                        return o.ToArray();
                    }
                    Wire(s, 0, 0, 6, 0.0135f, path);
                    Wire(s, 1, 1, 4, 0.0140f, path);
                    Wire(s, 2, 2, 3, 0.0150f, Thin(2));
                    Wire(s, 3, 3, 3, 0.0150f, Thin(4));
                    if (k != 2) continue;
                    // the plug of the loose lead
                    Vector3 end2 = path[path.Length - 1], way = (end2 - path[path.Length - 2]).normalized;
                    Turn(s, 0, 2, end2 - way * 0.01f, way, 8, R(0f, 0f), R(0.019f, 0f), R(0.019f, 0.050f), R(0.028f, 0.056f), R(0.028f, 0.105f), R(0.016f, 0.115f), R(0f, 0.115f));
                }
            }

            // ---------------- skid: channel sides with fork pockets that go in, closed end beams
            {
                s.Mat(DetailMat.DarkMetal);
                float zw = sk - 0.010f, e = ex - 0.068f, py = foot + 0.075f;
                const float pw = 0.22f, ph = 0.09f, lip = 0.014f, pocket = 0.125f, flange = 0.007f;
                for (int side = -1; side <= 1; side += 2)
                {
                    var f = new Side(Vector3.zero, Vector3.right, new Vector3(0f, 0f, side));
                    // top flange with the ledge of the deck, bottom flange
                    for (int l = 0; l <= 3; l++)
                    {
                        if (!On(s, l)) continue;
                        float inner = zs - 0.012f;
                        s.Quad(f.P(-e, y0, inner), f.P(e, y0, inner), f.P(e, y0, sk), f.P(-e, y0, sk), Vector3.up);
                        s.Quad(f.P(-e, y0 - flange, sk), f.P(e, y0 - flange, sk), f.P(e, y0, sk), f.P(-e, y0, sk), f.Z);
                        s.Quad(f.P(-e, y0 - flange, zw), f.P(e, y0 - flange, zw), f.P(e, y0 - flange, sk), f.P(-e, y0 - flange, sk), Vector3.down);
                        s.Quad(f.P(-e, foot, sk), f.P(e, foot, sk), f.P(e, foot + flange, sk), f.P(-e, foot + flange, sk), f.Z);
                        s.Quad(f.P(-e, foot + flange, zw), f.P(e, foot + flange, zw), f.P(e, foot + flange, sk), f.P(-e, foot + flange, sk), Vector3.up);
                    }
                    // web round the two holes
                    float a = -0.5f - pw * 0.5f, b = -0.5f + pw * 0.5f, c = 0.5f - pw * 0.5f, d = 0.5f + pw * 0.5f, lo = foot + flange, hi = y0 - flange;
                    Flat(s, f, 0, 2, -e, lo, a, hi, zw); Flat(s, f, 0, 2, b, lo, c, hi, zw); Flat(s, f, 0, 2, d, lo, e, hi, zw);
                    for (int i = -1; i <= 1; i += 2)
                    {
                        float cx = i * 0.5f;
                        Flat(s, f, 0, 2, cx - pw * 0.5f, lo, cx + pw * 0.5f, py - ph * 0.5f, zw); Flat(s, f, 0, 2, cx - pw * 0.5f, py + ph * 0.5f, cx + pw * 0.5f, hi, zw);
                        // welded collar, sleeve, dark end
                        Slope(s, f, 0, 2, cx, py, pw + lip * 2f, ph + lip * 2f, zw, pw + lip * 2f - 0.006f, ph + lip * 2f - 0.006f, sk);
                        Slope(s, f, 0, 2, cx, py, pw + lip * 1.2f, ph + lip * 1.2f, sk, pw, ph, sk);
                        s.Mat(DetailMat.DarkMetal);
                        Slope(s, f, 0, 2, cx, py, pw + lip * 2f - 0.006f, ph + lip * 2f - 0.006f, sk, pw + lip * 1.2f, ph + lip * 1.2f, sk);
                        Slope(s, f, 0, 2, cx, py, pw, ph, sk, pw, ph, sk - pocket);
                        s.Mat(DetailMat.Rubber);
                        Flat(s, f, 0, 2, cx - pw * 0.5f, py - ph * 0.5f, cx + pw * 0.5f, py + ph * 0.5f, sk - pocket);
                        s.Mat(DetailMat.DarkMetal);
                    }
                    Flat(s, f, 3, 3, -e, lo, e, hi, zw);
                    s.Mat(DetailMat.Rubber);
                    for (int i = -1; i <= 1; i += 2) Flat(s, f, 3, 3, i * 0.5f - pw * 0.5f, py - ph * 0.5f, i * 0.5f + pw * 0.5f, py + ph * 0.5f, zw + 0.002f);
                    // tie down eyes near the corners, an earth stud
                    for (int i = -1; i <= 1; i += 2)
                    {
                        s.Mat(DetailMat.DarkMetal);
                        var t = f.At(i * (e - 0.09f), py);
                        Plate(s, t, 0, 1, 0f, 0f, 0.075f, 0.085f, zw, zw + 0.008f, 0.003f);
                        s.Mat(DetailMat.Rubber);
                        Turn(s, 0, 1, t.P(0f, 0f, zw + 0.0082f), t.Z, 8, R(0.018f, 0f), R(0f, 0f));
                    }
                    s.Mat(DetailMat.Paint);
                    Turn(s, 0, 0, f.P(-e + 0.20f, py, zw), f.Z, 8, R(0.012f, 0f), R(0.012f, 0.003f), R(0.006f, 0.003f), R(0.006f, 0.010f), R(0f, 0.010f));
                    s.Mat(DetailMat.DarkMetal);
                }
                for (int i = -1; i <= 1; i += 2) DetailKit.Box(s, new Vector3(i * (ex - 0.0375f), foot + 0.075f, 0f), new Vector3(0.075f, 0.15f, sk * 2f), 0.006f, Faces.Bottom);
                // fuel filler with its lockable cap on the front ledge
                Vector3 fill = new Vector3(ex - 0.40f, y0, -(sk - 0.046f));
                Turn(s, 0, 2, fill, Vector3.up, 12, R(0.034f, 0f), R(0.034f, 0.022f), R(0.045f, 0.025f), R(0.045f, 0.046f), R(0.038f, 0.052f), R(0f, 0.052f));
                for (int k = -1; k <= 1; k += 2) Block(s, 0, 1, fill + new Vector3(k * 0.022f, 0.058f, 0f), new Vector3(0.014f, 0.012f, 0.022f), Quaternion.identity, Faces.Bottom);
                s.Mat(DetailMat.Paint);
                Block(s, 0, 1, fill + new Vector3(0f, 0.055f, 0f), new Vector3(0.020f, 0.006f, 0.008f), Quaternion.identity, Faces.Bottom);
            }

            // ---------------- exhaust: flange, silencer stub with a clamp band, outlet with a weighted rain flap
            {
                float px = -z.x * 0.25f, pz = z.z * 0.2f, top = z.y * 0.5f - 0.040f;
                Vector3 at = new Vector3(px, roof, pz);
                s.Mat(DetailMat.Host);
                DetailKit.Box(s, at + Vector3.up * 0.005f, new Vector3(0.27f, 0.010f, 0.27f), 0.002f, Faces.Bottom);
                float up = top - roof;
                DetailKit.Lathe(s, at, Vector3.up, new[] { R(0.112f, 0.010f), R(0.112f, 0.018f), R(0.093f, 0.052f), R(0.090f, 0.056f), R(0.090f, up - 0.228f), R(0.060f, up - 0.200f), R(0.057f, up - 0.196f), R(0.057f, up - 0.004f), R(0.054f, up), R(0.049f, up), R(0.049f, up - 0.07f) }, 16);
                s.Mat(DetailMat.DarkMetal);
                Turn(s, 0, 2, at + Vector3.up * (up - 0.07f), Vector3.up, 10, R(0.049f, 0f), R(0f, 0f));
                for (int k = 0; k < 4; k++) DetailKit.Bolt(s, at + new Vector3(((k & 1) * 2 - 1) * 0.11f, 0.010f, ((k & 2) - 1) * 0.11f), Vector3.up, 0.012f, false, 0f, k);
                // clamp band with its two lugs
                Turn(s, 0, 2, at + Vector3.up * 0.082f, Vector3.up, 16, R(0.090f, 0f), R(0.096f, 0.003f), R(0.096f, 0.030f), R(0.090f, 0.033f));
                for (int k = -1; k <= 1; k += 2) Block(s, 0, 1, at + new Vector3(0.108f, 0.098f, k * 0.011f), new Vector3(0.028f, 0.032f, 0.008f), Quaternion.identity);
                Turn(s, 0, 0, at + new Vector3(0.112f, 0.098f, -0.022f), Vector3.forward, 6, R(0f, 0f), R(0.008f, 0f), R(0.008f, 0.044f), R(0f, 0.044f));
                // flap: hinged on the rim, held 14 degrees open, the weight on an arm behind the hinge
                s.Mat(DetailMat.Host);
                var tilt = Quaternion.AngleAxis(14f, Vector3.forward);
                Vector3 pin = new Vector3(px - 0.066f, top + 0.002f, pz), along = tilt * Vector3.right, flapUp = tilt * Vector3.up;
                Turn(s, 0, 2, pin + along * 0.068f, flapUp, 16, R(0f, 0f), R(0.064f, 0f), R(0.068f, 0.002f), R(0.064f, 0.005f), R(0f, 0.008f));
                Turn(s, 3, 3, pin + along * 0.068f, flapUp, 6, R(0f, 0f), R(0.068f, 0f), R(0f, 0.008f));
                s.Mat(DetailMat.DarkMetal);
                Turn(s, 0, 1, pin - new Vector3(0f, 0f, 0.038f), Vector3.forward, 8, R(0f, 0f), R(0.007f, 0f), R(0.007f, 0.076f), R(0f, 0.076f));
                for (int k = -1; k <= 1; k += 2) Block(s, 0, 1, new Vector3(px - 0.062f, top - 0.012f, pz + k * 0.030f), new Vector3(0.016f, 0.030f, 0.006f), Quaternion.identity);
                Block(s, 0, 1, pin - along * 0.036f, new Vector3(0.072f, 0.007f, 0.020f), tilt);
                Block(s, 0, 2, pin - along * 0.076f, new Vector3(0.032f, 0.032f, 0.032f), tilt);
            }

            // ---------------- four lifting eyes near the corners of the roof
            for (int k = 0; k < 4; k++)
            {
                Vector3 c = new Vector3(((k & 1) * 2 - 1) * (z.x * 0.5f - 0.35f), roof, ((k & 2) - 1) * 0.55f);
                s.Mat(DetailMat.DarkMetal);
                Block(s, 0, 2, c + Vector3.up * 0.005f, new Vector3(0.13f, 0.010f, 0.11f), Quaternion.identity, Faces.Bottom);
                var path = new[] { c + new Vector3(-0.040f, 0.006f, 0f), c + new Vector3(-0.040f, 0.072f, 0f), c + new Vector3(-0.022f, 0.098f, 0f), c + new Vector3(0.022f, 0.098f, 0f), c + new Vector3(0.040f, 0.072f, 0f), c + new Vector3(0.040f, 0.006f, 0f) };
                DetailKit.Tube(s, path, 0.0115f, 0f, false, 8);
                for (int i = -1; i <= 1; i += 2) DetailKit.Bolt(s, c + new Vector3(0f, 0.010f, i * 0.036f), Vector3.up, 0.012f, false, 0f, k + i);
            }

            // ---------------- far away: the hood and the skid are two boxes
            s.Mat(DetailMat.Host2);
            Block(s, 4, 4, new Vector3((x0 + rad) * 0.5f - 0.017f, mid, 0f), new Vector3(rad - x0 + 0.026f, tall, zs * 2f), Quaternion.identity, Faces.Bottom | Faces.Top);
            s.Mat(DetailMat.DarkMetal);
            Block(s, 4, 4, new Vector3(0f, foot + 0.075f, 0f), new Vector3(ex * 2f - 0.15f, 0.15f, sk * 2f), Quaternion.identity, Faces.Bottom | Faces.Ends);
            s.End();
        }
    }
}
