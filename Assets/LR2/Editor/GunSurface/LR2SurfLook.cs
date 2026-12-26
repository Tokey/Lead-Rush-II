#if UNITY_EDITOR
using UnityEngine;
using N = LR2.EditorTools.LR2SurfNoise;

namespace LR2.EditorTools
{
    /// <summary>
    /// B264: what a gun's surface looks like at one point. Input is the place on the gun and what the shape says about it
    /// (distance to a sharp edge, how closed-off, how far it sticks out); output is colour, metal, smoothness, shadowing and height.
    /// Wear is contact added up over time. First a contact value: what touches this place (per gun, from how it is carried,
    /// loaded and handled) and how far the shape sticks out. Then four stages in that order, each inside the one before:
    /// the coat turns glossy, then thin, then the metal shows, and old bare metal dulls. No stage has a hard outline.
    /// </summary>
    internal static class LR2SurfLook
    {
        public const byte PaintSteel = 0, BluedSteel = 1, Phosphate = 2, Anodized = 3, BareSteel = 4, Polymer = 5, PolymerMag = 6, Wood = 7,
            Bakelite = 8, Brass = 9, Copper = 10, Nickel = 11, Spring = 12, Rubber = 13, Window = 14, Follower = 15, PolymerTan = 16,
            MarkWhite = 17, MarkRed = 18, MarkYellow = 19,
            RailAlu = 20,   // the sight rails and the riser: hard anodizing as Anodized, with cutter lines and lands worn by mounts
            Count = 21;

        /// <summary>Which table of contact places applies. 0: a part fixed to a gun, judged by its shape alone.</summary>
        public static byte GunId(string gun) => (byte)(gun == "AK12" ? 1 : gun == "AK74N" ? 2 : gun == "Mk18" ? 3 : gun == "FAL" ? 4 : gun == "SVD" ? 5 : gun == "Mk23" ? 6 : 0);

        internal struct In
        {
            public Vector3 p, n;          // place and outward direction, gun space
            public byte finish, gun;
            public float edge, sharp;     // metres to the nearest outward sharp edge, and how sharp it is
            public float corner;          // metres to the nearest sharp edge that runs another way
            public float crease;          // metres to the nearest inward edge
            public float near, far;       // closed-off share, within 12 mm and within 90 mm
            public float outer, proud;    // 0 to 1: nothing reaches further out; it also stands above what is around it
            public float soot;            // 0 to 1: muzzle and ejection port
            public float heat;            // 0 to 1: how close to the muzzle
            public float arc;             // 0 to 1: on the arc the selector lever scratches into the receiver
            public float magRub;          // 0 to 1: the top of the magazine, where it rubs in the well
            public float texel;           // metres per texel
            public float wear;            // overall, 1 = a used service gun
        }

        internal struct Out
        {
            public float r, g, b, metal, smooth, ao, height;
        }

        // ------------------------------------------------------------------ places of contact

        // how a place is rubbed: along the gun, up and down (holsters, magazines, wells), any way (hands, knocks)
        private const byte AlongZ = 0, AlongY = 1, AnyWay = 2;

        private struct Place
        {
            public Vector3 c, r; public float s; public byte dir; public sbyte side;
        }

        /// <summary>An ellipsoid of contact: middle (x, y, z), half sizes, strength, rubbing direction, side (+1 right only, -1 left only).</summary>
        private static Place P(float x, float y, float z, float rx, float ry, float rz, float s, byte dir, sbyte side = 0)
            => new Place { c = new Vector3(x, y, z), r = new Vector3(rx, ry, rz), s = s, dir = dir, side = side };

