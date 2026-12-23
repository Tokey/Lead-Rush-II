using System;
using UnityEngine;
using Faces = LR2.World.Detail.DetailKit.Faces;

namespace LR2.World.Detail
{
    /// <summary>
    /// Supply station: a pressed steel ammunition chest. Ammunition and grenades use the same case; the grenade one has an angle frame on the
    /// lid, safety pins in the latches and a second data plate. The placards and the light strip of the old one stay (renderers that begin
    /// with Stencil, and Strip), so their fields are kept free.
    /// The shapes here are written one level at a time, so that each level can choose what it keeps.
    /// </summary>
    internal sealed partial class DetailMachines
    {
        private struct StSeed
        {
            public bool grenade;
            public int missing, raised;
            public float swing;
            public Vector4[] chips;
        }

        private static void Station(DetailHost h, DetailSink s)
        {
            var olive = DetailMat.Host;
            for (int i = 0; i < Mathf.Min(3, h.Materials.Length); i++) if (h.Materials[i] == "M_AmmoCrate") olive = (DetailMat)i;
            float foot = -h.Size.y * 0.5f;
            var r = new DetailRng(h.Seed, 71);
            var v = new StSeed { grenade = Is(h, "LR2_Grenade"), missing = r.Int(0, 16), raised = r.Int(0, 4), swing = r.Range(7f, 15f), chips = new Vector4[10] };
            for (int i = 0; i < v.chips.Length; i++) v.chips[i] = new Vector4(r.Next(), r.Next(), r.Range(0.008f, 0.021f), r.Next());
            s.Begin(olive);
            for (int l = 0; l < s.Levels; l++)
            {
                if (!s.Level(l)) continue;
                if (l >= 4) { StFar(s, l, olive, foot); continue; }
                StShell(s, l, olive, foot);
                StCorners(s, l, foot, v);
                for (int i = -1; i <= 1; i += 2)
                {
                    StLatch(s, l, foot, i, v.grenade);
                    StHinge(s, l, foot, i * 0.300f);
                    StHandle(s, l, foot, i, i > 0 ? v.swing : 0.8f);
                }
                StFittings(s, l, olive, foot, v);
            }
            s.End();
        }

        /// <summary>Hull, rims, gasket, lid, skids, rails and pressed beads.</summary>
        private static void StShell(DetailSink s, int l, DetailMat olive, float foot)
        {
            int seg = l < 2 ? 2 : 1;
            bool edges = l < 3;
            Vector3 X = Vector3.right, Y = Vector3.up, Z = Vector3.forward;
            void Slab(float hx, float hz, float round, float y0, float y1, float bevel, bool top, bool bottom, int parts)
                => StPrism(s, V(0f, foot + y0, 0f), X, Z, Y, StRound(hx, hz, round, parts), y1 - y0, edges ? bevel : 0f, top, bottom, top, bottom);

            s.Mat(olive);
            Slab(0.440f, 0.230f, 0.028f, 0.045f, 0.362f, l < 2 ? 0.006f : 0f, false, true, seg);
            // lid with its pressed steps: the placard of the top lies 4 mm over the upper one
            Slab(0.470f, 0.260f, 0.038f, 0.377f, 0.462f, 0.012f, true, true, l == 0 ? 3 : seg);
            // rolled lower edge of the lid: a line of light over the gasket
            if (l == 0) StPrism(s, V(0f, foot + 0.377f, 0f), X, Z, Y, StRound(0.4728f, 0.2628f, 0.0405f, 3), 0.014f, 0.004f, true, true, false, false);
            Slab(0.395f, 0.205f, 0.045f, 0.462f, 0.474f, 0.006f, true, false, seg);
            if (l < 3) Slab(0.300f, 0.160f, 0.020f, 0.474f, 0.483f, 0.004f, true, false, seg);
            for (int i = -1; i <= 1; i += 2)
            {
                // stacking rails with pointed ends
                var rail = new[] { new Vector2(0.024f, -0.176f), new Vector2(0.024f, 0.176f), new Vector2(0f, 0.200f), new Vector2(-0.024f, 0.176f), new Vector2(-0.024f, -0.176f), new Vector2(0f, -0.200f) };
                StPrism(s, V(i * 0.345f, foot + 0.474f, 0f), X, Z, Y, rail, 0.014f, l < 2 ? 0.005f : 0f, true, false, true, false);
                if (l < 2) for (int k = -1; k <= 1; k += 2) StRivet(s, l, V(i * 0.345f, foot + 0.488f, k * 0.150f), Y, 0.011f);
            }
            if (l < 3)
            {
                // pressed beads: two on each side of the placards, two at each end; all on the flat fields, clear of the round corners
                var bead = new[] { new Vector2(0.011f, -0.065f), new Vector2(0.011f, 0.065f), new Vector2(0f, 0.083f), new Vector2(-0.011f, 0.065f), new Vector2(-0.011f, -0.065f), new Vector2(0f, -0.083f) };
                float b = l == 0 ? 0.006f : 0f;
                for (int i = -1; i <= 1; i += 2)
                    for (int k = -1; k <= 1; k += 2)
                    {
                        for (int n = 0; n < 2; n++) StPrism(s, V(k * (0.369f + n * 0.031f), foot + 0.215f, i * 0.230f), X, Y, Z * i, bead, 0.010f, b, true, false, true, false);
                        StPrism(s, V(i * 0.440f, foot + 0.215f, k * 0.170f), Z, Y, X * i, bead, 0.010f, b, true, false, true, false);
                    }
            }
            else
                for (int i = -1; i <= 1; i += 2)
                    for (int k = -1; k <= 1; k += 2)
                        for (int n = 0; n < 2; n++) StFace(s, V(k * (0.369f + n * 0.031f), foot + 0.215f, i * 0.234f), Z * i, Y, 0.022f, 0.160f);

            s.Mat(DetailMat.DarkMetal);
            // crimped foot rim and rolled top rim
            Slab(0.454f, 0.244f, 0.032f, 0.045f, 0.068f, 0.005f, true, true, seg);
            Slab(0.458f, 0.248f, 0.032f, 0.344f, 0.362f, 0.006f, true, true, seg);
            // skids with chamfered ends
            var side = new[] { new Vector2(-0.225f, 0f), new Vector2(0.225f, 0f), new Vector2(0.245f, 0.046f), new Vector2(-0.245f, 0.046f) };
            for (int i = -1; i <= 1; i += 2) StPrism(s, V(i * 0.375f - 0.040f, foot, 0f), Z, Y, X, side, 0.080f, l < 2 ? 0.006f : 0f, true, true, true, true);

            s.Mat(DetailMat.Rubber);
            // the gasket stands back between rim and lid: a shadow line all round
            Slab(0.451f, 0.241f, 0.030f, 0.361f, 0.378f, 0f, false, false, seg);
        }

