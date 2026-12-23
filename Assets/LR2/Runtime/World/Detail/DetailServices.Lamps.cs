using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    internal sealed partial class DetailServices
    {
        // ------------------------------------------------------------------------------------------------ the lamps (shared meshes)

        /// <summary>
        /// Weatherproof fitting for two tubes of 1.2 m round the plain housing (1.34 x 0.05 x 0.17, y 0 to 0.05 here; the tubes lie at
        /// y = -0.016, z = +-0.042): reflector with hemmed edges, deep end caps, tube holders and lamp caps, side clips, straps with rod
        /// sockets, cable gland, ballast cover. Variants: wire guard; end cap gone and one wing of the reflector bent.
        /// </summary>
        private static void Fitting(DetailSink s, int seed)
        {
            // the seed of a shared mesh is fixed per key: of the four meshes two are plain, one has the guard, one is broken open
            int kind = (uint)seed % 3u == 2u ? 2 : (seed & 1) == 0 ? 1 : 0;
            var rng = new DetailRng(seed, 31);
            s.Begin(DetailMat.DarkMetal);
            for (int e = -1; e <= 1; e += 2)
            {
                if (kind == 2 && e > 0)
                {
                    // open end: ballast wires hang out
                    DetailKit.Tube(s, new[] { V(0.66f, 0.03f, 0.03f), V(0.70f, 0.025f, 0.035f), V(0.715f, -0.03f, 0.03f), V(0.70f, -0.09f, 0.045f) }, 0.0028f, 0.02f, true, 6);
                    DetailKit.Tube(s, new[] { V(0.66f, 0.03f, 0.01f), V(0.69f, 0.03f, 0.005f), V(0.705f, -0.02f, 0.01f), V(0.72f, -0.06f, 0f) }, 0.0028f, 0.02f, true, 6);
                }
                // end cap: wider and deeper than the reflector, which runs into it
                else DetailKit.Slab(s, new[] { P(-0.092f, 0.058f), P(-0.098f, 0.044f), P(-0.114f, -0.032f), P(-0.106f, -0.046f), P(0.106f, -0.046f), P(0.114f, -0.032f), P(0.098f, 0.044f), P(0.092f, 0.058f) }, 0.044f, V(e * 0.656f, 0f, 0f), Quaternion.LookRotation(X * e, Y));
                // strap under which the rod holds it, and the socket of the rod on it
                DetailKit.Box(s, V(e * 0.45f, 0.028f, 0f), V(0.03f, 0.064f, 0.182f), 0f, DetailKit.Faces.Bottom);
                DetailKit.Lathe(s, V(e * 0.45f, 0.06f, 0f), Y, new[] { P(0.014f, 0f), P(0.014f, 0.008f), P(0.0095f, 0.026f) }, 6);
                for (int k = -1; k <= 1; k += 2)
                {
                    // holder of the tube and the metal cap on the end of the tube
                    Small(s, 1, V(e * 0.628f, -0.012f, k * 0.042f), V(0.018f, 0.042f, 0.032f), Quaternion.identity, DetailKit.Faces.Top);
                    // (closed at the end of the tube where the cap of the fitting is gone)
                    DetailKit.Lathe(s, V(e * 0.62f, -0.016f, k * 0.042f), X * -e, kind == 2 && e > 0 ? new[] { P(0f, 0f), P(0.0148f, 0f), P(0.0148f, 0.022f) } : new[] { P(0.0148f, 0f), P(0.0148f, 0.022f) }, 6);
                }
                // wire clip that holds one tube
                DetailKit.Tube(s, new[] { V(e * 0.33f, 0f, e * 0.042f - 0.016f), V(e * 0.33f, -0.031f, e * 0.042f - 0.011f), V(e * 0.33f, -0.031f, e * 0.042f + 0.011f), V(e * 0.33f, 0f, e * 0.042f + 0.016f) }, 0.0018f, 0f, false, 4);
            }
            // toggle clips that once held the diffuser, one of them left hanging open; a lip along the foot of each side
            int open = rng.Int(0, 8);
            for (int k = -1; k <= 1; k += 2)
            {
                Small(s, 1, V(0f, 0.002f, k * 0.0885f), V(1.272f, 0.008f, 0.007f), Quaternion.identity, DetailKit.Faces.Ends | (k > 0 ? DetailKit.Faces.Back : DetailKit.Faces.Front));
                for (int i = 0; i < 4; i++)
                {
                    float x = -0.5f + i * 0.333f + rng.Range(-0.008f, 0.008f);
                    bool hangs = (k + 1) * 2 + i == open;
                    // swings about its upper edge
                    var q = hangs ? Quaternion.Euler(-35f * k, 0f, 0f) : Quaternion.identity;
                    var top = V(x, 0.037f, k * 0.088f);
                    var skip = hangs ? DetailKit.Faces.None : k > 0 ? DetailKit.Faces.Back : DetailKit.Faces.Front;
                    Small(s, 1, top + q * V(0f, -0.017f, 0f), V(0.028f, 0.034f, 0.006f), q, skip);
                    Small(s, 1, top + q * V(0f, -0.036f, k * 0.0025f), V(0.028f, 0.007f, 0.011f), q, hangs ? DetailKit.Faces.None : DetailKit.Faces.Top | (k > 0 ? DetailKit.Faces.Back : DetailKit.Faces.Front));
                }
            }
            // gland, the starter beside the tubes and the cover of the ballast on top
            DetailKit.Lathe(s, V(0.58f, 0.05f, 0.03f), Y, new[] { P(0.013f, 0f), P(0.013f, 0.012f), P(0.009f, 0.016f), P(0.009f, 0.03f), P(0f, 0.03f) }, 6);
            DetailKit.Drum(s, V(-0.5f, 0f, 0f), -Y, 0.0105f, 0.022f, 0f, 6, false);
            Small(s, 1, V(-0.09f, 0.0545f, 0f), V(0.56f, 0.011f, 0.07f), Quaternion.identity, DetailKit.Faces.Bottom);
            // reflector: two wings and a ridge between the tubes, 1.8 mm sheet, the outer edges turned back in
            s.Mat(DetailMat.Paint);
            float bent = kind == 2 ? -0.05f : 0f;
            var sheet = new[] {
                // underside, from hem to hem
                P(-0.1f, -0.03f + bent), P(-0.108f, -0.036f + bent), P(-0.086f, -0.003f), P(-0.02f, -0.003f), P(0f, -0.022f), P(0.02f, -0.003f), P(0.086f, -0.003f), P(0.108f, -0.036f), P(0.1f, -0.03f),
                // back over the top side
                P(0.1f, -0.0318f), P(0.108f, -0.0378f), P(0.1096f, -0.0366f), P(0.086f, -0.0012f), P(0.02f, -0.0012f), P(0f, -0.0202f), P(-0.02f, -0.0012f), P(-0.086f, -0.0012f), P(-0.1096f, -0.0366f + bent), P(-0.108f, -0.0378f + bent), P(-0.1f, -0.0318f + bent) };
            DetailKit.Bar(s, new DetailSection(sheet), V(-0.636f, 0f, 0f), V(0.636f, 0f, 0f), Y, kind == 2);
            if (kind == 1)
            {
                // wire guard: hoops from the housing round the tubes, long wires whose ends turn up into the caps
                s.Mat(DetailMat.DarkMetal);
                for (int i = 0; i < 4; i++)
                {
                    float x = -0.48f + i * 0.32f;
                    DetailKit.Tube(s, new[] { V(x, 0.04f, -0.085f), V(x, 0.04f, -0.112f), V(x, -0.045f, -0.112f), V(x, -0.074f, -0.07f), V(x, -0.074f, 0.07f), V(x, -0.045f, 0.112f), V(x, 0.04f, 0.112f), V(x, 0.04f, 0.085f) }, 0.0025f, 0f, false, 4);
                }
                int kinked = rng.Int(0, 2);
                float kx = rng.Range(-0.35f, 0.35f);
                for (int k = -1; k <= 1; k += 2)
                {
                    DetailKit.Tube(s, new[] { V(-0.645f, -0.02f, k * 0.094f), V(-0.61f, -0.02f, k * 0.113f), V(0.61f, -0.02f, k * 0.113f), V(0.645f, -0.02f, k * 0.094f) }, 0.0025f, 0f, false, 4);
                    var low = new List<Vector3> { V(-0.645f, -0.042f, k * 0.045f), V(-0.61f, -0.076f, k * 0.045f) };
                    if ((k > 0 ? 1 : 0) == kinked) { low.Add(V(kx - 0.09f, -0.076f, k * 0.045f)); low.Add(V(kx, -0.061f, k * 0.04f)); low.Add(V(kx + 0.09f, -0.076f, k * 0.045f)); }
                    low.Add(V(0.61f, -0.076f, k * 0.045f)); low.Add(V(0.645f, -0.042f, k * 0.045f));
                    DetailKit.Tube(s, low, 0.0025f, 0f, false, 4);
                }
            }
            s.End();
        }

        /// <summary>
        /// Sodium floodlight round the plain parts of the lamp. Metres of the lamp: wall at z = 0, back box to z = 0.07, hood over it, glass box
        /// 0.24 x 0.11 up to z = 0.16. Added: housing, cheeks and floor round the glass so that it shines to the front only, frame with hinges
        /// and clips, skirts and drip lip of the hood, cooling ribs, fixing ears, yoke, wire guard, gland.
        /// </summary>
        private static void Flood(DetailSink s, int seed)
        {
            s.At = DetailSink.Matrix(V(0f, -0.02f, -0.13f), X, Y, Z);
            s.Begin(DetailMat.DarkMetal);
            // housing behind the glass
            DetailKit.Box(s, V(0f, 0.03f, 0.10f), V(0.262f, 0.055f, 0.10f), 0.006f);
            // body round the glass
            for (int e = -1; e <= 1; e += 2) Small(s, 3, V(e * 0.125f, -0.039f, 0.109f), V(0.008f, 0.088f, 0.098f), Quaternion.identity, DetailKit.Faces.Top | DetailKit.Faces.Back);
            Small(s, 3, V(0f, -0.079f, 0.109f), V(0.25f, 0.008f, 0.098f), Quaternion.identity, DetailKit.Faces.Back | DetailKit.Faces.Ends);
            // frame in front of the glass
            DetailKit.Frame(s, V(0f, -0.086f, 0.160f), 0.268f, 0.136f, Quaternion.identity, DetailSection.Rebate(0.018f, 0.018f, 0.006f, 0.008f), true);
            // lip along the front of the hood, where the rain drops off
            var pitch = Quaternion.Euler(14f, 0f, 0f);
            Small(s, 1, V(0f, 0.046f, 0.251f), V(0.322f, 0.012f, 0.006f), pitch, DetailKit.Faces.None);
            int dent = (seed & 4) != 0 ? 1 : 0;
            for (int e = -1; e <= 1; e += 2)
            {
                // skirt of the hood, one of them knocked in; a hinge of the frame
                Skirt(s, e * 0.1585f, e == dent);
                Small(s, 1, V(e * 0.08f, 0.052f, 0.168f), V(0.036f, 0.011f, 0.011f), Quaternion.Euler(45f, 0f, 0f), DetailKit.Faces.None);
                DetailKit.Box(s, V(e * 0.09f, -0.09f, 0.158f), V(0.02f, 0.014f, 0.032f));
                // yoke: cheek, pivot knob, foot on the wall
                DetailKit.Slab(s, new[] { P(0.0f, 0.045f), P(0.0f, -0.045f), P(0.075f, -0.04f), P(0.115f, -0.018f), P(0.115f, 0.018f), P(0.075f, 0.04f) }, 0.005f, V(e * 0.156f, 0.0f, 0.002f), Quaternion.LookRotation(X * -1f, Y), 0f);
                DetailKit.Drum(s, V(e * 0.158f, 0f, 0.092f), X * e, 0.015f, 0.009f, 0f, 8, false);
                DetailKit.Box(s, V(e * 0.166f, 0f, 0.004f), V(0.024f, 0.088f, 0.007f), 0f, DetailKit.Faces.Back);
                // ears by which the back box is screwed to the wall, one screw may be gone
                for (int k = -1; k <= 1; k += 2)
                {
                    Small(s, 1, V(e * 0.164f, k * 0.078f, 0.0045f), V(0.03f, 0.026f, 0.009f), Quaternion.identity, DetailKit.Faces.Back);
                    if ((seed & 1) == 0 || e < 0 || k < 0) Small(s, 1, V(e * 0.167f, k * 0.078f, 0.0105f), V(0.011f, 0.011f, 0.004f), Quaternion.Euler(0f, 0f, 20f + 25f * k), DetailKit.Faces.Back);
                }
            }
            // cooling ribs under the back box (the gland sits between them)
            for (int i = 0; i < 5; i++) Small(s, 1, V(i < 4 ? -0.1f + i * 0.037f : 0.105f, -0.105f, 0.037f), V(0.008f, 0.012f, 0.058f), Quaternion.identity, DetailKit.Faces.Top | DetailKit.Faces.Back);
            // lid of the back box
            DetailKit.Box(s, V(0f, -0.062f, 0.073f), V(0.2f, 0.06f, 0.008f), 0f, DetailKit.Faces.Back);
            DetailKit.Lathe(s, V(0.06f, -0.098f, 0.04f), -Y, new[] { P(0.012f, 0f), P(0.012f, 0.012f), P(0.0085f, 0.016f), P(0.0085f, 0.028f), P(0f, 0.028f) }, 8);
            // wire guard: one version lacks a wire, the other has one pushed in
            for (int i = 0; i < 5; i++)
            {
                if ((seed & 2) != 0 && i == 3) continue;
                float x = -0.1f + i * 0.05f;
                bool pushed = (seed & 3) == 1 && i == 1;
                Vector3 top = V(x, 0.03f, 0.19f), low = V(x, -0.066f, 0.19f), mid = V(x + 0.006f, -0.02f, 0.177f);
                Wire(s, V(x, 0.047f, 0.167f), top);
                if (pushed) { Wire(s, top, mid); Wire(s, mid, low); } else Wire(s, top, low);
                Wire(s, low, V(x, -0.081f, 0.167f));
            }
            foreach (float y in new[] { 0.008f, -0.046f }) Wire(s, V(-0.103f, y, 0.1935f), V(0.103f, y, 0.1935f), DetailKit.Faces.None);
            s.End();
        }

        /// <summary>Square wire of the guard from a to b, 5.5 mm, up to level 1: thinner than a pixel further off. Ends that stand free are closed.</summary>
        private static void Wire(DetailSink s, Vector3 a, Vector3 b, DetailKit.Faces ends = DetailKit.Faces.Bottom | DetailKit.Faces.Top)
            => Small(s, 1, (a + b) * 0.5f, V(0.0055f, (b - a).magnitude + 0.005f, 0.0055f), Quaternion.FromToRotation(Y, b - a), ends);

        /// <summary>Side skirt of the hood, a thin plate at x: with its rim up to level 1, the two faces only at level 2, gone beyond.</summary>
        private static void Skirt(DetailSink s, float x, bool dented)
        {
            var p = new[] { P(0.008f, 0.108f), P(0.252f, 0.058f), P(0.25f, 0.046f), P(0.15f, dented ? 0.0705f : 0.06f), P(0.06f, 0.066f), P(0.01f, 0.066f) };
            const float t = 0.0015f;
            for (int l = 0; l < 3; l++)
            {
                if (!s.Level(l)) continue;
                for (int f = -1; f <= 1; f += 2)
                    for (int i = 1; i < (l == 2 ? 3 : p.Length - 1); i++)
                    {
                        // far off four corners are enough
                        Vector2 u = p[i], w = p[l == 2 && i == 2 ? 5 : i + 1];
                        s.Tri(V(x + f * t, p[0].y, p[0].x), V(x + f * t, u.y, u.x), V(x + f * t, w.y, w.x), X * f);
                    }
                if (l == 2) continue;
                for (int i = 0; i < p.Length; i++)
                {
                    Vector2 a = p[i], b = p[(i + 1) % p.Length], d = b - a;
                    // the outline runs with the inside to the left when y is up and z goes left
                    Vector3 n = V(0f, d.x, -d.y);
                    s.Quad(V(x - t, a.y, a.x), V(x + t, a.y, a.x), V(x + t, b.y, b.x), V(x - t, b.y, b.x), n);
                }
            }
        }

        /// <summary>A plain box up to level <paramref name="last"/>, for small parts that are not seen from far.</summary>
        private static void Small(DetailSink s, int last, Vector3 c, Vector3 size, Quaternion q, DetailKit.Faces skip)
        {
            for (int l = 0; l <= last && l < s.Levels; l++) DetailKit.One(s, l, c, size, q, skip);
        }

        /// <summary>Foot of the turning light: base 0.17 wide, 0.06 high round the origin. Low, because it stands on a deck.</summary>
        private static void Guard(DetailSink s)
        {
            s.Begin(DetailMat.DarkMetal);
            DetailKit.Box(s, V(0f, -0.026f, 0f), V(0.2f, 0.008f, 0.2f), 0.002f, DetailKit.Faces.Bottom);
            for (int i = 0; i < 4; i++) Screw(s, V((i & 1) * 0.168f - 0.084f, -0.022f, (i >> 1) * 0.168f - 0.084f), Y, 0.014f);
            DetailKit.Lathe(s, V(0f, 0.018f, 0f), Y, new[] { P(0.085f, 0f), P(0.092f, 0.003f), P(0.092f, 0.016f), P(0.078f, 0.02f) }, 20);
            DetailKit.Lathe(s, V(0.09f, -0.004f, 0f), X, new[] { P(0.014f, 0f), P(0.014f, 0.012f), P(0.009f, 0.016f), P(0.009f, 0.026f) }, 8);
            s.End();
        }

        /// <summary>Hook and rose from which a caged lamp hangs; stays when it swings.</summary>
        private static void Rose(DetailHost h, DetailSink s)
        {
            float top = h.Size.y * 0.5f;
            s.Begin(DetailMat.DarkMetal);
            DetailKit.Lathe(s, V(0f, top, 0f), -Y, new[] { P(0.055f, 0f), P(0.055f, 0.012f), P(0.03f, 0.03f), P(0.012f, 0.038f), P(0.012f, 0.05f), P(0f, 0.05f) }, 16);
            for (int e = -1; e <= 1; e += 2) Screw(s, V(e * 0.042f, top - 0.018f, 0f), -Y, 0.011f);
            s.End();
        }

        // ------------------------------------------------------------------------------------------------ the lamp post

        private static Vector2[] Prof(params float[] mm)
        {
            var p = new Vector2[mm.Length / 2];
            for (int i = 0; i < p.Length; i++) p[i] = P(mm[i * 2] * 0.001f, mm[i * 2 + 1] * 0.001f);
            return p;
        }
        private static Vector3 Mm(float u, float a, float z = 0f) => V(u * 0.001f, a * 0.001f, z * 0.001f);

        /// <summary>
        /// Lamp post of the quay, 2.67 m, shared by two keys. Drawn level by level with its own rings, so that the far levels stay as cheap
        /// as the old five boxes. Space: u toward the arm, a up from the foot, z across; the drawings below are in millimetres.
        /// Base plate with four holding down bolts and gussets, moulded base column with its access door, stepped tube with weld and
        /// reducer, ladder rest, swan neck with stay, and a road lantern. The second key has seen more: door ajar, bowl broken, one arm of
        /// the ladder rest bent off, a nut gone.
        /// </summary>
        private static void Post(DetailSink s, DetailHost h)
        {
            bool worn = h.Seed == DetailRng.Hash(32, 77);
            var rng = new DetailRng(h.Seed, 7);
            Vector3 foot = V(-h.Size.x * 0.5f + 0.16f, -h.Size.y * 0.5f, 0f);
            float roll = (worn ? 2.6f : -1.1f) + rng.Range(-0.3f, 0.3f);
            var turn = new float[4];
            for (int i = 0; i < 4; i++) turn[i] = rng.Range(0f, 1f);
            var jag = new float[7];
            for (int i = 0; i < 7; i++) jag[i] = rng.Range(0.25f, 1f);
            var plain = DetailSink.Matrix(foot, X, Y, Z);
            // the lantern sits a little rolled on its spigot
            var q = Quaternion.AngleAxis(roll, X);
            var pivot = Mm(0f, 2525f);
            var rolled = DetailSink.Matrix(foot + pivot - q * pivot, q);

            s.At = plain;
            s.Begin(DetailMat.Host);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                bool near = l < 2;
                s.At = plain;
                s.Mat(DetailMat.Host);
                // base plate
                if (l < 4) DetailKit.One(s, l, Mm(0f, 8f), Mm(300f, 16f, 300f), Quaternion.identity, DetailKit.Faces.Bottom);
                // base column with its plinth mouldings and the swage up to the tube
                Turned(s, Vector3.zero, Y, near ? Prof(115, 16, 115, 34, 101, 44, 95, 60, 95, 556, 102, 568, 102, 590, 91, 600, 80, 612, 64, 650, 57, 670)
                    : l < 4 ? Prof(115, 16, 95, 60, 95, 590, 57, 670) : Prof(105, 0, 95, 600, 57, 670), near ? l == 0 ? 14 : 10 : l == 2 ? 8 : l == 3 ? 6 : 4);
                if (near)
                {
                    for (int i = 0; i < 4; i++)
                    {
                        float x = (i & 1) * 230f - 115f, z = (i >> 1) * 230f - 115f;
                        float a = 45f + turn[i] * 60f;
                        Turned(s, Mm(x, 16f, z), Y, Prof(19, 0, 19, 4, 0, 4), 6);
                        if (worn && i == 1) Turned(s, Mm(x, 20f, z), Y, Prof(9, 0, 9, 22, 7, 25, 0, 25), 6);
                        else
                        {
                            Turned(s, Mm(x, 20f, z), Y, Prof(14, 0, 14, 14, 11, 17, 0, 17), 6, a);
                            if (l == 0) Turned(s, Mm(x, 37f, z), Y, Prof(8, 0, 8, 9, 6, 11, 0, 11), 5);
                        }
                        // gusset toward this bolt
                        var d = new Vector3(Mathf.Sign(x), 0f, Mathf.Sign(z)).normalized;
                        Gusset(s, d, 0.103f, 0.172f, 0.016f, 0.125f, 0.004f);
                    }
                    Door(s, l, worn);
                }
                if (l == 0)
                {
                    // weld where the tube is set into the base
                    Turned(s, Vector3.zero, Y, Prof(57, 664, 63, 672, 57, 682), 12);
                }
                // the tube: two sizes with a reducer collar between them
                s.Mat(DetailMat.Host2);
                Turned(s, Vector3.zero, Y, near ? Prof(57, 670, 57, 1538, 64, 1545, 64, 1585, 44.5f, 1596, 44.5f, 2400)
                    : l < 4 ? Prof(57, 670, 57, 1565, 44.5f, 1566, 44.5f, 2470) : Prof(55, 670, 45, 2470), near ? l == 0 ? 12 : 10 : l == 2 ? 6 : 4);
                s.Mat(DetailMat.Host);
                // socket of the arm
                if (l < 4) Turned(s, Vector3.zero, Y, near ? Prof(45, 2388, 56, 2398, 56, 2466, 62, 2468, 62, 2474, 30, 2502) : Prof(50, 2390, 56, 2470, 26, 2500), near ? l == 0 ? 10 : 8 : 4);
                if (near)
                {
                    // rating plate with two rivets
                    s.Mat(DetailMat.Host2);
                    DetailKit.One(s, l, Mm(-55f, 1420f), Mm(12f, 78f, 46f), Quaternion.identity, DetailKit.Faces.Right);
                    s.Mat(DetailMat.Host);
                    if (l == 0) for (int e = -1; e <= 1; e += 2) Turned(s, Mm(-61f, 1420f + e * 30f), -X, Prof(5, 0, 4, 3, 0, 3), 6);
                    // ladder rest: collar and a bar to both sides
                    Turned(s, Vector3.zero, Y, Prof(44.5f, 2222, 53, 2228, 53, 2272, 44.5f, 2278), 10);
                }
                if (l < 3)
                {
                    int n = l == 0 ? 8 : l == 1 ? 6 : 3;
                    Pipe(s, new[] { Mm(0f, 2250f, 0f), Mm(0f, 2250f, -138f) }, 0.011f, n, true);
                    Pipe(s, worn ? new[] { Mm(0f, 2250f, 0f), Mm(0f, 2250f, 78f), Mm(6f, 2226f, 112f) } : new[] { Mm(0f, 2250f, 0f), Mm(0f, 2250f, 138f) }, 0.011f, n, true);
                    if (near)
                    {
                        Turned(s, Mm(0f, 2250f, -132f), -Z, Prof(11, 0, 17, 3, 17, 16, 0, 19), 6);
                        if (!worn) Turned(s, Mm(0f, 2250f, 132f), Z, Prof(11, 0, 17, 3, 17, 16, 0, 19), 6);
                    }
                }
                // swan neck
                s.Mat(DetailMat.Host2);
                var neck = near ? new[] { Mm(0, 2470), Mm(0, 2540), Mm(14, 2588), Mm(48, 2622), Mm(100, 2643), Mm(175, 2645), Mm(232, 2638), Mm(285, 2611), Mm(350, 2564), Mm(400, 2537), Mm(470, 2525) }
                    : l < 4 ? new[] { Mm(0, 2470), Mm(22, 2600), Mm(100, 2643), Mm(235, 2641), Mm(370, 2550), Mm(470, 2525) } : new[] { Mm(0, 2470), Mm(40, 2620), Mm(235, 2642), Mm(470, 2525) };
                Pipe(s, neck, 0.024f, near ? l == 0 ? 8 : 6 : l < 4 ? 4 : 3);
                s.Mat(DetailMat.Host);
                // stay under the neck, from a clamp on the tube
                if (l < 3)
                    Pipe(s, near ? new[] { Mm(44, 2180), Mm(52, 2285), Mm(78, 2380), Mm(130, 2470), Mm(205, 2550), Mm(292, 2607) }
                        : new[] { Mm(44, 2180), Mm(90, 2410), Mm(292, 2607) }, 0.01f, l == 0 ? 6 : l == 1 ? 4 : 3);
                if (near)
                {
                    Turned(s, Vector3.zero, Y, Prof(44.5f, 2166, 51, 2168, 51, 2194, 44.5f, 2196), 10);
                    if (l == 0)
                    {
                        // curl at the foot of the stay
                        var ring = new Vector3[9];
                        for (int i = 0; i < ring.Length; i++) { float a = (90f - i * 42f) * Mathf.Deg2Rad; float r = 30f - i * 2f; ring[i] = Mm(46f + 30f - r * Mathf.Cos(a - Mathf.PI * 0.5f), 2168f - 6f + r * Mathf.Sin(a - Mathf.PI * 0.5f) - 4f + (i == 0 ? 22f : 0f)); }
                        Pipe(s, ring, 0.0065f, 4, true);
                    }
                }
                Head(s, l, worn, rolled, plain, jag);
            }
            s.End();
        }

        /// <summary>The lantern: canopy with a rim bead, bowl, spigot collar, hinge, clips and photocell.</summary>
        private static void Head(DetailSink s, int l, bool worn, Matrix4x4 rolled, Matrix4x4 plain, float[] jag)
        {
            bool near = l < 2;
            s.At = rolled;
            // u, half width, rise over the rim
            float[] c = near ? new[] { 436f, 42, 40, 462, 66, 60, 505, 90, 72, 575, 108, 85, 690, 114, 88, 805, 108, 82, 875, 90, 64, 915, 66, 46, 936, 34, 24 }
                : l == 2 ? new[] { 436f, 45, 40, 560, 105, 82, 820, 105, 78, 936, 36, 22 } : new[] { 440f, 55, 50, 690, 112, 88, 930, 45, 28 };
            int k = near ? l == 0 ? 8 : 6 : l == 2 ? 3 : 2, stations = c.Length / 3;
            Vector3 At(int i, int j)
            {
                float t = Mathf.PI * j / k, x = Mathf.Cos(t), y = Mathf.Sin(t), e = k == 2 ? 1f : 0.72f;
                return Mm(c[i * 3], 2500f + c[i * 3 + 2] * Mathf.Pow(Mathf.Abs(y), e), -c[i * 3 + 1] * Mathf.Sign(x) * Mathf.Pow(Mathf.Abs(x), e));
            }
            s.Mat(DetailMat.Host2);
            Loft(s, stations, k + 1, At, V(0f, 2500f * 0.001f, 0f), true);
            // closed ends and the flat underside
            for (int e = 0; e < 2; e++)
            {
                int i = e == 0 ? 0 : stations - 1;
                for (int j = 1; j < k; j++) s.Tri(At(i, 0), At(i, j), At(i, j + 1), e == 0 ? -X : X);
            }
            if (l < 4) for (int i = 0; i + 1 < stations; i++) s.Quad(At(i, 0), At(i + 1, 0), At(i + 1, k), At(i, k), -Y);
            if (near)
            {
                s.Mat(DetailMat.Host);
                var rim = new List<Vector3>();
                for (int i = 0; i < stations; i++) rim.Add(At(i, 0));
                for (int i = stations - 1; i >= 0; i--) rim.Add(At(i, k));
                rim.Add(rim[0]);
                Pipe(s, rim, 0.007f, 4);
            }
            // bowl: u, half width, depth
            if (l < 4)
            {
                float[] b = near ? new[] { 615f, 68, 0, 632, 84, 22, 672, 91, 42, 765, 93, 54, 850, 82, 43, 892, 60, 24, 910, 34, 0 }
                    : l == 2 ? new[] { 620f, 75, 0, 660, 88, 40, 850, 80, 40, 908, 35, 0 } : new[] { 630f, 80, 0, 760, 88, 48, 900, 50, 0 };
                int m = near ? l == 0 ? 8 : 6 : l == 2 ? 3 : 2, count = b.Length / 3;
                bool broken = worn && l < 3;
                if (broken) count = near ? 4 : 2;
                Vector3 Bowl(int i, int j)
                {
                    float t = Mathf.PI * j / m, x = Mathf.Cos(t), y = Mathf.Sin(t), e = m == 2 ? 1f : 0.8f, deep = b[i * 3 + 2];
                    // what is left of the broken bowl has a jagged edge
                    if (broken && i == count - 1) deep *= jag[j * 6 / m];
                    float u = b[i * 3];
                    if (broken && i == count - 1) u += (jag[(j * 6 / m + 3) % 7] - 0.6f) * 46f;
                    return Mm(u, 2501f - deep * Mathf.Pow(Mathf.Abs(y), e), -b[i * 3 + 1] * Mathf.Sign(x) * Mathf.Pow(Mathf.Abs(x), e));
                }
                s.Mat(DetailMat.Host3);
                Loft(s, count, m + 1, Bowl, Mm(760f, 2512f), true);
                if (broken)
                {
                    // the inside of the shell, seen through the break, and the bare lamp in its holder
                    Loft(s, count, m + 1, Bowl, Mm(760f, 2512f), false);
                    if (near)
                    {
                        Turned(s, Mm(690f, 2474f), X, Prof(12, 0, 19, 12, 19, 80, 14, 104, 0, 112), l == 0 ? 8 : 6);
                        s.Mat(DetailMat.Host);
                        Turned(s, Mm(652f, 2474f), X, Prof(25, 0, 25, 30, 15, 40), l == 0 ? 8 : 6);
                    }
                }
            }
            if (!near) return;
            s.Mat(DetailMat.Host);
            // hinge at the nose, a spring clip on each side
            for (int e = -1; e <= 1; e += 2)
            {
                Pipe(s, new[] { Mm(940f, 2496f, 0f), Mm(940f, 2496f, e * 30f) }, 0.008f, l == 0 ? 6 : 4, true);
                DetailKit.One(s, l, Mm(612f, 2497f, e * 113f), Mm(22f, 36f, 10f), Quaternion.identity, DetailKit.Faces.None);
                if (l == 0) DetailKit.One(s, l, Mm(612f, 2480f, e * 119f), Mm(26f, 8f, 6f), Quaternion.identity, DetailKit.Faces.None);
            }
            // photocell on its seat
            Turned(s, Mm(545f, 2574f), Y, Prof(38, 0, 38, 10, 30, 14, 30, 42, 22, 52, 0, 55), 8);
            // collar that grips the arm, with two set screws
            s.At = plain;
            Turned(s, Mm(418f, 2527f), X, Prof(0, 0, 27, 0, 34, 6, 34, 20, 30, 22, 30, 30, 34, 32, 34, 60), l == 0 ? 10 : 8);
            if (l == 0) for (int i = 0; i < 2; i++) Turned(s, Mm(428f + i * 26f, 2558f), Y, Prof(7, 0, 7, 5, 0, 5), 5);
        }

        /// <summary>Access door on the face away from the arm: a raised frame and the door in it, hung on two screws.</summary>
        private static void Door(DetailSink s, int l, bool ajar)
        {
            const float half = 35f;
            int n = l == 0 ? 6 : 4;
            // a turn about the upright edge at +half
            float edge = (180f + half - 6f) * Mathf.Deg2Rad;
            var hinge = Mm(98f * Mathf.Cos(edge), 0f, 98f * Mathf.Sin(edge));
            var open = Quaternion.AngleAxis(ajar ? -13f : 0f, Y);
            Vector3 On(float deg, float r, float a, bool door)
            {
                float t = (180f + deg) * Mathf.Deg2Rad;
                var p = Mm(r * Mathf.Cos(t), a, r * Mathf.Sin(t));
                if (!door || !ajar) return p;
                var g = hinge; g.y = p.y;
                return g + open * (p - g);
            }
            Vector3 Out(float deg, bool door) { float t = (180f + deg) * Mathf.Deg2Rad; var o = V(Mathf.Cos(t), 0f, Mathf.Sin(t)); return door && ajar ? open * o : o; }
            void Shell(float from, float to, float a0, float a1, float r0, float r1, bool door, int parts)
            {
                for (int i = 0; i < parts; i++)
                {
                    float d0 = Mathf.Lerp(from, to, i / (float)parts), d1 = Mathf.Lerp(from, to, (i + 1f) / parts);
                    Vector3 n0 = Out(d0, door), n1 = Out(d1, door);
                    int a = s.V(On(d0, r1, a0, door), n0, P(d0, a0)), b = s.V(On(d1, r1, a0, door), n1, P(d1, a0));
                    int c = s.V(On(d1, r1, a1, door), n1, P(d1, a1)), e = s.V(On(d0, r1, a1, door), n0, P(d0, a1));
                    s.Q(a, b, c, e);
                    // edges above and below
                    s.Quad(On(d0, r0, a1, door), On(d1, r0, a1, door), On(d1, r1, a1, door), On(d0, r1, a1, door), Y);
                    s.Quad(On(d0, r0, a0, door), On(d1, r0, a0, door), On(d1, r1, a0, door), On(d0, r1, a0, door), -Y);
                    if (door && ajar) s.Quad(On(d0, r0, a0, door), On(d1, r0, a0, door), On(d1, r0, a1, door), On(d0, r0, a1, door), -Out((d0 + d1) * 0.5f, door));
                }
                for (int e = 0; e < 2; e++)
                {
                    float d = e == 0 ? from : to;
                    var side = Vector3.Cross(Y, Out(d, door)) * (e == 0 ? 1f : -1f);
                    s.Quad(On(d, r0, a0, door), On(d, r1, a0, door), On(d, r1, a1, door), On(d, r0, a1, door), side);
                }
            }
            // frame: two posts, head and sill
            Shell(-half - 6f, -half, 168f, 492f, 90f, 104f, false, 1);
            Shell(half, half + 6f, 168f, 492f, 90f, 104f, false, 1);
            Shell(-half, half, 481f, 492f, 90f, 104f, false, n);
            Shell(-half, half, 168f, 179f, 90f, 104f, false, n);
            Shell(-half + 2.5f, half - 2.5f, 184f, 476f, 90f, 100f, true, n);
            if (l > 0) return;
            for (int i = 0; i < 2; i++)
            {
                if (ajar && i == 1) continue;
                float a = i == 0 ? 208f : 450f;
                Turned(s, On(0f, 99.5f, a, true), Out(0f, true), Prof(10, 0, 9, 4, 0, 5), 8);
                DetailKit.One(s, l, On(0f, 105f, a, true), Mm(2f, 3f, 14f), Quaternion.FromToRotation(-X, Out(0f, true)) * Quaternion.AngleAxis(i == 0 ? 35f : -20f, X), DetailKit.Faces.All & ~DetailKit.Faces.Left);
            }
        }

        /// <summary>Triangle of plate that stiffens the foot: from the column at r0 out to r1, h high above y0.</summary>
        private static void Gusset(DetailSink s, Vector3 d, float r0, float r1, float y0, float h, float half)
        {
            r0 -= 0.012f;
            Vector3 across = Vector3.Cross(Y, d) * half, a = d * r0 + Y * y0, b = d * r1 + Y * y0, t = d * r1 + Y * (y0 + 0.012f), c = d * r0 + Y * (y0 + h);
            for (int e = -1; e <= 1; e += 2)
            {
                Vector3 o = across * e, n = across.normalized * e;
                s.Tri(a + o, b + o, t + o, n);
                s.Tri(a + o, t + o, c + o, n);
            }
            var slope = (d * (h - 0.012f) + Y * (r1 - r0)).normalized;
            s.Quad(t - across, t + across, c + across, c - across, slope);
            s.Quad(b - across, b + across, t + across, t - across, d);
        }

        /// <summary>Turned ring stack for the level that is being written: profile x radius, y height along the axis, running upward.
        /// Smooth round the ring, sharp along the profile.</summary>
        private static void Turned(DetailSink s, Vector3 at, Vector3 axis, Vector2[] p, int n, float deg = 0f)
        {
            var q = DetailKit.Along(axis);
            for (int i = 0; i + 1 < p.Length; i++)
            {
                Vector2 d = p[i + 1] - p[i], m = P(d.y, -d.x).normalized;
                for (int k = 0; k < n; k++)
                {
                    float t0 = deg * Mathf.Deg2Rad + k * Mathf.PI * 2f / n, t1 = deg * Mathf.Deg2Rad + (k + 1) % n * Mathf.PI * 2f / n;
                    Vector3 r0 = V(Mathf.Cos(t0), 0f, Mathf.Sin(t0)), r1 = V(Mathf.Cos(t1), 0f, Mathf.Sin(t1));
                    Vector3 n0 = q * (r0 * m.x + Y * m.y), n1 = q * (r1 * m.x + Y * m.y);
                    int a = s.V(at + q * (r0 * p[i].x + Y * p[i].y), n0, P(k, p[i].y)), b = s.V(at + q * (r1 * p[i].x + Y * p[i].y), n1, P(k + 1, p[i].y));
                    int c = s.V(at + q * (r1 * p[i + 1].x + Y * p[i + 1].y), n1, P(k + 1, p[i + 1].y)), e = s.V(at + q * (r0 * p[i + 1].x + Y * p[i + 1].y), n0, P(k, p[i + 1].y));
                    if (p[i + 1].x < 1e-5f) s.T(a, b, e); else if (p[i].x < 1e-5f) s.T(a, c, e); else s.Q(a, b, c, e);
                }
            }
        }

        /// <summary>Round bar through these points for the level that is being written. The start is open (it sits in something), the end too
        /// unless <paramref name="cap"/> says it stands free.</summary>
        private static void Pipe(DetailSink s, IReadOnlyList<Vector3> path, float radius, int n, bool cap = false)
        {
            var before = new int[n];
            var now = new int[n];
            Vector3 side = Vector3.zero, last = Vector3.zero;
            for (int i = 0; i < path.Count; i++)
            {
                Vector3 da = i > 0 ? (path[i] - path[i - 1]).normalized : (path[1] - path[0]).normalized;
                Vector3 db = i + 1 < path.Count ? (path[i + 1] - path[i]).normalized : da;
                Vector3 d = (da + db).normalized;
                if (i == 0) side = Vector3.Cross(Mathf.Abs(d.y) < 0.95f ? Y : X, d).normalized;
                else side = Quaternion.FromToRotation(last, d) * side;
                last = d;
                Vector3 other = Vector3.Cross(d, side);
                float wide = radius / Mathf.Max(0.5f, Vector3.Dot(d, da));
                for (int k = 0; k < n; k++)
                {
                    float t = (k + 0.5f) * Mathf.PI * 2f / n;
                    Vector3 o = side * Mathf.Cos(t) + other * Mathf.Sin(t);
                    now[k] = s.V(path[i] + o * wide, o, P(k, i));
                }
                if (i > 0) for (int k = 0; k < n; k++) s.Q(before[k], before[(k + 1) % n], now[(k + 1) % n], now[k]);
                var swap = before; before = now; now = swap;
            }
            if (!cap) return;
            Vector3 tip = path[path.Count - 1];
            Vector3 Rim(int k) { float t = (k + 0.5f) * Mathf.PI * 2f / n; return tip + (side * Mathf.Cos(t) + Vector3.Cross(last, side) * Mathf.Sin(t)) * radius; }
            for (int k = 1; k + 1 < n; k++) s.Tri(Rim(0), Rim(k), Rim(k + 1), last);
        }

        /// <summary>Skin over rows of points, smooth both ways; the normals turn away from <paramref name="inside"/>, or toward it.</summary>
        private static void Loft(DetailSink s, int rows, int cols, Func<int, int, Vector3> at, Vector3 inside, bool outward)
        {
            var v = new int[rows * cols];
            for (int i = 0; i < rows; i++)
                for (int j = 0; j < cols; j++)
                {
                    Vector3 p = at(i, j), along = at(Mathf.Min(rows - 1, i + 1), j) - at(Mathf.Max(0, i - 1), j), over = at(i, Mathf.Min(cols - 1, j + 1)) - at(i, Mathf.Max(0, j - 1));
                    Vector3 n = Vector3.Cross(along, over);
                    if (n.sqrMagnitude < 1e-14f) n = p - inside;
                    n.Normalize();
                    // a little away from the middle line, so that the side of the normal is never in doubt
                    var away = p - V(p.x, inside.y, inside.z);
                    if (Vector3.Dot(n, away) < 0f) n = -n;
                    v[i * cols + j] = s.V(p, outward ? n : -n, P(i, j));
                }
            for (int i = 0; i + 1 < rows; i++)
                for (int j = 0; j + 1 < cols; j++) s.Q(v[i * cols + j], v[(i + 1) * cols + j], v[(i + 1) * cols + j + 1], v[i * cols + j + 1]);
        }

        // ------------------------------------------------------------------------------------------------ the cable of a wall lamp

        /// <summary>Holds the piece on this host round a place, whatever the host is.</summary>
        private static void HoldAt(DetailSink s, DetailHost h, Vector3 world, float wide, float high)
        {
            if (!h.Breakable) return;
            Vector3 p = DetailSink.Inverse(h.WallSpace).MultiplyPoint3x4(h.Local(world));
            float x = Mathf.Clamp(p.x, wide * 0.5f, h.Length - wide * 0.5f), y = Mathf.Clamp(p.y, high * 0.5f, h.Height - high * 0.5f);
            s.Fix(h, Rect.MinMaxRect(Mathf.Max(0f, x - wide * 0.5f), Mathf.Max(0f, y - high * 0.5f), Mathf.Min(h.Length, x + wide * 0.5f), Mathf.Min(h.Height, y + high * 0.5f)));
        }

        /// <summary>Cable from the gland of a lamp to a box beside it, and a conduit from there down to the ground (or up where the way is not free).</summary>
        private static void Feed(DetailHost h, DetailHost lamp, DetailMap map, DetailSink s)
        {
            var rng = new DetailRng(lamp.Seed, 5);
            var to = lamp.ToWorld * DetailSink.Matrix(V(0f, -0.02f, -0.13f), X, Y, Z);
            Vector3 gland = V(0.06f, -0.12f, 0.04f);
            if (h.Kind != HostKind.Container)
            {
                // some lamps of the Foundry hang askew or half in the ruin: the cable keeps to the face of the wall
                var line = h.ToWorld * h.WallSpace;
                Vector3 g = to.MultiplyPoint3x4(gland), p = DetailSink.Inverse(line).MultiplyPoint3x4(to.MultiplyPoint3x4(Vector3.zero));
                float f = Vector3.Dot(line.GetColumn(2), to.GetColumn(2)) >= 0f ? 1f : -1f;
                to = line * DetailSink.Matrix(V(p.x, p.y, f * h.Thick * 0.5f), X * f, Y, Z * f);
                gland = DetailSink.Inverse(to).MultiplyPoint3x4(g);
                if (gland.z > 0.07f) gland.y += 0.05f;
            }
            s.AtWorld(to);
            Vector3 W(float x, float y, float z) => to.MultiplyPoint3x4(V(x, y, z));
            var wall = map.WallOf(h);
            bool metal = h.Kind == HostKind.Container;
            float side = rng.Chance(0.5f) ? 1f : -1f, bx = side * rng.Range(0.3f, 0.42f), by = -rng.Range(0.2f, 0.3f);
            float ground = map.FloorAt(W(bx, -0.3f, 0.12f)) - to.MultiplyPoint3x4(Vector3.zero).y;
            bool Free(float x, float y0, float y1)
            {
                if (wall != null) { Vector3 a = DetailSink.Inverse(wall.ToWorld).MultiplyPoint3x4(W(x, y0, 0f)), b = DetailSink.Inverse(wall.ToWorld).MultiplyPoint3x4(W(x, y1, 0f)); if (!wall.Free(Rect.MinMaxRect(a.x - 0.06f, Mathf.Max(0.02f, a.y), a.x + 0.06f, Mathf.Min(b.y, wall.Height)), 0.03f)) return false; }
                return true;
            }
            // not past the end of what holds it, nothing in front of it
            bool Held(float x)
            {
                Vector3 p = DetailSink.Inverse(h.WallSpace).MultiplyPoint3x4(h.Local(W(x, by, 0f)));
                return p.x > 0.12f && p.x < h.Length - 0.12f && !map.Blocked(new Bounds(W(x, (ground + 0.2f + by) * 0.5f, 0.09f), V(0.08f, Mathf.Max(0.1f, by - ground - 0.4f), 0.08f)));
            }
            if (!Free(bx, ground, by) || !Held(bx))
            {
                bx = -bx;
                if (!Free(bx, ground, by) || !Held(bx))
                {
                    ground = float.NaN;
                    // at least not past the end
                    float px = DetailSink.Inverse(h.WallSpace).MultiplyPoint3x4(h.Local(W(bx, by, 0f))).x;
                    if (px < 0.12f || px > h.Length - 0.12f) bx = -bx;
                }
            }
            s.Begin(DetailMat.DarkMetal);
            HoldAt(s, h, W(bx, by, 0f), 0.3f, 0.25f);
            Vector3 box = V(bx, by, 0f);
            // cable from the lamp, a little slack
            float gx = gland.x, way = Mathf.Sign(bx - gx);
            DetailKit.Tube(s, new[] { gland, V(gx + (bx - gx) * 0.1f, gland.z > 0.07f ? gland.y - 0.02f : by - 0.03f, gland.z > 0.07f ? 0.015f : 0.035f), V(bx - way * 0.13f, by - 0.02f, 0.028f), V(bx - way * 0.05f, by, 0.028f) }, 0.0055f, 0.05f, false, 5);
            JunctionBox(s, box, 0.11f, 0.11f, 0.052f);
            s.End();
            float r = 0.011f, z = 0.017f;
            if (float.IsNaN(ground) || metal || h.Kind != HostKind.Wall && ground > by - 0.4f)
            {
                // up over the edge, or into the wall
                float up = metal ? 0.3f : 0.28f;
                s.Begin(DetailMat.Paint);
                HoldAt(s, h, W(bx, by + 0.15f, 0f), 0.2f, 0.25f);
                DetailKit.Tube(s, new[] { box + V(0f, 0.05f, z), box + V(0f, 0.05f + up, z), box + V(0f, 0.05f + up, -0.03f) }, r, 0.03f, false, 8);
                Saddle(s, box + V(0f, 0.05f + up * 0.6f, 0f), Y, r, z);
                s.End();
                return;
            }
            float top = by - 0.055f;
            int n = Mathf.Max(1, Mathf.RoundToInt((top - ground) / 1.3f));
            bool cut = rng.Chance(0.25f);
            for (int i = 0; i < n; i++)
            {
                float y0 = Mathf.Lerp(top, ground, i / (float)n), y1 = Mathf.Lerp(top, ground, (i + 1f) / n);
                s.Begin(DetailMat.Paint);
                HoldAt(s, h, W(bx, (y0 + y1) * 0.5f, 0f), 0.16f, Mathf.Max(0.1f, y0 - y1 - 0.05f));
                DetailKit.Rod(s, V(bx, y0, z), V(bx, y1 + (cut && i == n - 1 ? 0.35f : 0f), z), r, cut && i >= n - 1, 8);
                if (i > 0) DetailKit.Lathe(s, V(bx, y0 - 0.05f, z), Y, new[] { P(r, 0f), P(r + 0.003f, 0.001f), P(r + 0.003f, 0.045f), P(r, 0.046f) }, 8);
                Saddle(s, V(bx, y0 - Mathf.Min(0.5f, (y0 - y1) * 0.5f), 0f), Y, r, z);
                s.End();
            }
        }

        /// <summary>Box with a screwed lid and two glands, its back on the wall at <paramref name="at"/>.</summary>
        private static void JunctionBox(DetailSink s, Vector3 at, float w, float h, float d)
        {
            DetailKit.Box(s, at + V(0f, 0f, d * 0.4f), V(w, h, d * 0.8f), 0f, DetailKit.Faces.Back | DetailKit.Faces.Front);
            DetailKit.Box(s, at + V(0f, 0f, d * 0.9f), V(w + 0.005f, h + 0.005f, d * 0.2f), 0.003f, DetailKit.Faces.None);
            for (int i = 0; i < 4; i++) Screw(s, at + V(((i & 1) * 2 - 1) * (w * 0.5f - 0.011f), ((i >> 1) * 2 - 1) * (h * 0.5f - 0.011f), d), Z, 0.009f);
            for (int k = -1; k <= 1; k += 2) DetailKit.Lathe(s, at + V(0f, k * h * 0.5f, 0.017f), Y * k, new[] { P(0.015f, 0f), P(0.0145f, 0.018f), P(0f, 0.022f) }, 6);
        }

        /// <summary>Five-sided head of a screw, 15 triangles; the bolts of the kit are for what is seen from very near.</summary>
        private static void Screw(DetailSink s, Vector3 at, Vector3 n, float d) => DetailKit.Drum(s, at - n * 0.0005f, n, d * 0.5f, d * 0.42f, 0f, 5, false);

        /// <summary>Clip over a conduit: band and two ears. <paramref name="along"/>: the way of the conduit; the wall faces +z.</summary>
        private static void Saddle(DetailSink s, Vector3 wall, Vector3 along, float r, float z)
        {
            Vector3 x = Vector3.Cross(along, Z);
            var o = new List<Vector2>();
            for (int i = 0; i <= 4; i++) { float a = Mathf.PI * i / 4f; o.Add(P(Mathf.Cos(a) * (r + 0.0025f), z + Mathf.Sin(a) * (r + 0.0025f))); }
            o.Add(P(-r - 0.018f, 0.0025f)); o.Add(P(-r - 0.018f, 0f)); o.Add(P(r + 0.018f, 0f)); o.Add(P(r + 0.018f, 0.0025f));
            DetailKit.Slab(s, o, 0.018f, wall, Quaternion.LookRotation(Vector3.Cross(x, Z), Z), 0f);
        }
    }
}