        // z runs to the muzzle, y up, x to the right. Read off side views of the meshes; what touches comes from how each gun is used.
        private static readonly Place[][] Places =
        {
            new Place[0],
            // AK-12
            new[]
            {
                P(0f, -0.035f, 0.005f, 0.030f, 0.016f, 0.065f, 0.95f, AlongY),          // magazine well lip, the magazine rocks in
                P(0.020f, -0.022f, -0.070f, 0.020f, 0.020f, 0.055f, 0.55f, AnyWay, 1),  // selector side
                P(0.028f, 0.004f, 0.045f, 0.022f, 0.016f, 0.030f, 1.00f, AlongZ, 1),    // charging handle
                P(0f, -0.010f, 0.145f, 0.050f, 0.035f, 0.095f, 0.55f, AlongZ),          // handguard, support hand and barricades
                P(0f, -0.085f, -0.130f, 0.035f, 0.055f, 0.040f, 0.60f, AnyWay),         // pistol grip
                P(0f, -0.070f, -0.075f, 0.018f, 0.014f, 0.045f, 0.80f, AlongZ),         // trigger guard
                P(0f, 0.046f, -0.080f, 0.026f, 0.012f, 0.090f, 0.60f, AlongZ),          // rear of the top cover
                P(0f, 0.046f, 0.150f, 0.026f, 0.012f, 0.070f, 0.55f, AlongZ),           // front rail
                P(0f, 0f, 0.480f, 0.035f, 0.035f, 0.035f, 0.70f, AlongZ),               // muzzle brake
                P(0f, 0.035f, 0.315f, 0.030f, 0.030f, 0.030f, 0.75f, AnyWay),           // gas block and front sight
                P(0f, -0.060f, -0.368f, 0.040f, 0.085f, 0.022f, 0.90f, AnyWay),         // butt pad
                P(0f, -0.025f, -0.210f, 0.035f, 0.040f, 0.025f, 0.60f, AnyWay),         // stock hinge and sling
            },
            // AK-74N
            new[]
            {
                P(0f, -0.038f, 0.000f, 0.030f, 0.018f, 0.070f, 0.95f, AlongY),          // magazine well
                P(0.022f, -0.022f, -0.085f, 0.020f, 0.022f, 0.070f, 0.60f, AnyWay, 1),  // selector side
                P(0.030f, -0.002f, 0.035f, 0.022f, 0.018f, 0.035f, 1.00f, AlongZ, 1),   // charging handle
                P(-0.022f, -0.008f, -0.050f, 0.012f, 0.016f, 0.100f, 0.95f, AlongZ, -1),// optic rail, mounts slide on and off
                P(0f, -0.020f, 0.145f, 0.050f, 0.028f, 0.095f, 0.55f, AlongZ),          // lower handguard
                P(0f, -0.100f, -0.170f, 0.035f, 0.055f, 0.040f, 0.60f, AnyWay),         // pistol grip
                P(0f, -0.072f, -0.085f, 0.018f, 0.014f, 0.045f, 0.90f, AlongZ),         // trigger guard and catch paddle
                P(0f, 0.040f, -0.100f, 0.028f, 0.012f, 0.080f, 0.60f, AlongZ),          // top cover rear
                P(0f, 0.030f, 0.465f, 0.025f, 0.035f, 0.025f, 0.80f, AnyWay),           // front sight ears
                P(0f, 0f, 0.550f, 0.030f, 0.030f, 0.030f, 0.65f, AlongZ),               // muzzle brake
                P(0f, -0.060f, -0.466f, 0.040f, 0.075f, 0.018f, 0.95f, AnyWay),         // butt plate
                P(0f, -0.022f, -0.215f, 0.030f, 0.040f, 0.030f, 0.65f, AnyWay),         // stock hinge and sling
                P(0f, -0.210f, 0.060f, 0.030f, 0.028f, 0.040f, 0.85f, AnyWay),          // magazine floor
            },
            // MK18
            new[]
            {
                P(0f, -0.066f, 0.040f, 0.030f, 0.016f, 0.060f, 1.00f, AlongY),          // magazine well mouth
                P(0f, -0.030f, 0.085f, 0.030f, 0.050f, 0.012f, 0.60f, AlongY),          // front of the well, held by some
                P(0f, 0.033f, -0.118f, 0.038f, 0.014f, 0.028f, 1.00f, AlongZ),          // charging handle
                P(-0.016f, -0.030f, -0.092f, 0.016f, 0.022f, 0.025f, 0.85f, AnyWay, -1),// selector
                P(-0.016f, -0.022f, 0.005f, 0.014f, 0.030f, 0.020f, 0.75f, AnyWay, -1), // bolt catch
                P(0.018f, -0.032f, 0.008f, 0.014f, 0.016f, 0.020f, 0.80f, AnyWay, 1),   // magazine release
                P(0.020f, -0.016f, 0.020f, 0.016f, 0.018f, 0.060f, 0.60f, AlongZ, 1),   // ejection port and dust cover
                P(0f, -0.010f, 0.200f, 0.045f, 0.018f, 0.130f, 0.70f, AlongZ),          // underside of the rail
                P(0f, 0.010f, 0.300f, 0.048f, 0.040f, 0.055f, 0.65f, AlongZ),           // front of the rail, barricades
                P(0f, -0.085f, -0.115f, 0.030f, 0.055f, 0.038f, 0.55f, AnyWay),         // pistol grip
                P(0f, -0.070f, -0.045f, 0.016f, 0.012f, 0.040f, 0.70f, AlongZ),         // trigger guard
                P(0f, 0.020f, 0.075f, 0.040f, 0.030f, 0.040f, 0.45f, AlongZ),           // carry point ahead of the well
                P(0f, -0.040f, -0.322f, 0.040f, 0.080f, 0.022f, 0.90f, AnyWay),         // butt
                P(0f, 0.015f, -0.140f, 0.030f, 0.025f, 0.025f, 0.55f, AnyWay),          // sling point
                P(0f, 0.010f, 0.510f, 0.028f, 0.028f, 0.030f, 0.60f, AlongZ),           // muzzle device
                P(0f, -0.170f, 0.050f, 0.030f, 0.018f, 0.050f, 0.80f, AnyWay),          // magazine floor
            },
            // FAL
            new[]
            {
                P(0f, -0.052f, 0.062f, 0.030f, 0.018f, 0.060f, 1.00f, AlongY),          // magazine well mouth
                P(-0.025f, -0.004f, 0.070f, 0.018f, 0.018f, 0.075f, 0.90f, AlongZ, -1), // cocking handle and its slot
                P(-0.018f, -0.042f, -0.060f, 0.015f, 0.022f, 0.035f, 0.85f, AnyWay, -1),// selector
                P(0f, -0.022f, 0.270f, 0.050f, 0.028f, 0.095f, 0.55f, AlongZ),          // handguard, support hand
                P(0f, -0.095f, -0.095f, 0.032f, 0.050f, 0.040f, 0.60f, AnyWay),         // pistol grip
                P(0f, -0.070f, -0.020f, 0.016f, 0.022f, 0.045f, 0.75f, AlongZ),         // trigger guard
                P(0f, 0.030f, 0.000f, 0.030f, 0.012f, 0.140f, 0.50f, AlongZ),           // top cover, rubs on kit
                P(0f, 0.015f, 0.415f, 0.030f, 0.035f, 0.030f, 0.75f, AnyWay),           // gas regulator and front sight
                P(0f, 0f, 0.515f, 0.022f, 0.022f, 0.030f, 0.60f, AlongZ),               // muzzle
                P(0f, -0.070f, -0.405f, 0.040f, 0.070f, 0.020f, 0.95f, AnyWay),         // butt plate
                P(0f, -0.012f, -0.160f, 0.040f, 0.045f, 0.025f, 0.60f, AnyWay),         // stock hinge and sling
                P(0f, 0.035f, -0.125f, 0.022f, 0.025f, 0.030f, 0.75f, AnyWay),          // rear sight
                P(0f, -0.150f, 0.060f, 0.030f, 0.018f, 0.055f, 0.80f, AnyWay),          // magazine floor
            },
            // SVD
            new[]
            {
                P(0f, -0.045f, 0.025f, 0.028f, 0.018f, 0.055f, 0.95f, AlongY),          // magazine well, rock-in points
                P(0.022f, -0.022f, -0.050f, 0.018f, 0.025f, 0.060f, 0.65f, AnyWay, 1),  // safety side
                P(0.028f, 0.000f, 0.050f, 0.020f, 0.018f, 0.040f, 1.00f, AlongZ, 1),    // charging handle
                P(-0.022f, 0.006f, -0.050f, 0.012f, 0.020f, 0.095f, 0.95f, AlongZ, -1), // scope mount on the side rail
                P(0f, -0.020f, 0.250f, 0.050f, 0.028f, 0.120f, 0.55f, AlongZ),          // handguards
                P(0f, -0.060f, -0.170f, 0.035f, 0.060f, 0.045f, 0.65f, AnyWay),         // grip part of the thumbhole stock
                P(0f, 0.012f, -0.290f, 0.035f, 0.016f, 0.065f, 0.60f, AlongZ),          // cheek rest
                P(0f, -0.060f, -0.428f, 0.040f, 0.075f, 0.018f, 0.95f, AnyWay),         // butt plate
                P(0f, -0.118f, -0.270f, 0.030f, 0.016f, 0.100f, 0.65f, AlongZ),         // toe of the stock
                P(0f, -0.072f, -0.085f, 0.018f, 0.014f, 0.045f, 0.80f, AlongZ),         // trigger guard
                P(0f, 0.020f, 0.685f, 0.022f, 0.030f, 0.022f, 0.80f, AnyWay),           // front sight ears
                P(0f, 0f, 0.770f, 0.022f, 0.022f, 0.035f, 0.65f, AlongZ),               // flash hider
                P(0f, -0.108f, 0.030f, 0.030f, 0.016f, 0.045f, 0.75f, AnyWay),          // magazine floor
            },
            // MK23
            new[]
            {
                P(0f, 0.060f, 0.190f, 0.028f, 0.030f, 0.028f, 1.00f, AlongY),           // muzzle end of the slide, goes into the holster first
                P(0f, 0.070f, 0.095f, 0.028f, 0.012f, 0.130f, 0.60f, AlongZ),           // top edges of the slide
                P(0f, 0.058f, -0.012f, 0.028f, 0.024f, 0.034f, 0.80f, AlongY),          // serrations, racked by hand
                P(0f, 0.003f, 0.096f, 0.018f, 0.022f, 0.020f, 0.85f, AlongY),           // front of the trigger guard
                P(-0.016f, 0.028f, -0.012f, 0.014f, 0.018f, 0.028f, 0.85f, AnyWay, -1), // safety and decocker
                P(-0.016f, 0.033f, 0.070f, 0.012f, 0.014f, 0.035f, 0.75f, AnyWay, -1),  // slide stop
                P(0f, -0.035f, 0.022f, 0.030f, 0.045f, 0.020f, 0.55f, AnyWay),          // front strap
                P(0f, -0.072f, -0.008f, 0.030f, 0.010f, 0.050f, 0.90f, AnyWay),         // magazine floor
                P(0f, 0.078f, 0.172f, 0.014f, 0.012f, 0.018f, 0.85f, AlongY),           // front sight
                P(0f, 0.028f, 0.165f, 0.022f, 0.014f, 0.040f, 0.55f, AlongZ),           // rail under the dust cover
            },
        };

        private static void Contact(in In c, float tx, out float place, out float wz, out float wy, out float wr)
        {
            place = 0f; wz = 0f; wy = 0f; wr = 0f;
            var list = Places[c.gun];
            if (list.Length == 0) return;
            // the borders of the places are pushed about, so that none of them is an ellipse
            Vector3 q = c.p + new Vector3(N.At(c.p, 0.022f, tx, 101u), N.At(c.p, 0.022f, tx, 102u), N.At(c.p, 0.022f, tx, 103u)) * 0.007f;
            for (int i = 0; i < list.Length; i++)
            {
                ref Place k = ref list[i];
                if (k.side != 0 && c.n.x * k.side <= -0.2f) continue;
                float dx = (q.x - k.c.x) / k.r.x, dy = (q.y - k.c.y) / k.r.y, dz = (q.z - k.c.z) / k.r.z;
                float d2 = dx * dx + dy * dy + dz * dz;
                if (d2 >= 2.25f) continue;
                float w = k.s * N.Smooth(1.5f, 0.45f, Mathf.Sqrt(d2));
                // fades to nothing where the face turns away: a plain cut draws a line round a rounded part
                if (k.side != 0) w *= Sat(1f + 5f * c.n.x * k.side);
                if (w > place) place = w;
                if (k.dir == AlongZ) wz = Mathf.Max(wz, w); else if (k.dir == AlongY) wy = Mathf.Max(wy, w); else wr = Mathf.Max(wr, w);
            }
        }