        /// <summary>Corner wraps of pressed steel: a band round the foot rim and a plate on the hull below, a cap over each lid corner.</summary>
        private static void StCorners(DetailSink s, int l, float foot, in StSeed v)
        {
            s.Mat(DetailMat.DarkMetal);
            int n = 0;
            for (int i = 0; i < 4; i++)
            {
                float sx = (i & 1) * 2 - 1, sz = (i & 2) - 1;
                float up = i == v.raised ? 0.004f : 0f;
                if (l < 3)
                {
                    // lower: over the rim, then up the wall of the hull
                    StAngle(s, l, sx, sz, 0.457f, 0.247f, 0.035f, foot + 0.042f, foot + 0.071f, 0.085f, 0.019f, 0f);
                    StAngle(s, l, sx, sz, 0.443f, 0.233f, 0.031f, foot + 0.071f + up, foot + 0.126f + up, 0.085f, 0.006f, 0.003f);
                    // upper: folded over the edge of the lid
                    StAngle(s, l, sx, sz, 0.474f, 0.264f, 0.042f, foot + 0.392f, foot + 0.4632f, 0.086f, 0.021f, 0.004f, 0.002f);
                }
                else
                {
                    StBlock(s, l, V(sx * 0.432f, foot + 0.084f, sz * 0.222f), V(0.050f, 0.084f, 0.050f));
                    StBlock(s, l, V(sx * 0.449f, foot + 0.429f, sz * 0.239f), V(0.050f, 0.073f, 0.050f));
                }
                if (l >= 2) continue;
                // one rivet on each leg; one of the sixteen has been lost
                for (int k = 0; k < 2; k++)
                {
                    float y = k == 0 ? 0.099f + up : 0.428f, hx = k == 0 ? 0.443f : 0.474f, hz = k == 0 ? 0.233f : 0.264f;
                    if (n++ != v.missing) StRivet(s, l, V(sx * (hx - 0.062f), foot + y, sz * hz), V(0f, 0f, sz), 0.014f);
                    if (n++ != v.missing) StRivet(s, l, V(sx * hx, foot + y, sz * (hz - 0.062f)), V(sx, 0f, 0f), 0.014f);
                }
            }
        }

        /// <summary>Over-centre draw latch on the front (-z): backing plate, lever, bail over the strike of the lid.</summary>
        private static void StLatch(DetailSink s, int l, float foot, int side, bool grenade)
        {
            float x = side * 0.315f;
            Vector3 X = Vector3.right, Y = Vector3.up, back = Vector3.back;
            Vector3 P(float dx, float y, float z) => V(x + dx, foot + y, z);
            s.Mat(DetailMat.DarkMetal);
            if (l == 3)
            {
                DetailKit.One(s, l, P(0f, 0.309f, -0.246f), V(0.066f, 0.080f, 0.030f), Quaternion.identity, Faces.Front);
                DetailKit.One(s, l, P(0f, 0.424f, -0.266f), V(0.066f, 0.022f, 0.012f), Quaternion.identity, Faces.Front);
                return;
            }
            StPrism(s, P(0f, 0.306f, -0.230f), -X, Y, back, StRect(0.072f, 0.078f), 0.016f, l < 2 ? 0.003f : 0f, true, false, true, false);
            // lever, its top a little in: it has passed the pivot line
            Quaternion tilt = Quaternion.AngleAxis(5f, X);
            Vector3 at = P(0f, 0.309f, -0.2545f), up = tilt * Y, face = tilt * back;
            StPrism(s, at - face * 0.0045f, -X, up, face, StOct(0.026f, 0.038f, 0.007f), 0.009f, l < 2 ? 0.0025f : 0f, true, true, true, true);
            if (l == 0) StPrism(s, at + face * 0.0042f, -X, up, face, StOct(0.009f, 0.026f, 0.008f), 0.003f, 0.0015f, true, false, true, false);
            // strike on the lid
            StPrism(s, P(0f, 0.423f, -0.259f), -X, Y, back, StRect(0.066f, 0.020f), 0.013f, l < 2 ? 0.004f : 0f, true, false, true, false);
            int round = l == 0 ? 8 : l == 1 ? 6 : 4;
            StTube(s, l, new[] { P(-0.031f, 0.339f, -0.256f), P(0.031f, 0.339f, -0.256f) }, 0.0055f, round, 0f);
            StTube(s, l, new[] { P(-0.027f, 0.272f, -0.265f), P(0.027f, 0.272f, -0.265f) }, 0.0060f, round, 0f);
            StTube(s, l, new[] { P(-0.020f, 0.320f, -0.262f), P(-0.020f, 0.437f, -0.270f), P(0.020f, 0.437f, -0.270f), P(0.020f, 0.320f, -0.262f) }, 0.0042f, l < 2 ? 6 : 4, l < 2 ? 0.010f : 0f);
            if (l >= 2) return;
            for (int k = -1; k <= 1; k += 2)
            {
                StRivet(s, l, P(k * 0.044f, 0.423f, -0.260f), back, 0.010f);
                if (l == 0) StRivet(s, l, P(k * 0.028f, 0.277f, -0.246f), back, 0.008f);
            }
            if (side > 0)
                // staple for a padlock beside the lever
                StTube(s, l, new[] { P(0.032f, 0.291f, -0.244f), P(0.032f, 0.291f, -0.264f), P(0.032f, 0.313f, -0.264f), P(0.032f, 0.313f, -0.244f) }, 0.0032f, l == 0 ? 6 : 4, l == 0 ? 0.006f : 0f);
            else if (l == 0)
            {
                // wire seal that hangs from the pivot, with its lead
                StTube(s, l, new[] { P(-0.029f, 0.339f, -0.262f), P(-0.040f, 0.310f, -0.268f), P(-0.040f, 0.283f, -0.270f), P(-0.031f, 0.262f, -0.269f), P(-0.025f, 0.272f, -0.268f) }, 0.0015f, 4, 0.006f);
                StPrism(s, P(-0.025f, 0.269f, -0.267f), -X, Y, back, StOct(0.0085f, 0.0085f, 0.0035f), 0.006f, 0.0015f, true, true, true, true);
            }
            if (!grenade) return;
            // safety pin through the lever, its ring and a short lanyard
            StTube(s, l, new[] { P(-0.036f, 0.300f, -0.2625f), P(0.036f, 0.300f, -0.2625f) }, 0.0028f, l == 0 ? 6 : 4, 0f);
            if (l != 0) return;
            float o = side * 0.047f;
            var ring = new Vector3[11];
            for (int i = 0; i < ring.Length; i++) { float a = i * Mathf.PI * 2f / 10f; ring[i] = P(o - side * 0.011f * Mathf.Cos(a), 0.300f + 0.011f * Mathf.Sin(a), -0.263f); }
            StTube(s, l, ring, 0.0022f, 4, 0f);
            StTube(s, l, new[] { P(o, 0.289f, -0.263f), P(o + side * 0.004f, 0.262f, -0.262f), P(o - side * 0.008f, 0.246f, -0.256f), P(o - side * 0.020f, 0.256f, -0.247f) }, 0.0018f, 4, 0.012f);
        }

        /// <summary>Hinge at the back: the upper leaf on the lid, the lower one bent over the rim down to the hull.</summary>
        private static void StHinge(DetailSink s, int l, float foot, float x)
        {
            Vector3 X = Vector3.right, Y = Vector3.up, Z = Vector3.forward;
            Vector3 P(float dx, float y, float z) => V(x + dx, foot + y, z);
            s.Mat(DetailMat.DarkMetal);
            if (l == 3) { DetailKit.One(s, l, P(0f, 0.374f, 0.262f), V(0.140f, 0.022f, 0.018f), Quaternion.identity, Faces.Back); return; }
            if (l == 2) StTube(s, l, new[] { P(-0.070f, 0.373f, 0.265f), P(0.070f, 0.373f, 0.265f) }, 0.0085f, 6, 0f);
            else
            {
                for (int i = -1; i <= 1; i++) StTube(s, l, new[] { P(i * 0.047f - 0.022f, 0.373f, 0.265f), P(i * 0.047f + 0.022f, 0.373f, 0.265f) }, 0.0088f, l == 0 ? 8 : 6, 0f);
                StTube(s, l, new[] { P(-0.076f, 0.373f, 0.265f), P(0.076f, 0.373f, 0.265f) }, 0.0045f, 6, 0f);
            }
            StPrism(s, P(0f, 0.395f, 0.260f), X, Y, Z, StRect(0.140f, 0.034f), 0.004f, l == 0 ? 0.0015f : 0f, true, false, true, false);
            // the lower leaf as a bent strip
            var y = new[] { 0.298f, 0.337f, 0.349f, 0.368f };
            var z = new[] { 0.2345f, 0.2345f, 0.2525f, 0.2635f };
            for (int i = 0; i + 1 < y.Length; i++)
            {
                Vector3 a = P(-0.064f, y[i], z[i]), b = P(0.064f, y[i], z[i]), c = P(0.064f, y[i + 1], z[i + 1]), d = P(-0.064f, y[i + 1], z[i + 1]);
                Vector3 n = new Vector3(0f, -(z[i + 1] - z[i]), y[i + 1] - y[i]).normalized;
                s.Quad(a, b, c, d, n);
                if (l >= 2) continue;
                Vector3 t = n * -0.0045f;
                s.Quad(a, d, d + t, a + t, -X); s.Quad(b, c, c + t, b + t, X);
                if (i == 0) s.Quad(a, b, b + t, a + t, -Y);
            }
            if (l >= 1) return;
            for (int i = -1; i <= 1; i += 2) StRivet(s, l, P(i * 0.048f, 0.397f, 0.264f), Z, 0.011f);
            for (int i = -1; i <= 1; i += 2) StRivet(s, l, P(i * 0.046f, 0.316f, 0.2345f), Z, 0.010f);
        }