        // ------------------------------------------------------------------ finishes

        private struct Coat
        {
            public Vector3 col, thin, bare, aged; public float metal, smooth, gloss, thinMetal, thinSmooth, bareSmooth, agedSmooth;
            public float thick, grain, grainLen, amount, rust;
        }

        private static Vector3 V(float r, float g, float b) => new Vector3(r, g, b);

        private static Coat CoatOf(byte finish, byte gun)
        {
            // the FAL is parkerized (its baked finish list says blued): a darker grey than the MK18 barrel, it covers a whole receiver
            if (gun == 4 && finish == BluedSteel)
                return new Coat { col = V(0.030f, 0.032f, 0.032f), metal = 0.40f, smooth = 0.28f, gloss = 0.48f, thin = V(0.072f, 0.072f, 0.068f), thinMetal = 0.70f, thinSmooth = 0.46f,
                    bare = V(0.29f, 0.28f, 0.265f), bareSmooth = 0.56f, aged = V(0.125f, 0.113f, 0.098f), agedSmooth = 0.36f, thick = 5e-6f, grain = 4e-6f, grainLen = 0.00040f, amount = 0.95f, rust = 0.5f };
            if (gun == 6 && finish == Phosphate)   // nitrided black slide: smoother and darker than parkerizing
                return new Coat { col = V(0.030f, 0.031f, 0.033f), metal = 0.55f, smooth = 0.43f, gloss = 0.61f, thin = V(0.095f, 0.095f, 0.095f), thinMetal = 0.85f, thinSmooth = 0.58f,
                    bare = V(0.31f, 0.30f, 0.29f), bareSmooth = 0.62f, aged = V(0.17f, 0.16f, 0.145f), agedSmooth = 0.46f, thick = 1e-6f, grain = 1.5e-6f, grainLen = 0.0004f, amount = 0.9f, rust = 0.1f };
            // the MK18's barrel and brake: manganese phosphate, near the anodizing in tone so the front reads as the same gun
            if (gun == 3 && finish == Phosphate)
                return new Coat { col = V(0.033f, 0.034f, 0.036f), metal = 0.45f, smooth = 0.39f, gloss = 0.58f, thin = V(0.090f, 0.090f, 0.087f), thinMetal = 0.75f, thinSmooth = 0.54f,
                    bare = V(0.33f, 0.32f, 0.30f), bareSmooth = 0.60f, aged = V(0.160f, 0.150f, 0.136f), agedSmooth = 0.43f, thick = 4e-6f, grain = 2.4e-6f, grainLen = 0.00040f, amount = 0.90f, rust = 0.15f };
            switch (finish)
            {
                case BluedSteel:   // black oxide: thin and glossy, goes plum-brown as it thins, bright where touched daily
                    return new Coat { col = V(0.040f, 0.043f, 0.052f), metal = 0.85f, smooth = 0.52f, gloss = 0.68f, thin = V(0.115f, 0.100f, 0.090f), thinMetal = 0.95f, thinSmooth = 0.60f,
                        bare = V(0.37f, 0.36f, 0.34f), bareSmooth = 0.66f, aged = V(0.17f, 0.13f, 0.095f), agedSmooth = 0.42f, thick = 1.5e-6f, grain = 1.2e-6f, grainLen = 0.0005f, amount = 1.0f, rust = 1.0f };
                case Phosphate:    // parkerizing: matt and crystalline, holds oil, grey where rubbed
                    return new Coat { col = V(0.048f, 0.051f, 0.049f), metal = 0.45f, smooth = 0.29f, gloss = 0.52f, thin = V(0.108f, 0.108f, 0.102f), thinMetal = 0.75f, thinSmooth = 0.49f,
                        bare = V(0.33f, 0.32f, 0.30f), bareSmooth = 0.58f, aged = V(0.165f, 0.153f, 0.136f), agedSmooth = 0.38f, thick = 5e-6f, grain = 4e-6f, grainLen = 0.00040f, amount = 0.95f, rust = 0.5f };
                case Anodized:     // hard anodizing on aluminium: satin, wears to grey silver on corners only
                    return new Coat { col = V(0.028f, 0.029f, 0.032f), metal = 0.25f, smooth = 0.40f, gloss = 0.54f, thin = V(0.074f, 0.073f, 0.072f), thinMetal = 0.5f, thinSmooth = 0.50f,
                        bare = V(0.34f, 0.34f, 0.34f), bareSmooth = 0.56f, aged = V(0.235f, 0.225f, 0.215f), agedSmooth = 0.45f, thick = 3e-6f, grain = 1.2e-6f, grainLen = 0.0004f, amount = 0.85f, rust = 0f };
                default:           // baked black enamel over grey phosphate: rubs through to the phosphate, seldom to steel
                    return new Coat { col = V(0.032f, 0.033f, 0.035f), metal = 0.15f, smooth = 0.40f, gloss = 0.60f, thin = V(0.082f, 0.082f, 0.077f), thinMetal = 0.55f, thinSmooth = 0.42f,
                        bare = V(0.34f, 0.33f, 0.31f), bareSmooth = 0.56f, aged = V(0.17f, 0.155f, 0.135f), agedSmooth = 0.40f, thick = 9e-6f, grain = 2.2e-6f, grainLen = 0.0006f, amount = 0.95f, rust = 0.3f };
            }
        }