        /// <summary>Drop handle on an end: back plate, two bearing blocks, the bail and its grip, hanging <paramref name="swing"/> degrees out.</summary>
        private static void StHandle(DetailSink s, int l, float foot, int side, float swing)
        {
            Vector3 X = Vector3.right * side, Y = Vector3.up, Z = Vector3.forward;
            Vector3 P(float x, float y, float z) => V(side * x, foot + y, z);
            float low = Mathf.Min(0.478f, 0.459f + 0.086f * Mathf.Sin(swing * Mathf.Deg2Rad));
            s.Mat(DetailMat.DarkMetal);
            if (l == 3)
            {
                DetailKit.One(s, l, P(0.444f, 0.264f, 0f), V(0.008f, 0.092f, 0.250f), Quaternion.identity, side > 0 ? Faces.Left : Faces.Right);
                s.Mat(DetailMat.Rubber);
                DetailKit.One(s, l, P(low, 0.178f, 0f), V(0.026f, 0.026f, 0.200f), Quaternion.identity);
                return;
            }
            StPrism(s, P(0.440f, 0.264f, 0f), Z, Y, X, StOct(0.125f, 0.046f, 0.014f), 0.006f, l < 2 ? 0.0025f : 0f, true, false, true, false);
            for (int k = -1; k <= 1; k += 2)
                StPrism(s, P(0.446f, 0.262f, k * 0.092f), Z, Y, X, StOct(0.017f, 0.019f, 0.007f), 0.024f, l == 0 ? 0.005f : 0f, true, false, true, false);
            StTube(s, l, new[] { P(0.458f, 0.262f, -0.092f), P(low, 0.178f, -0.092f), P(low, 0.178f, 0.092f), P(0.458f, 0.262f, 0.092f) }, 0.0068f, l == 0 ? 8 : l == 1 ? 6 : 4, l < 2 ? 0.022f : 0f);
            if (l < 2)
            {
                for (int i = -1; i <= 1; i += 2)
                    for (int k = -1; k <= 1; k += 2) StRivet(s, l, P(0.446f, 0.264f + i * 0.030f, k * 0.110f), X, 0.011f);
            }
            s.Mat(DetailMat.Rubber);
            var grip = l == 0
                ? new[] { new Vector2(0.008f, -0.059f), new Vector2(0.0135f, -0.053f), new Vector2(0.0135f, -0.040f), new Vector2(0.0118f, -0.033f), new Vector2(0.0118f, 0.033f), new Vector2(0.0135f, 0.040f), new Vector2(0.0135f, 0.053f), new Vector2(0.008f, 0.059f) }
                : new[] { new Vector2(0.013f, -0.058f), new Vector2(0.013f, 0.058f) };
            StTurn(s, P(low, 0.178f, 0f), Z, grip, l == 0 ? 10 : l == 1 ? 8 : 6);
        }

        /// <summary>Light bezel, lid rivets, relief valve, data plates, chips in the paint, the frame of the grenade case.</summary>
        private static void StFittings(DetailSink s, int l, DetailMat olive, float foot, in StSeed v)
        {
            Vector3 X = Vector3.right, Y = Vector3.up, Z = Vector3.forward, back = Vector3.back;
            Vector3 P(float x, float y, float z) => V(x, foot + y, z);
            s.Mat(DetailMat.Rubber);
            StPrism(s, P(0f, 0.365f, -0.245f), -X, Y, back, StOct(0.122f, 0.022f, 0.008f), 0.018f, l < 3 ? 0.005f : 0f, true, false, true, true);
            s.Mat(DetailMat.DarkMetal);
            if (v.grenade && l < 3)
            {
                // angle frame round the field of the lid
                for (int i = -1; i <= 1; i += 2)
                {
                    DetailKit.One(s, l, P(0f, 0.476f, i * 0.172f), V(0.628f, 0.008f, 0.014f), Quaternion.identity, Faces.Bottom);
                    DetailKit.One(s, l, P(i * 0.307f, 0.476f, 0f), V(0.014f, 0.008f, 0.330f), Quaternion.identity, Faces.Bottom | Faces.Back | Faces.Front);
                }
            }
            if (l == 3) return;
            if (l == 2)
            {
                StDisc(s, P(0.398f, 0.323f, -0.230f), back, 0.017f, 0.016f, 0f, 6);
                StFace(s, P(0.4415f, 0.330f, 0.065f), X, Y, 0.090f, 0.024f);
                return;
            }
            if (l == 0) for (int i = -1; i <= 1; i += 2) StRivet(s, l, P(i * 0.106f, 0.365f, -0.263f), back, 0.009f);
            // rivets of the lid skirt
            for (int i = -1; i <= 1; i += 2)
                for (int k = 0; k < 2; k++)
                {
                    float x = i * (k == 0 ? 0.170f : 0.222f);
                    StRivet(s, l, P(x, 0.421f, -0.260f), back, 0.011f);
                    StRivet(s, l, P(x, 0.421f, 0.260f), Z, 0.011f);
                }
            // relief valve: flange, knurled cap, hexagon
            StDisc(s, P(0.398f, 0.323f, -0.230f), back, 0.018f, 0.005f, 0.0015f, l == 0 ? 12 : 8);
            StDisc(s, P(0.398f, 0.323f, -0.235f), back, 0.0138f, 0.009f, 0.0015f, l == 0 ? 10 : 8);
            StDisc(s, P(0.398f, 0.323f, -0.244f), back, 0.0065f, 0.004f, 0f, 6);
            for (int side = 1; side >= -1; side -= 2)
            {
                if (side < 0 && !v.grenade) break;
                StPrism(s, P(side * 0.440f, 0.330f, 0.065f), Z, Y, X * side, StRect(0.090f, 0.025f), 0.0022f, l == 0 ? 0.0008f : 0f, true, false, true, false);
                if (l == 0) for (int k = 0; k < 4; k++) StRivet(s, l, P(side * 0.442f, 0.330f + ((k & 2) - 1) * 0.0075f, 0.065f + ((k & 1) * 2 - 1) * 0.038f), X * side, 0.006f);
            }
            if (l != 0) return;
            // chips to bare metal: on the cut edge of the lid, on the flat border and at the rail ends
            for (int i = 0; i < v.chips.Length; i++)
            {
                Vector4 c = v.chips[i];
                float sz = c.y < 0.5f ? -1f : 1f, sx = c.x < 0.5f ? -1f : 1f, rad = c.z;
                Vector3 at, n, along;
                if (i < 4) { at = P(Mathf.Lerp(-0.34f, 0.34f, c.x), 0.456f, sz * 0.254f); n = new Vector3(0f, 1f, sz).normalized; along = X; rad = Mathf.Min(rad, 0.014f); }
                else if (i < 6) { at = P(sx * 0.464f, 0.456f, Mathf.Lerp(-0.13f, 0.13f, c.y)); n = new Vector3(sx, 1f, 0f).normalized; along = Z; rad = Mathf.Min(rad, 0.014f); }
                else if (i < 8) { at = P(Mathf.Lerp(-0.30f, 0.30f, c.x), 0.462f, sz * 0.230f); n = Y; along = X; }
                else { float e = i == 8 ? -1f : 1f; at = P(e * 0.345f + (c.x - 0.5f) * 0.016f, 0.488f, sz * (0.140f + c.y * 0.02f)); n = Y; along = Z; rad = Mathf.Min(rad, 0.012f); }
                StChip(s, at + n * 0.0009f, n, along, rad, (int)(c.w * 997f) + i);
            }
        }

        /// <summary>Furthest level: hull, rim, gasket, lid, skids and the upper corners.</summary>
        private static void StFar(DetailSink s, int l, DetailMat olive, float foot)
        {
            s.Mat(olive);
            DetailKit.One(s, l, V(0f, foot + 0.203f, 0f), V(0.884f, 0.318f, 0.464f), Quaternion.identity, Faces.Top | Faces.Bottom);
            DetailKit.One(s, l, V(0f, foot + 0.426f, 0f), V(0.940f, 0.096f, 0.520f), Quaternion.identity);
            s.Mat(DetailMat.DarkMetal);
            DetailKit.One(s, l, V(0f, foot + 0.056f, 0f), V(0.908f, 0.024f, 0.488f), Quaternion.identity);
            DetailKit.One(s, l, V(0f, foot + 0.361f, 0f), V(0.916f, 0.034f, 0.496f), Quaternion.identity);
            for (int i = -1; i <= 1; i += 2) DetailKit.One(s, l, V(i * 0.375f, foot + 0.022f, 0f), V(0.080f, 0.044f, 0.470f), Quaternion.identity, Faces.Top);
            for (int i = 0; i < 4; i++)
            {
                float sx = (i & 1) * 2 - 1, sz = (i & 2) - 1;
                StBlock(s, l, V(sx * 0.449f, foot + 0.429f, sz * 0.239f), V(0.050f, 0.073f, 0.050f));
            }
        }

        // ------------------------------------------------------------------------------------------------ shapes, at the level that is written now

        /// <summary>A small block over a corner, open below.</summary>
        private static void StBlock(DetailSink s, int l, Vector3 c, Vector3 size) => DetailKit.One(s, l, c, size, Quaternion.identity, Faces.Bottom);

        /// <summary>One flat rectangle that faces n.</summary>
        private static void StFace(DetailSink s, Vector3 c, Vector3 n, Vector3 up, float width, float height)
        {
            Vector3 x = Vector3.Cross(up, n) * (width * 0.5f), y = up * (height * 0.5f);
            s.Quad(c - x - y, c + x - y, c + x + y, c - x + y, n);
        }

        private static Vector2[] StRect(float w, float h)
            => new[] { new Vector2(w * 0.5f, -h * 0.5f), new Vector2(w * 0.5f, h * 0.5f), new Vector2(-w * 0.5f, h * 0.5f), new Vector2(-w * 0.5f, -h * 0.5f) };

        /// <summary>Rectangle of half sides a and b with cut corners.</summary>
        private static Vector2[] StOct(float a, float b, float cut)
            => new[] { new Vector2(a, -b + cut), new Vector2(a, b - cut), new Vector2(a - cut, b), new Vector2(-a + cut, b), new Vector2(-a, b - cut), new Vector2(-a, -b + cut), new Vector2(-a + cut, -b), new Vector2(a - cut, -b) };

        /// <summary>Rounded rectangle of half sides a and b, corners in <paramref name="parts"/> flats.</summary>
        private static Vector2[] StRound(float a, float b, float r, int parts)
        {
            var p = new Vector2[4 * (parts + 1)];
            for (int k = 0; k < 4; k++)
            {
                var c = new Vector2(k == 0 || k == 3 ? a - r : r - a, k < 2 ? b - r : r - b);
                for (int i = 0; i <= parts; i++) { float w = (k + i / (float)parts) * Mathf.PI * 0.5f; p[k * (parts + 1) + i] = c + new Vector2(Mathf.Cos(w), Mathf.Sin(w)) * r; }
            }
            return p;
        }