        private static float Sat(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

        // ------------------------------------------------------------------ stamps

        /// <summary>One line of stamped text: the gun, the side of it (+1 right, -1 left), where the line starts as read (z, y), how high
        /// its letters are, and whether the letters are filled with white paint. Invented numbers, no maker's names.</summary>
        private struct Line { public byte gun; public sbyte side; public float z, y, high; public string text; public bool white; }

        private static Line L1(byte gun, sbyte side, float z, float y, float high, string text, bool white = false)
            => new Line { gun = gun, side = side, z = z, y = y, high = high, text = text, white = white };

        private static readonly Line[] Lines =
        {
            // MK18: number and calibre on the magazine well, the three words round the selector
            L1(3, -1, 0.054f, -0.020f, 0.0042f, "W 481207"), L1(3, -1, 0.052f, -0.029f, 0.0032f, "5.56X45"),
            L1(3, -1, -0.070f, -0.019f, 0.0030f, "SAFE", true), L1(3, -1, -0.100f, -0.014f, 0.0030f, "SEMI", true), L1(3, -1, -0.112f, -0.029f, 0.0030f, "AUTO", true),
            // AK-12 and AK-74N: number on the front trunnion, the selector letters on the right
            L1(1, -1, 0.078f, -0.006f, 0.0042f, "1907 4415"), L1(1, 1, -0.040f, -0.030f, 0.0038f, "AB"), L1(1, 1, -0.040f, -0.037f, 0.0038f, "2  1"),
            L1(2, -1, 0.076f, -0.006f, 0.0042f, "5386021"), L1(2, 1, -0.046f, -0.026f, 0.0040f, "AB"), L1(2, 1, -0.046f, -0.036f, 0.0040f, "0 1"),
            // FAL
            L1(4, -1, 0.040f, -0.010f, 0.0040f, "R 20583"), L1(4, -1, 0.038f, -0.018f, 0.0030f, "7.62X51"), L1(4, -1, -0.045f, -0.030f, 0.0032f, "S R A", true),
            // SVD
            L1(5, -1, 0.062f, -0.008f, 0.0042f, "N 3728 79"),
            // MK23: the slide
            L1(6, -1, 0.110f, 0.058f, 0.0036f, ".45 AUTO"), L1(6, -1, 0.040f, 0.058f, 0.0032f, "23-018462"),
        };

        // 5 wide, 7 high, one row per five bits from the top
        private static ulong Glyph(char ch)
        {
            switch (ch)
            {
                case '0': return Rows(14, 17, 19, 21, 25, 17, 14); case '1': return Rows(4, 12, 4, 4, 4, 4, 14); case '2': return Rows(14, 17, 1, 2, 4, 8, 31);
                case '3': return Rows(31, 2, 4, 2, 1, 17, 14); case '4': return Rows(2, 6, 10, 18, 31, 2, 2); case '5': return Rows(31, 16, 30, 1, 1, 17, 14);
                case '6': return Rows(6, 8, 16, 30, 17, 17, 14); case '7': return Rows(31, 1, 2, 4, 8, 8, 8); case '8': return Rows(14, 17, 17, 14, 17, 17, 14);
                case '9': return Rows(14, 17, 17, 15, 1, 2, 12); case 'A': return Rows(14, 17, 17, 31, 17, 17, 17); case 'B': return Rows(30, 17, 17, 30, 17, 17, 30);
                case 'E': return Rows(31, 16, 16, 30, 16, 16, 31); case 'F': return Rows(31, 16, 16, 30, 16, 16, 16); case 'I': return Rows(14, 4, 4, 4, 4, 4, 14);
                case 'M': return Rows(17, 27, 21, 21, 17, 17, 17); case 'N': return Rows(17, 17, 25, 21, 19, 17, 17); case 'O': return Rows(14, 17, 17, 17, 17, 17, 14);
                case 'R': return Rows(30, 17, 17, 30, 20, 18, 17); case 'S': return Rows(15, 16, 16, 14, 1, 1, 30); case 'T': return Rows(31, 4, 4, 4, 4, 4, 4);
                case 'U': return Rows(17, 17, 17, 17, 17, 17, 14); case 'W': return Rows(17, 17, 17, 21, 21, 21, 10); case 'X': return Rows(17, 17, 10, 4, 10, 17, 17);
                case '.': return Rows(0, 0, 0, 0, 0, 12, 12); case '-': return Rows(0, 0, 0, 31, 0, 0, 0);
                default: return 0UL;
            }
        }

        private static ulong Rows(int a, int b, int c, int d, int e, int f, int g)
            => (ulong)a << 30 | (ulong)b << 25 | (ulong)c << 20 | (ulong)d << 15 | (ulong)e << 10 | (ulong)f << 5 | (ulong)g;

        /// <summary>How deep the stamp is at a point, 0 to 1. Only on faces that look straight out to their side.</summary>
        private static float Stamp(in In c, out float paint)
        {
            paint = 0f;
            if (c.gun == 0 || Mathf.Abs(c.n.x) < 0.9f) return 0f;
            for (int i = 0; i < Lines.Length; i++)
            {
                Line k = Lines[i];
                if (k.gun != c.gun || c.n.x * k.side < 0f) continue;
                float dot = k.high / 7f;
                // read from outside: toward the butt on the left side, toward the muzzle on the right
                float u = (k.side < 0 ? k.z - c.p.z : c.p.z - k.z) / dot, v = (k.y - c.p.y) / dot;
                if (v < -1f || v > 8f || u < -1f || u > k.text.Length * 6f) continue;
                float soft = Mathf.Max(0.35f, 0.6f * c.texel / dot);
                // the four dots around the point, blended: a struck letter has no hard corners
                float fu = u - 0.5f, fv = v - 0.5f;
                int x = Mathf.FloorToInt(fu), y = Mathf.FloorToInt(fv);
                float ax = fu - x, ay = fv - y, sum = 0f;
                for (int dy = 0; dy < 2; dy++)
                    for (int dx = 0; dx < 2; dx++)
                    {
                        int gx = x + dx, gy = y + dy;
                        if (gx < 0 || gy < 0 || gy > 6 || gx / 6 >= k.text.Length || gx % 6 > 4) continue;
                        if ((Glyph(k.text[gx / 6]) >> ((6 - gy) * 5 + (4 - gx % 6)) & 1UL) != 0UL) sum += (dx == 0 ? 1f - ax : ax) * (dy == 0 ? 1f - ay : ay);
                    }
                float depth = N.Smooth(0.5f - soft, 0.5f + soft, sum);
                if (depth > 0f) { paint = k.white ? 1f : 0f; return depth; }
            }
            return 0f;
        }
        private static float Mix(float a, float b, float t) => a + (b - a) * t;
        private static Vector3 Mix(in Vector3 a, in Vector3 b, float t) => new Vector3(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t);
        private static readonly Vector3 AlongGun = new Vector3(0f, 0f, 1f), UpDown = new Vector3(0f, 1f, 0.2f);
        private static readonly Vector3 Dust = new Vector3(0.105f, 0.09f, 0.072f), Soil = new Vector3(0.020f, 0.017f, 0.013f), Rust = new Vector3(0.11f, 0.050f, 0.024f),
            Soot = new Vector3(0.012f, 0.012f, 0.013f), Bloom = new Vector3(0.085f, 0.072f, 0.058f);

        /// <summary>
        /// The story of the edges around a point: about -0.4 to 0.4, the higher the more worn; and the fast field that makes a
        /// worn line wider and narrower along its length, about -0.5 to 0.5.
        /// </summary>
        public static void Story(in Vector3 p, float tx, out float story, out float along)
        {
            story = 0.62f * N.Fbm(p, 0.012f, 2, tx, 71u) + 0.38f * N.Fbm(p, 0.040f, 2, tx, 72u);
            along = N.Fbm(p, 0.0050f, 2, tx, 73u);
        }

        /// <summary>Noise drawn out along one axis, 0 along the gun (z), 1 up and down: what rubbing that way leaves behind.</summary>
        private static float Streaks(in Vector3 p, bool upDown, float wavelength, float tx, uint seed)
        {
            Vector3 q = upDown ? new Vector3(p.x, p.y * 0.14f, p.z) : new Vector3(p.x, p.y, p.z * 0.12f);
            return N.Fbm(q, wavelength, 3, tx, seed);
        }

        public static void Compose(in In c, out Out o)
        {
            float tx = c.texel;
            Vector3 p = c.p;
            float big = N.Fbm(p, 0.05f, 3, tx, 1u), mid = N.Fbm(p, 0.0085f, 3, tx, 2u), fine = N.At(p, 0.0008f, tx, 3u);
            float big01 = Sat(big * 0.5f + 0.5f), mid01 = Sat(mid * 0.5f + 0.5f);
            float open = Sat(1f - c.far * 2.4f);                 // 1 = sticks out, 0 = deep inside
            float occ = Sat(c.near * 2.6f);
            float crease = Sat(1f - c.crease / (0.0011f + tx));
            float reachable = open * (1f - occ);

            // -------- contact: what has touched this place, over the years
            Contact(c, tx, out float place, out float wz, out float wy, out float wr);
            float stick = c.proud * open, side = c.outer * open;
            if (c.magRub > 0f) wy = Mathf.Max(wy, c.magRub * (0.4f + 0.6f * side));
            float touch = place * (0.30f + 0.45f * side + 0.40f * stick) + 0.34f * side + 0.62f * stick + 0.10f * place * open;
            touch = Mathf.Max(touch, c.magRub * (0.35f + 0.5f * side));
            touch *= (1f - 0.75f * occ) * c.wear;
            // an attachment has no table: its corners and knobs are what gets hit, so the shape counts for more
            // the depth maps do not look from behind, and the back of an optic is what the player sees all the time
            if (c.gun == 0) touch = touch * 1.25f + (0.06f + 0.34f * Sat(-c.n.z)) * reachable * c.wear;
            // a scattering in time: some stretches were luckier than others
            float patch = N.Fbm(p, 0.022f, 3, tx, 104u);
            touch *= 0.86f + 0.34f * patch;
            // the way it was rubbed draws the soft stages out into streaks
            // the two directions fade into each other: a plain switch drew a line where the magazine starts to rub
            float wUp = Sat((wy - Mathf.Max(wz, wr)) / 0.25f);
            bool upDown = wUp > 0.5f;
            float streak = wUp <= 0f ? Streaks(p, false, 0.0045f, tx, 105u) : wUp >= 1f ? Streaks(p, true, 0.0045f, tx, 105u)
                : Mix(Streaks(p, false, 0.0045f, tx, 105u), Streaks(p, true, 0.0045f, tx, 105u), wUp);
            float cloud = N.Fbm(p, 0.0060f, 4, tx, 106u);
            float grain = Mathf.Lerp(cloud, streak, Sat(Mathf.Max(wz, wy) * 0.5f + 0.82f));

            // -------- edges: each stretch has its story, contact decides how far it got
            Story(p, tx, out float story, out float alongRaw);
            float degree = 0f, rough = 0f, line = 0f, halo = 0f, shine = 0f;
            if (c.sharp > 0f && c.edge < 0.0030f)
            {
                degree = story * 1.7f + 1.00f * touch + 0.22f * open - 0.30f * occ - 0.08f + 0.25f * (Mathf.Min(c.wear, 1.6f) - 1f) + (c.gun == 0 ? 0.20f : 0f);
                rough = N.Smooth(0.14f, 0.26f, story) * N.Smooth(0.15f, 0.55f, touch);
                float jag = 0.6f * N.At(p, 0.0021f, tx, 74u) + 0.4f * N.At(p, 0.0008f, tx, 76u);
                float run = alongRaw + 0.16f * jag;
                float width = (0.00018f + 0.00046f * N.Smooth(0.25f, 0.85f, degree) + 0.00110f * rough * Sat(0.5f + 1.3f * alongRaw)) * Sat(0.55f + 1.25f * run + 0.18f * jag) * (0.5f + 0.6f * c.sharp);
                float d = c.edge + 0.00007f * jag;
                float w = Mathf.Max(width, 0.75f * tx);
                // 12-26, realism: a real rifle is not outlined. Bare metal only on the stretches that are truly rubbed; most of the
                // length of every edge stays as dark as the face beside it
                float chosen = N.Smooth(0.02f, 0.30f, story + 0.45f * (touch - 0.55f) + 0.20f * alongRaw);
                line = Sat(1.35f * (1f - d / (w * 1.35f))) * Mathf.Min(1f, width / (0.7f * tx)) * N.Smooth(0.34f, 0.80f, degree + 0.30f * run + 0.25f * rough) * chosen;
                halo = Sat(1f - d / (0.0011f + 0.0017f * N.Smooth(0.3f, 0.9f, degree))) * N.Smooth(0.05f, 0.55f, degree + 0.25f * run) * c.sharp;
                halo *= halo * (3f - 2f * halo) * chosen;
                shine = Sat(1f - c.edge / 0.0030f) * N.Smooth(-0.20f, 0.25f, degree) * c.sharp * (0.15f + 0.85f * chosen);
                line *= c.sharp > 0.25f ? 1f : c.sharp * 4f;
                line *= 1f - occ;
            }
            // where two edges meet, everything hits first: a small soft knock, not on every corner
            float knock = 0f;
            if (c.sharp > 0f && c.corner < 0.0030f)
            {
                float u = c.corner / (0.0009f + 0.0009f * mid01);
                knock = Mathf.Exp(-u * u) * N.Smooth(-0.12f, 0.22f, story + 0.35f * (touch - 0.4f)) * (0.3f + 0.7f * open) * (1f - occ) * c.sharp * Mathf.Min(1f, c.wear);
            }

            // -------- the four stages on the surfaces themselves
            float handled = N.Smooth(0.05f, 0.55f, N.Fbm(p, 0.030f, 3, tx, 119u)) * reachable;
            float burnish = N.Smooth(0.12f, 0.72f, touch + 0.16f * grain + 0.08f * patch + 0.34f * handled);
            // a broad flat that only faces out gets glossy and no more: thinning needs a named place or something that stands proud
            // flats are polished long before they lose colour: the grey comes where something stands proud, and by degrees
            float thinned = N.Smooth(0.46f, 1.36f, touch + 0.30f * grain + 0.06f * mid) * Sat(0.18f + 0.7f * place + 1.7f * stick + 0.6f * c.magRub);
            float bare = N.Smooth(0.98f, 1.45f, touch + 0.30f * grain + 0.14f * mid + 0.10f * fine + 0.12f * N.At(p, 0.0019f, tx, 110u)) * Sat(stick * 1.7f * (0.45f + place) + rough);

            // flats resist: the colour goes within a few millimetres of an edge, the middle of a flat is only polished. Without
            // this the whole top of a narrow slide counts as standing proud and turns grey in blotches
            float rim6 = c.sharp > 0f ? Sat(1f - (c.edge - 0.0006f) / 0.0030f) : 0f;
            thinned *= Mix(0.22f + 0.40f * c.magRub, 1f, rim6);
            bare *= Mix(0.10f, 1f, rim6);

            // -------- scratches: families from one kind of event, all in its direction
            float least = 2.0f * tx;
            float famZ = 0f, famY = 0f, famR, deep, hair;
            float rz = 0f, ry = 0f;
            float wzz = Sat(wz * 1.4f) * (0.35f + 0.65f * side) * reachable, wyy = Sat(wy * 1.4f) * (0.35f + 0.65f * side) * reachable;
            if (wzz > 0.02f) famZ = N.Scratch(p, c.n, AlongGun, 0.0115f, 0.00016f, least, 0.65f * c.wear, 0.14f, 31u, out rz) * wzz;
            if (wyy > 0.02f) famY = N.Scratch(p, c.n, UpDown, 0.0095f, 0.00013f, least, 0.60f * c.wear, 0.16f, 33u, out ry) * wyy;
            famR = N.Scratch(p, c.n, AlongGun, 0.0080f, 0.00012f, least, 0.60f * c.wear, 3f, 37u, out float rr) * Sat(wr * 1.2f + 0.9f * touch + 0.18f) * reachable;
            // the few long ones every gun collects, wherever it was put down
            float longOne = N.Scratch(p, c.n, AlongGun, 0.028f, 0.00034f, least, 0.46f * c.wear, 0.60f, 39u, out float rl) * Sat(0.50f + side) * reachable;
            hair = N.Scratch(p, c.n, upDown ? UpDown : AlongGun, 0.0065f, 0.00009f, least, 0.95f * c.wear, 0.9f, 41u, out float rh);
            if (wUp > 0f && wUp < 1f)
                hair = Mix(hair, N.Scratch(p, c.n, upDown ? AlongGun : UpDown, 0.0065f, 0.00009f, least, 0.95f * c.wear, 0.9f, 41u, out _), Mathf.Min(wUp, 1f - wUp));
            // hair scratches come where things have brushed, in clumps: spread evenly they read as noise
            hair *= Sat(0.12f + 1.35f * touch) * reachable * (0.15f + 0.85f * N.Smooth(0.42f, 0.70f, N.Fbm01(p, 0.024f, 2, tx, 135u)));
            // a long one skips where the thing that cut it bounced
            longOne *= N.Smooth(-0.45f, 0.10f, N.At(p, 0.0042f, tx, 112u));
            float family = Mathf.Max(Mathf.Max(famZ, famY), famR);
            deep = Mathf.Max(longOne * (rl > 0.45f ? 1f : 0.55f), Mathf.Max(rz > 0.80f ? famZ : 0f, Mathf.Max(ry > 0.80f ? famY : 0f, rr > 0.85f ? famR : 0f)));
            family = Sat(family * 1.5f); deep = Sat(deep * 1.5f); hair = Sat(hair * 1.4f);

            // -------- dents: real height, the coat stays. A smooth shallow bowl dragged along the gun: a raised ring or a round
            // floor catches the light as an outline and reads as a drilled hole
            float nick = 0f, nickH = 0f, nickBare = 0f;
            {
                N.Cells(p, 0.0075f, 21u, out float rnd, out Vector3 at);
                // only slow fields here: a chance that follows the edge distance would cut a dent off in mid-bowl
                float chance = c.wear * Mathf.Min(0.4f, 0.004f + 0.012f * open + 0.08f * place * open + 0.07f * stick);
                if (c.finish == Wood) chance = c.wear * (0.03f + 0.09f * open * (0.3f + place));
                if (rnd < chance)
                {
                    int hx = Mathf.RoundToInt(at.x * 20000f), hy = Mathf.RoundToInt(at.y * 20000f), hz = Mathf.RoundToInt(at.z * 20000f);
                    float size = N.Hash01(hx, hy, hz, 23u), hard = N.Hash01(hx, hy, hz, 24u);
                    float weight = N.Smooth(0f, 0.3f, 1f - rnd / chance);
                    float rad = Mathf.Max(0.0006f + 0.0016f * size * size, 4f * tx);
                    Vector3 off = p - at;
                    off.z *= 0.45f; off.y *= 1.25f;
                    float dist = off.magnitude / rad * (1f + 0.40f * N.At(p, 0.0022f, tx, 22u));
                    if (dist < 1.4f)
                    {
                        float bowl = 1f - dist * dist / 1.96f;
                        bowl *= bowl * weight;
                        nickH = -rad * 0.085f * bowl;
                        nick = bowl;
                        // only the floor of the hardest hits loses the coat
                        nickBare = bowl * N.Smooth(0.75f, 0.92f, hard) * Sat(2f * touch - 0.3f);
                    }
                }
            }

            // oil and handling film: patches that are smoother and a little darker
            Vector3 warp = p + new Vector3(N.At(p, 0.03f, tx, 51u), N.At(p, 0.03f, tx, 52u), N.At(p, 0.03f, tx, 53u)) * 0.012f;
            float oil = N.Smooth(0.45f, 0.75f, N.Fbm01(warp, 0.035f, 3, tx, 5u)) * (0.35f + 0.65f * reachable);
            float sweat = Sat(wr * 1.3f) * N.Smooth(0.30f, 0.75f, N.Fbm01(p, 0.0065f, 2, tx, 8u)) * reachable;
            // dirt in the hollows and creases
            float grime = Sat((occ - 0.16f) * 1.7f + crease * 0.55f) * (0.5f + 0.5f * mid01) * Mathf.Min(1f, 0.4f + c.wear);
            // a thin dust film on what faces up and is left alone
            float film = N.Smooth(0.45f, 0.95f, c.n.y) * 0.20f * N.Fbm01(p, 0.02f, 2, tx, 6u) * (1f - oil) * (1f - burnish);

            Vector3 col; float metal, smooth, height = nickH;
            switch (c.finish)
            {
                case PaintSteel: case BluedSteel: case Phosphate: case Anodized: case RailAlu:
                {
                    Coat k = CoatOf(c.finish == RailAlu ? Anodized : c.finish, c.gun);
                    float a = k.amount;
                    float s3 = Mathf.Max(bare * a, line * a * 0.72f);
                    float s2 = Mathf.Max(thinned * a, halo * (c.gun == 0 ? 0.50f : 0.36f) * a);
                    // and a faint grey along the used stretches of every edge, so a long edge reads from the shoulder
                    s2 = Mathf.Max(s2, shine * shine * (c.gun == 0 ? 0.18f : 0.10f) * Sat(0.7f + 1.2f * alongRaw) * a);
                    float s1 = Mathf.Max(burnish, shine * 0.6f);
                    s2 = Mathf.Max(s2, knock * 0.95f * a);
                    s3 = Mathf.Max(s3, N.Smooth(0.45f, 0.85f, knock * (1f + 0.35f * N.At(p, 0.0007f, tx, 113u))) * a * 0.85f);
                    // one scratch: a thin trace through the gloss, the deep ones down to the metal where the coat is tired
                    s2 = Mathf.Max(s2, family * (0.55f + 0.35f * thinned));
                    s2 = Mathf.Max(s2, deep);
                    s2 = Mathf.Max(s2, hair * 0.30f);   // the fine ones catch a little light of their own
                    s3 = Mathf.Max(s3, N.Smooth(0.45f, 0.95f, deep) * N.Smooth(0.15f, 0.65f, touch) * 0.9f);
                    s3 = Mathf.Max(s3, nickBare * 0.8f);
                    s2 = Mathf.Max(s2, Mathf.Max(nickBare, nick * 0.30f * Sat(2f * touch)));
                    // the selector lever drags its tip over the receiver every time it is moved
                    if (c.arc > 0f)
                    {
                        float brk = Sat(0.75f + 1.1f * N.At(p, 0.0045f, tx, 107u));
                        s2 = Mathf.Max(s2, Sat(c.arc * 2.2f) * (0.65f + 0.35f * mid01));
                        s3 = Mathf.Max(s3, N.Smooth(0.45f, 0.92f, c.arc) * brk * 0.9f);
                    }
                    // an optic is looked after: grey on its corners, bright only in short dashes
                    if (c.gun == 0 && c.finish == Anodized) s3 *= 0.30f + 0.70f * N.Smooth(0.05f, 0.35f, N.Fbm(p, 0.0060f, 2, tx, 114u));
                    // mounts slide on and off a rail: the shoulders of its lands are rubbed to the aluminium, unevenly
                    if (c.finish == RailAlu && c.sharp > 0f && c.n.y > 0.3f)
                    {
                        float used = N.Smooth(0.02f, 0.55f, story + 0.6f * N.At(p, 0.0045f, tx, 120u) + 0.25f * N.At(p, 0.0012f, tx, 121u)) * c.sharp * reachable;
                        s3 = Mathf.Max(s3, Sat(1.4f * (1f - c.edge / 0.00065f)) * used * 0.65f);
                        s2 = Mathf.Max(s2, Sat(1f - c.edge / 0.0018f) * used * 0.55f);
                    }
                    s2 = Mathf.Max(s2, s3); s1 = Mathf.Max(s1, s2);

                    // the coat: never one flat black, each patch of it has its own tone and gloss
                    col = k.col * (1f + 0.10f * big + 0.05f * mid + 0.04f * fine);
                    smooth = k.smooth + 0.10f * big + 0.08f * patch + 0.04f * cloud + 0.035f * fine;
                    metal = k.metal;
                    // stage 1: burnished, almost the same colour, much glossier, streaked the way it was rubbed
                    float gloss = k.gloss + 0.07f * streak + 0.04f * cloud;
                    smooth = Mix(smooth, gloss, s1);
                    col *= 1f + 0.10f * s1;
                    // stage 2: thinned, warmer grey
                    Vector3 thin = k.thin * (1f + 0.22f * streak + 0.10f * fine);
                    col = Mix(col, thin, s2); metal = Mix(metal, k.thinMetal, s2); smooth = Mix(smooth, k.thinSmooth + 0.08f * streak, s2);
                    // stage 3 and 4: metal; what is not touched every day has dulled
                    float aged = N.Smooth(-0.55f, 0.60f, 0.7f * N.Fbm(new Vector3(p.x, p.y, p.z * 0.3f), 0.011f, 3, tx, 108u) - 0.9f * (touch - 0.75f) - 0.25f * stick - 0.20f * line + 0.4f * occ);
                    aged = Mix(aged, 0.45f, line * 0.6f);
                    Vector3 metalCol = Mix(k.bare, k.aged, aged) * (1f + 0.16f * streak + 0.10f * mid + 0.10f * fine);
                    float metalSmooth = Mix(k.bareSmooth, k.agedSmooth, aged) + 0.08f * streak - 0.05f * hair;
                    col = Mix(col, metalCol, s3); metal = Mix(metal, 1f, s3); smooth = Mix(smooth, metalSmooth, s3);
                    // hair scratches live in the gloss and barely in the colour
                    smooth -= 0.13f * hair * (rh > 0.35f ? 1f : -0.8f);
                    col *= 1f + 0.55f * hair;
                    // rust: fine freckles where sweat sits on blued steel, a bloom in a few hollows
                    if (k.rust > 0f)
                    {
                        float freckle = N.Smooth(0.52f, 0.70f, N.At(p, 0.00065f, tx, 10u)) * N.Smooth(0.60f, 0.80f, N.Fbm01(p, 0.011f, 2, tx, 9u) + 0.18f * sweat + 0.10f * occ);
                        float bloom = N.Smooth(0.66f, 0.90f, N.Fbm01(p, 0.0050f, 3, tx, 11u) + 0.20f * occ) * occ;
                        float r = Sat(freckle * (0.35f + 0.5f * sweat) * (1f - s1 * 0.6f) + bloom * 0.45f) * k.rust * Mathf.Min(1f, c.wear);
                        col = Mix(col, Rust * (0.7f + 0.6f * mid01), r); metal *= 1f - 0.8f * r; smooth = Mix(smooth, 0.24f, r);
                    }
                    // bare metal carries the grain of whatever brushed over it
                    float brush = Mathf.Clamp(N.At(new Vector3(p.x, p.y, p.z * 0.07f), 0.0008f, tx, 115u) + 0.6f * N.At(new Vector3(p.x, p.y, p.z * 0.12f), 0.0022f, tx, 116u), -1f, 1f);
                    col *= 1f + (0.16f * s3 + 0.06f * s2) * brush;
                    smooth += (0.07f * s3 + 0.05f * Mathf.Max(s1, 0.3f)) * brush;
                    // heat near the muzzle: straw going to plum on steel, much less on aluminium
                    float heat = N.Smooth(0.25f, 0.95f, c.heat + 0.12f * big) * (c.finish == Anodized || c.finish == RailAlu ? 0.2f : 0.8f);
                    if (heat > 0f)
                    {
                        Vector3 tint = Mix(V(1.45f, 1.15f, 0.82f), V(1.30f, 0.97f, 1.18f), Sat((c.heat - 0.6f) * 2.5f + mid * 0.4f));
                        col = Mix(col, V(col.x * tint.x, col.y * tint.y, col.z * tint.z), heat);
                    }
                    // the layers are microns thick: the step between them is kept shallow, or every worn edge turns wavy
                    height += ((1f - s3) * k.thick + (1f - s2) * k.thick * 0.5f) * 0.45f;
                    height += (1f - 0.75f * s2) * (k.grain * N.At(p, k.grainLen, tx, 12u) + k.grain * 0.6f * N.At(p, k.grainLen * 2.3f, tx, 13u));
                    height -= family * 3e-6f + deep * 1.6e-5f + hair * 1.0e-6f;
                    // fine machining lines under the anodizing: across the rail on what faces out, level on the slot walls
                    if (c.finish == RailAlu)
                    {
                        float u = Mathf.Abs(c.n.z) > 0.7f ? p.y : p.z;
                        const float pitch = 0.00055f;
                        float cut = Mathf.Sin(u * (2f * Mathf.PI / pitch) + 1.6f * N.At(p, 0.0030f, tx, 122u)) * Sat(2.5f - 6f * tx / pitch);
                        cut *= (0.6f + 0.4f * mid01) * (1f - s3);
                        height += 2.2e-6f * cut;
                        smooth += 0.050f * cut;
                        col *= 1f + 0.09f * cut;
                    }
                    break;
                }
                case BareSteel: case Spring: case Brass: case Copper: case Nickel:
                {
                    // white metal parts in a gun are oiled, carboned and streaked, never chrome
                    Vector3 b = c.finish == Brass ? V(0.78f, 0.59f, 0.27f) : c.finish == Copper ? V(0.72f, 0.40f, 0.27f)
                        : c.finish == Nickel ? V(0.52f, 0.48f, 0.42f) : c.finish == Spring ? V(0.17f, 0.17f, 0.18f) : V(0.250f, 0.242f, 0.228f);
                    float tarnish = Sat(0.32f + 0.55f * occ + 0.40f * (1f - big01) - 0.35f * burnish + 0.30f * cloud);
                    float polish = Sat(Mathf.Max(Mathf.Max(burnish * 0.8f, shine * 0.8f), 0.3f * N.Smooth(0.0f, 0.5f, streak))) * Mathf.Min(1f, c.wear);
                    col = b * (0.84f + 0.20f * mid01 + 0.07f * streak + 0.04f * fine);
                    col = Mix(col, V(col.x * 0.47f, col.y * 0.40f, col.z * 0.33f), tarnish * (c.finish == BareSteel || c.finish == Spring ? 0.70f : 0.70f));
                    col = Mix(col, b * 1.3f, polish * 0.40f);
                    metal = 1f;
                    smooth = 0.52f + 0.15f * polish - 0.14f * tarnish + 0.06f * mid + 0.05f * streak - 0.08f * hair;
                    height += 1.4e-6f * N.At(V(p.x * 0.6f, p.y * 0.6f, p.z * 7f), 0.0016f, tx, 15u) * (1f - polish * 0.6f);
                    height -= family * 3e-6f + deep * 1.2e-5f;
                    break;
                }
                case Wood:
                {
                    // laminate: thin layers across the stock, sanded round, so the glue lines draw contours; fibres run along the gun
                    float bend = N.Fbm(p, 0.06f, 2, tx, 61u) * 0.0022f;
                    float layer = (p.x + bend + p.y * 0.18f) / 0.0015f;
                    float fr = layer - Mathf.Floor(layer);
                    float glue = N.Smooth(0.16f, 0.02f, fr) + N.Smooth(0.86f, 0.99f, fr) * 0.5f;
                    float tone = N.Hash01(Mathf.FloorToInt(layer), 3, 5, 62u);
                    float fibre = N.At(new Vector3(p.x * 9f, p.y * 9f, p.z * 0.35f), 0.0035f, tx, 63u);
                    float pore = N.Smooth(0.55f, 0.9f, N.At(new Vector3(p.x * 14f, p.y * 14f, p.z * 0.6f), 0.0030f, tx, 64u));
                    Vector3 w0 = new Vector3(0.235f, 0.085f, 0.030f), w1 = new Vector3(0.135f, 0.044f, 0.016f);
                    col = Mix(w0, w1, Sat(0.35f + 0.5f * tone + 0.25f * fibre));
                    col = Mix(col, new Vector3(0.060f, 0.022f, 0.009f), glue * 0.42f);
                    col = Mix(col, col * 0.62f, pore * 0.5f);
                    col *= 1f + 0.10f * big;
                    // hands darken and shine the lacquer long before it gives way
                    float smear = N.Fbm01(warp, 0.030f, 4, tx, 117u);
                    float dark = Sat(N.Smooth(0.35f, 0.75f, smear) * (0.35f + 0.9f * Mathf.Max(place, wr)) + 0.35f * N.Smooth(0.3f, 0.9f, patch) * reachable);
                    col *= 1f - 0.30f * dark;
                    // rubbed through only on edges, corners, where it is held and in scratches, thinning out softly along the fibres
                    float held = Mathf.Max(place, wr) * open * N.Smooth(0.32f, 0.78f, N.Fbm01(V(p.x, p.y, p.z * 0.35f), 0.011f, 3, tx, 118u));
                    float w = Mathf.Max(Mathf.Max(line * 0.9f, halo * 0.7f), knock) + 0.45f * bare + 0.70f * held + 0.30f * nick;
                    w *= c.wear * (1f + 0.55f * fibre + 0.30f * N.At(p, 0.0016f, tx, 65u));
                    w = Mathf.Max(w + hair * 0.20f, deep * 0.7f) * (1f - 0.6f * occ);
                    float raw = N.Smooth(0.30f, 1.15f, w);
                    col = Mix(col, V(col.x * 1.05f + 0.055f, col.y * 1.12f + 0.046f, col.z * 1.2f + 0.033f), raw * 0.75f);
                    col = Mix(col, col * 0.45f, nick * 0.65f);                                   // a dent bruises the wood dark
                    col = Mix(col, col * 0.60f, pore * dark * 0.6f);                             // grime pressed into the pores
                    metal = 0f;
                    smooth = Mix(0.66f + 0.06f * big + 0.11f * dark + 0.03f * patch, 0.34f + 0.08f * mid, raw) - 0.08f * hair - 0.08f * family;
                    height += (1f - raw) * 1.4e-5f + raw * (pore * -1.2e-5f + fibre * 5e-6f) - family * 4e-6f - deep * 2.2e-5f;
                    height += (1f - raw) * 1.5e-6f * N.At(p, 0.0012f, tx, 65u) + nickH * 0.8f;
                    break;
                }
                case Bakelite:
                {
                    // phenolic resin with filler: clouds of orange-brown and dark red-brown, glossy when new
                    Vector3 q = p + new Vector3(N.At(p, 0.012f, tx, 71u), N.At(p, 0.012f, tx, 72u), N.At(p, 0.012f, tx, 73u)) * 0.008f;
                    float cl = N.Fbm01(q, 0.014f, 4, tx, 74u);
                    float fleck = N.Smooth(0.72f, 0.9f, N.At(p, 0.0012f, tx, 75u) * 0.5f + 0.5f);
                    col = Mix(new Vector3(0.185f, 0.047f, 0.016f), new Vector3(0.100f, 0.027f, 0.011f), 0.25f + 0.5f * cl);
                    col = Mix(col, new Vector3(0.24f, 0.085f, 0.03f), fleck * 0.14f);
                    float rubbed = N.Smooth(0.35f, 1.05f, touch + 0.5f * Streaks(p, true, 0.008f, tx, 111u) + 0.25f * mid);
                    float scuff = Sat(Mathf.Max(Mathf.Max(rubbed * 0.75f, thinned), Mathf.Max(halo, family)));
                    Vector3 pale = new Vector3(col.x * 1.18f + 0.020f, col.y * 1.3f + 0.016f, col.z * 1.35f + 0.008f);
                    col = Mix(col, pale, Mathf.Max(scuff * 0.55f, Mathf.Max(line * 0.9f, deep * 0.85f)));
                    col = Mix(col, col * 0.45f, nick * 0.6f);
                    col = Mix(col, col * 0.75f, sweat * 0.5f);
                    metal = 0f;
                    smooth = Mix(0.60f + 0.03f * oil + 0.05f * big + 0.06f * patch + 0.05f * cloud, 0.40f + 0.10f * streak, scuff) - 0.14f * hair * (rh > 0.35f ? 1f : -0.6f);
                    height += -family * 4e-6f - deep * 2.0e-5f + 1.0e-6f * fine;
                    break;
                }
                case MarkWhite: case MarkRed: case MarkYellow:
                    col = c.finish == MarkRed ? new Vector3(0.55f, 0.03f, 0.02f) : c.finish == MarkYellow ? new Vector3(0.70f, 0.52f, 0.04f) : new Vector3(0.72f, 0.72f, 0.68f);
                    col *= 0.85f + 0.15f * mid01; metal = 0f; smooth = 0.35f + 0.1f * oil;
                    break;
                default:
                {
                    // polymers and rubber
                    Vector3 b; float sm, bump, bumpLen;
                    switch (c.finish)
                    {
                        case PolymerMag: b = new Vector3(0.028f, 0.027f, 0.025f); sm = 0.29f; bump = 1.4e-5f; bumpLen = 0.0007f; break;
                        case PolymerTan: b = new Vector3(0.36f, 0.26f, 0.15f); sm = 0.33f; bump = 8e-6f; bumpLen = 0.0005f; break;
                        case Rubber: b = new Vector3(0.018f, 0.018f, 0.019f); sm = 0.16f; bump = 1.6e-5f; bumpLen = 0.0007f; break;
                        case Window: b = new Vector3(0.11f, 0.075f, 0.040f); sm = 0.80f; bump = 0f; bumpLen = 0.001f; break;
                        case Follower: b = new Vector3(0.62f, 0.13f, 0.03f); sm = 0.50f; bump = 2e-6f; bumpLen = 0.0006f; break;
                        default: b = new Vector3(0.026f, 0.026f, 0.027f); sm = 0.23f; bump = 2.6e-5f; bumpLen = 0.0007f; break;   // glass-filled polymer, moulded matt and stippled
                    }
                    // wear polishes the moulded grain flat: shinier, hardly lighter; scratches are faint and a little pale
                    float polish = Sat(Mathf.Max(burnish, Mathf.Max(shine * 0.35f, halo * 0.6f)) + 0.35f * thinned - occ * 0.4f);
                    col = b * (1f + 0.08f * big + 0.05f * mid);
                    col *= 1f + 0.14f * polish + 0.30f * thinned + 0.22f * streak * polish + 0.06f * fine;
                    float scratch = Sat(family * 0.8f + deep + line * 0.25f + nick * 0.35f + hair * 0.3f);
                    col = Mix(col, col * 1.7f + new Vector3(0.018f, 0.018f, 0.017f), scratch * 0.65f);
                    if (c.finish == Polymer || c.finish == PolymerMag) col *= 1f + 0.35f * N.Smooth(0.55f, 0.85f, N.At(p, 0.00055f, tx, 81u));   // glass fibre
                    col = Mix(col, col * 0.93f, sweat);
                    oil *= 0.35f;   // skin oil does not stand in pools on moulded polymer
                    metal = 0f;
                    smooth = sm + 0.24f * polish + 0.09f * oil + 0.07f * sweat + 0.04f * big + 0.05f * patch - 0.10f * scratch - 0.09f * hair * (rh > 0.35f ? 1f : -0.7f) + 0.05f * streak * polish + 0.10f * cloud * Sat(polish + wr);
                    float pebble = N.At(p, bumpLen, tx, 82u) + 0.5f * N.At(p, bumpLen * 2.1f, tx, 83u);
                    height += bump * pebble * (1f - 0.85f * polish) - family * 5e-6f - deep * 2.5e-5f;
                    break;
                }
            }

            // finger marks: skin oil in ridges about half a millimetre apart, seen in the shine and hardly in the colour
            if (c.finish != Wood && reachable > 0.3f && c.sharp >= 0f)
            {
                N.Cells(p, 0.019f, 131u, out float pick, out Vector3 tip);
                if (pick < 0.16f + 0.40f * Mathf.Max(place, wr))
                {
                    Vector3 off = p - tip;
                    float d = off.magnitude / 0.0085f;
                    if (d < 1f)
                    {
                        float swirl = (off.magnitude + 0.0022f * N.At(p, 0.0055f, tx, 132u) + 0.25f * off.y) / 0.00055f;
                        float ridge = 0.5f + 0.5f * Mathf.Sin(swirl * 2f * Mathf.PI) * Sat(2.2f - 7f * tx / 0.00055f);
                        float mark = (1f - d * d) * reachable * N.Smooth(0.3f, 0.7f, N.Fbm01(p, 0.004f, 2, tx, 133u));
                        smooth += mark * (0.05f + 0.13f * ridge);
                        col *= 1f - 0.05f * mark * ridge;
                    }
                }
            }

            // pins, selector words and numbers stamped into the receiver
            float stamp = Stamp(c, out float paint);
            if (stamp > 0f)
            {
                height -= 7e-5f * stamp;
                if (paint > 0f) { float kept = stamp * paint * N.Smooth(-0.55f, -0.1f, N.At(p, 0.0016f, tx, 134u)); col = Mix(col, V(0.46f, 0.45f, 0.41f), kept); metal *= 1f - kept; }
                else { col = Mix(col, V(0.16f, 0.155f, 0.15f), stamp * 0.75f); smooth = Mix(smooth, 0.46f, stamp); metal = Mix(metal, 0.7f, stamp); }
            }

            // what lies on top of every finish
            col *= 1f - 0.12f * oil;
            smooth += 0.14f * oil * (1f - grime) + 0.06f * sweat;
            col = Mix(col, Soil * (0.8f + 0.4f * mid01), Sat(grime * 0.7f));
            float dusty = Sat(grime * 0.22f * N.Smooth(0.3f, 0.9f, c.n.y * 0.5f + 0.5f) + film + crease * crease * 0.22f * (0.4f + 0.6f * mid01) * Mathf.Min(1f, c.wear));
            col = Mix(col, Dust * (0.8f + 0.4f * mid01), dusty);
            smooth = Mix(smooth, 0.26f, Sat(grime * 0.8f + film * 1.5f));
            metal = Mix(metal, 0f, Sat(grime * 0.7f + film * 0.5f));
            height += grime * 5e-6f * (0.5f + fine);
            // carbon from the muzzle and the port: black near the source, a grey-tan breath at its fringe
            float sootRaw = c.soot * (0.55f + 0.45f * mid01 + 0.20f * cloud);
            float soot = N.Smooth(0.20f, 0.85f, sootRaw);
            float tan = N.Smooth(0.04f, 0.30f, sootRaw) * (1f - soot) * 0.30f;
            col = Mix(col, Bloom, tan); col = Mix(col, Soot, soot * 0.88f);
            smooth = Mix(smooth, 0.26f + 0.08f * streak, soot * 0.8f); metal = Mix(metal, 0.12f, soot * 0.7f);

            o.r = col.x; o.g = col.y; o.b = col.z;
            o.metal = Sat(metal); o.smooth = Mathf.Clamp(smooth, 0.05f, 0.86f);
            o.ao = Sat(1f - 0.72f * occ - 0.28f * crease);
            o.height = height;
        }
    }
}
#endif