        /// <summary>A convex outline (in ax and ay, counter clockwise) pushed from o along az. Corners under 49 degrees are shaded round; the
        /// edges at the far end (top) and near end (bottom) are cut by bevel.</summary>
        private static void StPrism(DetailSink s, Vector3 o, Vector3 ax, Vector3 ay, Vector3 az, Vector2[] p, float deep, float bevel, bool top, bool bottom, bool capTop, bool capBottom)
        {
            int n = p.Length;
            var edge = new Vector2[n];
            for (int i = 0; i < n; i++) { Vector2 g = p[(i + 1) % n] - p[i]; edge[i] = new Vector2(g.y, -g.x).normalized; }
            var inner = p;
            if (bevel > 0f)
            {
                inner = new Vector2[n];
                for (int i = 0; i < n; i++) { Vector2 a = edge[(i + n - 1) % n], b = edge[i]; inner[i] = p[i] - (a + b) * (bevel / Mathf.Max(0.3f, 1f + Vector2.Dot(a, b))); }
            }
            float z0 = bottom ? bevel : 0f, z1 = top ? deep - bevel : deep;
            Vector3 W(Vector2 q) => ax * q.x + ay * q.y;
            Vector3 At(Vector2 q, float z) => o + W(q) + az * z;
            Vector3 Normal(int e, int other) => W(Vector2.Dot(edge[e], edge[other]) > 0.65f ? (edge[e] + edge[other]).normalized : edge[e]).normalized;
            float run = 0f;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Vector3 ni = Normal(i, (i + n - 1) % n), nj = Normal(i, j);
                float len = (p[j] - p[i]).magnitude;
                int a = s.V(At(p[i], z0), ni, new Vector2(run, z0)), b = s.V(At(p[j], z0), nj, new Vector2(run + len, z0));
                int c = s.V(At(p[j], z1), nj, new Vector2(run + len, z1)), d = s.V(At(p[i], z1), ni, new Vector2(run, z1));
                s.Q(a, b, c, d);
                if (bevel > 0f && top) s.Q(d, c, s.V(At(inner[j], deep), az, inner[j]), s.V(At(inner[i], deep), az, inner[i]));
                if (bevel > 0f && bottom) s.Q(a, b, s.V(At(inner[j], 0f), -az, inner[j]), s.V(At(inner[i], 0f), -az, inner[i]));
                run += len;
            }
            var t = top ? inner : p;
            if (capTop) for (int i = 1; i + 1 < n; i++) s.T(s.V(At(t[0], deep), az, t[0]), s.V(At(t[i], deep), az, t[i]), s.V(At(t[i + 1], deep), az, t[i + 1]));
            var u = bottom ? inner : p;
            if (capBottom) for (int i = 1; i + 1 < n; i++) s.T(s.V(At(u[0], 0f), -az, u[0]), s.V(At(u[i], 0f), -az, u[i]), s.V(At(u[i + 1], 0f), -az, u[i + 1]));
        }

        /// <summary>Corner wrap: an L with a round corner whose outer face stands at |x| = a and |z| = b, legs <paramref name="leg"/> long,
        /// from y0 to y1, its lips over and under <paramref name="lip"/> wide, the upper edge cut by bevel.</summary>
        private static void StAngle(DetailSink s, int l, float sx, float sz, float a, float b, float r, float y0, float y1, float leg, float lip, float bevel, float edge = 0f)
        {
            int parts = l == 0 ? 3 : l == 1 ? 2 : 1;
            if (l >= 2) bevel = 0f;
            int n = parts + 3;
            Vector3[] outer = new Vector3[n], cut = new Vector3[n], inner = new Vector3[n], normal = new Vector3[n];
            float cx = a - r, cz = b - r, ri = Mathf.Max(0.004f, r - lip);
            void Set(int i, float x, float z, float nx, float nz, float ix, float iz)
            {
                outer[i] = new Vector3(sx * x, 0f, sz * z);
                normal[i] = new Vector3(sx * nx, 0f, sz * nz);
                cut[i] = outer[i] - normal[i] * bevel;
                inner[i] = new Vector3(sx * ix, 0f, sz * iz);
            }
            Set(0, a - leg, b, 0f, 1f, a - leg, b - lip);
            for (int i = 0; i <= parts; i++)
            {
                float w = i / (float)parts * Mathf.PI * 0.5f, sin = Mathf.Sin(w), cos = Mathf.Cos(w);
                Set(1 + i, cx + r * sin, cz + r * cos, sin, cos, a - lip - ri + ri * sin, b - lip - ri + ri * cos);
            }
            Set(n - 1, a, b - leg, 1f, 0f, a - lip, b - leg);
            Vector3 up = Vector3.up, Y0 = up * y0, Y1 = up * y1, Ym = up * (y1 - bevel);
            for (int i = 0; i + 1 < n; i++)
            {
                int j = i + 1;
                // flat legs, round corner
                Vector3 ni = i == 0 ? normal[0] : normal[i], nj = j == n - 1 ? normal[n - 1] : normal[j];
                int p0 = s.V(outer[i] + Y0, ni, new Vector2(outer[i].x + outer[i].z, y0)), p1 = s.V(outer[j] + Y0, nj, new Vector2(outer[j].x + outer[j].z, y0));
                int p2 = s.V(outer[j] + Ym, nj, new Vector2(outer[j].x + outer[j].z, y1)), p3 = s.V(outer[i] + Ym, ni, new Vector2(outer[i].x + outer[i].z, y1));
                s.Q(p0, p1, p2, p3);
                if (bevel > 0f) s.Q(p3, p2, s.V(cut[j] + Y1, up, new Vector2(cut[j].x, cut[j].z)), s.V(cut[i] + Y1, up, new Vector2(cut[i].x, cut[i].z)));
                s.Quad(cut[i] + Y1, cut[j] + Y1, inner[j] + Y1, inner[i] + Y1, up);
                if (l == 0) s.Quad(outer[i] + Y0, outer[j] + Y0, inner[j] + Y0, inner[i] + Y0, -up);
                // the inner edge of a lip that lies on a flat top, so that nobody looks in under it
                if (edge > 0f) s.Quad(inner[i] + Y1, inner[j] + Y1, inner[j] + Y1 - up * edge, inner[i] + Y1 - up * edge, -(ni + nj).normalized);
            }
            // the two cut ends of the legs
            s.Quad(outer[0] + Y0, outer[0] + Ym, inner[0] + Y1, inner[0] + Y0, new Vector3(-sx, 0f, 0f));
            s.Quad(outer[n - 1] + Y0, outer[n - 1] + Ym, inner[n - 1] + Y1, inner[n - 1] + Y0, new Vector3(0f, 0f, -sz));
            if (bevel > 0f)
            {
                s.Tri(outer[0] + Ym, cut[0] + Y1, inner[0] + Y1, new Vector3(-sx, 0f, 0f));
                s.Tri(outer[n - 1] + Ym, cut[n - 1] + Y1, inner[n - 1] + Y1, new Vector3(0f, 0f, -sz));
            }
        }

        /// <summary>Tube along a path at the level that is written now, with flat ends. <paramref name="bend"/>: radius of the bends.</summary>
        private static void StTube(DetailSink s, int l, Vector3[] path, float radius, int sides, float bend)
        {
            var p = path;
            if (bend > 0f && path.Length > 2)
            {
                int parts = l == 0 ? 3 : 2;
                p = new Vector3[2 + (path.Length - 2) * (parts + 1)];
                p[0] = path[0]; p[p.Length - 1] = path[path.Length - 1];
                for (int i = 1, k = 1; i + 1 < path.Length; i++)
                {
                    Vector3 c = path[i], a = c + (path[i - 1] - c).normalized * bend, b = c + (path[i + 1] - c).normalized * bend;
                    for (int j = 0; j <= parts; j++) { float t = j / (float)parts; p[k++] = a * ((1f - t) * (1f - t)) + c * (2f * t * (1f - t)) + b * (t * t); }
                }
            }
            int m = p.Length;
            Vector3 first = (p[1] - p[0]).normalized, before = first;
            Vector3 x = Vector3.Cross(Mathf.Abs(first.y) < 0.95f ? Vector3.up : Vector3.right, first).normalized;
            var last = new int[sides + 1];
            var off = new Vector3[sides];
            float at = 0f;
            for (int i = 0; i < m; i++)
            {
                Vector3 into = i > 0 ? (p[i] - p[i - 1]).normalized : first, on = i + 1 < m ? (p[i + 1] - p[i]).normalized : into;
                Vector3 d = (into + on).normalized;
                x = Quaternion.FromToRotation(before, d) * x; x = (x - d * Vector3.Dot(x, d)).normalized; before = d;
                Vector3 y = Vector3.Cross(d, x);
                // wider across the bend, so that the legs keep their thickness
                Vector3 bent = on - into;
                float thin = Mathf.Max(0.6f, Vector3.Dot(d, on));
                if (i > 0) at += (p[i] - p[i - 1]).magnitude;
                var ring = new int[sides + 1];
                for (int k = 0; k < sides; k++)
                {
                    float w = (k + 0.5f) * Mathf.PI * 2f / sides;
                    Vector3 o = x * Mathf.Cos(w) + y * Mathf.Sin(w), wide = o;
                    if (bent.sqrMagnitude > 1e-6f) { Vector3 e = bent.normalized; wide += e * (Vector3.Dot(o, e) * (1f / thin - 1f)); }
                    off[k] = p[i] + wide * radius;
                    ring[k] = s.V(off[k], o, new Vector2(k * Mathf.PI * 2f * radius / sides, at));
                }
                ring[sides] = ring[0];
                if (i > 0) for (int k = 0; k < sides; k++) s.Q(last[k], last[k + 1], ring[k + 1], ring[k]);
                if (i == 0 || i == m - 1)
                {
                    Vector3 n = i == 0 ? -d : d;
                    for (int k = 1; k + 1 < sides; k++) s.T(s.V(off[0], n, Vector2.zero), s.V(off[k], n, new Vector2(radius, 0f)), s.V(off[k + 1], n, new Vector2(0f, radius)));
                }
                last = ring;
            }
        }

        /// <summary>Turned shape along axis: x of a point is the radius, y the place along the axis from c. Both ends are closed.</summary>
        private static void StTurn(DetailSink s, Vector3 c, Vector3 axis, Vector2[] profile, int sides)
        {
            Quaternion q = DetailKit.Along(axis);
            for (int i = 0; i + 1 < profile.Length; i++)
            {
                Vector2 a = profile[i], b = profile[i + 1], d = b - a;
                Vector2 m = new Vector2(d.y, -d.x).normalized;
                for (int k = 0; k < sides; k++)
                {
                    float w0 = k * Mathf.PI * 2f / sides, w1 = (k + 1) % sides * Mathf.PI * 2f / sides;
                    int V0(Vector2 r, float w) => s.V(c + q * new Vector3(r.x * Mathf.Cos(w), r.y, r.x * Mathf.Sin(w)), q * new Vector3(m.x * Mathf.Cos(w), m.y, m.x * Mathf.Sin(w)), new Vector2(k * 0.012f, r.y));
                    s.Q(V0(a, w0), V0(a, w1), V0(b, w1), V0(b, w0));
                }
            }
            for (int e = 0; e < 2; e++)
            {
                Vector2 r = profile[e == 0 ? 0 : profile.Length - 1];
                Vector3 n = q * new Vector3(0f, e == 0 ? -1f : 1f, 0f);
                Vector3 P(int k) { float w = k * Mathf.PI * 2f / sides; return c + q * new Vector3(r.x * Mathf.Cos(w), r.y, r.x * Mathf.Sin(w)); }
                for (int k = 1; k + 1 < sides; k++) s.T(s.V(P(0), n, Vector2.zero), s.V(P(k), n, new Vector2(r.x, 0f)), s.V(P(k + 1), n, new Vector2(0f, r.x)));
            }
        }

        /// <summary>Flat disc with a cut rim standing on <paramref name="at"/>, no back.</summary>
        private static void StDisc(DetailSink s, Vector3 at, Vector3 axis, float radius, float high, float cut, int sides)
        {
            Quaternion q = DetailKit.Along(axis);
            Vector3 n = q * Vector3.up;
            Vector3 P(int k, float r, float y) { float w = k * Mathf.PI * 2f / sides; return at + q * new Vector3(r * Mathf.Cos(w), y, r * Mathf.Sin(w)); }
            Vector3 Out(int k) { float w = k * Mathf.PI * 2f / sides; return q * new Vector3(Mathf.Cos(w), 0f, Mathf.Sin(w)); }
            for (int k = 0; k < sides; k++)
            {
                int j = (k + 1) % sides;
                int a = s.V(P(k, radius, 0f), Out(k), new Vector2(k * 0.01f, 0f)), b = s.V(P(j, radius, 0f), Out(j), new Vector2((k + 1) * 0.01f, 0f));
                int c = s.V(P(j, radius, high - cut), Out(j), new Vector2((k + 1) * 0.01f, high)), d = s.V(P(k, radius, high - cut), Out(k), new Vector2(k * 0.01f, high));
                s.Q(a, b, c, d);
                if (cut > 0f) s.Q(d, c, s.V(P(j, radius - cut, high), n, new Vector2(k * 0.01f, high)), s.V(P(k, radius - cut, high), n, new Vector2((k + 1) * 0.01f, high)));
            }
            for (int k = 1; k + 1 < sides; k++) s.T(s.V(P(0, radius - cut, high), n, Vector2.zero), s.V(P(k, radius - cut, high), n, new Vector2(radius, 0f)), s.V(P(k + 1, radius - cut, high), n, new Vector2(0f, radius)));
        }

        /// <summary>Rivet head in 18 triangles near, a point of 6 one level out.</summary>
        private static void StRivet(DetailSink s, int l, Vector3 at, Vector3 normal, float d)
        {
            Quaternion q = DetailKit.Along(normal);
            Vector3 n = q * Vector3.up, tip = at + n * (d * 0.34f);
            Vector3 P(int k, float r, float y) { float w = k * Mathf.PI / 3f; return at + q * new Vector3(r * Mathf.Cos(w), y, r * Mathf.Sin(w)); }
            Vector3 Out(int k, float lift) { float w = k * Mathf.PI / 3f; return (q * new Vector3(Mathf.Cos(w), lift, Mathf.Sin(w))).normalized; }
            for (int k = 0; k < 6; k++)
            {
                int j = (k + 1) % 6;
                if (l > 0)
                {
                    s.T(s.V(P(k, d * 0.5f, 0f), Out(k, 0.6f), new Vector2(k * d, 0f)), s.V(P(j, d * 0.5f, 0f), Out(j, 0.6f), new Vector2(j * d, 0f)), s.V(tip, n, Vector2.zero));
                    continue;
                }
                int a = s.V(P(k, d * 0.5f, 0f), Out(k, 0.3f), new Vector2(k * d, 0f)), b = s.V(P(j, d * 0.5f, 0f), Out(j, 0.3f), new Vector2(j * d, 0f));
                int c = s.V(P(j, d * 0.33f, d * 0.26f), Out(j, 1.2f), new Vector2(j * d, d)), e = s.V(P(k, d * 0.33f, d * 0.26f), Out(k, 1.2f), new Vector2(k * d, d));
                s.Q(a, b, c, e);
                s.T(e, c, s.V(tip, n, Vector2.zero));
            }
        }

        /// <summary>Irregular flat flake, longer along than across.</summary>
        private static void StChip(DetailSink s, Vector3 at, Vector3 n, Vector3 along, float radius, int seed)
        {
            var r = new DetailRng(seed);
            Vector3 x = along.normalized, y = Vector3.Cross(n, x).normalized;
            var p = new Vector3[6];
            for (int i = 0; i < p.Length; i++)
            {
                float w = i * Mathf.PI * 2f / p.Length, out_ = radius * r.Range(0.35f, 1f);
                p[i] = at + x * (Mathf.Cos(w) * out_ * 1.25f) + y * (Mathf.Sin(w) * out_ * 0.5f);
            }
            for (int i = 0; i < p.Length; i++) s.Tri(at, p[i], p[(i + 1) % p.Length], n);
        }
    }
}
