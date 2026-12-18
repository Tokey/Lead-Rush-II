#if UNITY_EDITOR
using UnityEngine;
using N = LR2.EditorTools.LR2SurfNoise;

namespace LR2.EditorTools
{
    /// <summary>
    /// B264: what a gun's surface looks like at one point. Input is the place on the gun and what the shape says about it
    /// (distance to a sharp edge, how closed-off, how exposed); output is colour, metal, smoothness, shadowing and height.
    /// A finish is a coat over a base (paint, bluing, phosphate or anodizing over metal) or a solid (polymer, wood, brass).
    /// Wear takes the coat off where a real gun loses it: on outward edges, on exposed flats, in nicks and scratches.
    /// </summary>
    internal static class LR2SurfLook
    {
        public const byte PaintSteel = 0, BluedSteel = 1, Phosphate = 2, Anodized = 3, BareSteel = 4, Polymer = 5, PolymerMag = 6, Wood = 7,
            Bakelite = 8, Brass = 9, Copper = 10, Nickel = 11, Spring = 12, Rubber = 13, Window = 14, Follower = 15, PolymerTan = 16,
            MarkWhite = 17, MarkRed = 18, MarkYellow = 19, Count = 20;

        internal struct In
        {
            public Vector3 p, n;          // place and outward direction, gun space
            public byte finish;
            public float edge, sharp;     // metres to the nearest outward sharp edge, and how sharp it is
            public float crease;          // metres to the nearest inward edge
            public float near, far;       // closed-off share, within 12 mm and within 90 mm
            public float soot;            // 0 to 1: muzzle and ejection port
            public float hand;            // 0 to 1: where hands hold the gun
            public float arc;             // 0 to 1: on the arc the selector lever scratches into the receiver
            public float magRub;          // 0 to 1: the top of the magazine, where it rubs in the well
            public float texel;           // metres per texel
            public float wear;            // overall, 1 = a used service gun
        }

        internal struct Out
        {
            public float r, g, b, metal, smooth, ao, height;
        }

        private struct Coat
        {
            public Vector3 col; public float metal, smooth, thick, grain, grainLen; public bool chips;
            public Vector3 baseCol; public float baseSmooth; public float amount, rust;
        }

        private static readonly Vector3 Steel = new Vector3(0.36f, 0.35f, 0.34f), Alu = new Vector3(0.62f, 0.625f, 0.63f);
        private static readonly Vector3 Dust = new Vector3(0.105f, 0.09f, 0.072f), Soil = new Vector3(0.020f, 0.017f, 0.013f), Rust = new Vector3(0.21f, 0.085f, 0.032f), Soot = new Vector3(0.012f, 0.012f, 0.013f);

        private static Coat CoatOf(byte finish)
        {
            switch (finish)
            {
                case BluedSteel:   // black oxide: thin, glossy, lets the metal show through as it thins
                    return new Coat { col = new Vector3(0.060f, 0.064f, 0.076f), metal = 0.90f, smooth = 0.54f, thick = 2e-6f, grain = 1.5e-6f, grainLen = 0.0005f, chips = false, baseCol = Steel, baseSmooth = 0.66f, amount = 1.0f, rust = 0.8f };
                case Phosphate:    // parkerizing: grey-black, matt, crystalline, soaks up oil
                    return new Coat { col = new Vector3(0.052f, 0.054f, 0.055f), metal = 0.55f, smooth = 0.30f, thick = 6e-6f, grain = 5e-6f, grainLen = 0.00035f, chips = false, baseCol = Steel, baseSmooth = 0.60f, amount = 0.9f, rust = 0.6f };
                case Anodized:     // hard anodizing on aluminium: satin, wears to bright silver at corners
                    return new Coat { col = new Vector3(0.030f, 0.031f, 0.034f), metal = 0.25f, smooth = 0.52f, thick = 4e-6f, grain = 1.2e-6f, grainLen = 0.0004f, chips = false, baseCol = Alu, baseSmooth = 0.62f, amount = 0.75f, rust = 0f };
                default:           // baked black paint on steel: semi-matt, chips with a sharp border
                    return new Coat { col = new Vector3(0.036f, 0.037f, 0.040f), metal = 0.30f, smooth = 0.49f, thick = 28e-6f, grain = 2.5e-6f, grainLen = 0.0006f, chips = true, baseCol = Steel, baseSmooth = 0.62f, amount = 1.0f, rust = 0.5f };
            }
        }

        private static float Sat(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        private static float Mix(float a, float b, float t) => a + (b - a) * t;
        private static Vector3 Mix(in Vector3 a, in Vector3 b, float t) => new Vector3(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t);
        private static readonly Vector3 Long = new Vector3(0f, 0f, 1f);

        /// <summary>
        /// The story of the edges around a point, before exposure and handling shift it: about -0.4 to 0.4, the higher the more
        /// worn; and the fast field that breaks a worn line up along its length, about -0.5 to 0.5.
        /// </summary>
        public static void Story(in Vector3 p, float tx, out float story, out float along)
        {
            story = 0.62f * N.Fbm(p, 0.012f, 2, tx, 71u) + 0.38f * N.Fbm(p, 0.040f, 2, tx, 72u);
            along = N.Fbm(p, 0.0050f, 2, tx, 73u);
        }

        public static void Compose(in In c, out Out o)
        {
            float tx = c.texel;
            Vector3 p = c.p;
            // shared fields
            float big = N.Fbm(p, 0.05f, 4, tx, 1u), mid = N.Fbm(p, 0.0065f, 3, tx, 2u), fine = N.At(p, 0.0008f, tx, 3u);
            float big01 = Sat(big * 0.5f + 0.5f), mid01 = Sat(mid * 0.5f + 0.5f);
            float open = Sat(1f - c.far * 2.4f);                 // 1 = sticks out, 0 = deep inside
            float occ = Sat(c.near * 2.6f);
            float crease = Sat(1f - c.crease / (0.0011f + tx));
            float exposed = open * open * (1f - occ);
            float hand = Mathf.Max(c.hand, c.finish == Polymer || c.finish == PolymerTan || c.finish == Rubber || c.finish == Wood ? 0.45f : c.finish == PolymerMag || c.finish == Bakelite ? 0.35f : 0f);
            float edgeNear = Sat(1f - c.edge / 0.0025f) * c.sharp;
            // No two edges wear alike. A slow field gives each stretch of edge its story: left alone, rubbed shiny, worn to a
            // hair line, or knocked about. A fast field breaks every line up along its length: dashes, thin places, gaps.
            Story(p, tx, out float story, out float alongRaw);
            story += 0.10f * (open - 0.6f) + 0.10f * hand - 0.18f * occ + 0.22f * (Mathf.Min(c.wear, 1.6f) - 1f);
            float rubbed = N.Smooth(-0.17f, -0.10f, story);     // any contact at all (about 3 edges in 4)
            float through = N.Smooth(-0.06f, 0.02f, story);     // worn through to the metal (about half)
            float rough = N.Smooth(0.13f, 0.22f, story);        // knocked about (about 1 in 5)
            float dash = N.Smooth(-0.24f, -0.02f, alongRaw + 0.30f * rough + 0.25f * N.At(p, 0.0013f, tx, 74u));
            float spot = N.Smooth(0.08f, 0.30f, alongRaw + 0.20f * N.At(p, 0.0013f, tx, 74u));
            // bites: on a knocked-about stretch the coat is gone in ragged patches that sit on the edge
            float bite = 0f;
            if (rough > 0.01f && c.sharp > 0f && c.edge < 0.0030f)
            {
                N.Cells(p, 0.0040f, 75u, out float rb, out Vector3 bat);
                float bChance = 0.60f * rough * Mathf.Min(1f, c.wear);
                if (rb < bChance)
                {
                    float r2 = rb / bChance;
                    float rad = Mathf.Max(0.00050f + 0.00120f * r2 * r2, 2.5f * tx);
                    Vector3 off = p - bat; off -= c.n * Vector3.Dot(c.n, off);   // the patch goes through the surface wherever its centre lies
                    float dist = off.magnitude / rad + 0.40f * N.At(p, 0.0009f, tx, 76u) + 0.25f * N.At(p, 0.0022f, tx, 77u);
                    bite = N.Smooth(1.0f, 0.80f, dist) * Sat(1.7f - c.edge / (rad * 0.6f));
                }
            }

            // nicks: small dents where things hit, most of them near outward edges of exposed parts
            float nick = 0f, nickH = 0f;
            {
                float d = N.Cells(p, 0.0065f, 21u, out float rnd, out Vector3 at);
                float chance = c.wear * (0.014f + 0.07f * exposed + 0.40f * edgeNear * open * (0.20f + 0.8f * through + 1.4f * rough));
                if (rnd < chance)
                {
                    float r2 = rnd / Mathf.Max(chance, 1e-5f);                     // 0..1 again
                    float rad = Mathf.Max(0.00028f + 0.0009f * r2 * r2, 1.6f * tx);
                    float dist = (p - at).magnitude / rad;
                    if (dist < 1.6f)
                    {
                        float depth = rad * 0.16f;
                        float bowl = dist < 1f ? (1f - dist * dist) * (1f - dist * dist) : 0f;
                        float rim = Mathf.Exp(-(dist - 1.12f) * (dist - 1.12f) / 0.03f);
                        nickH = -depth * bowl + depth * 0.22f * rim;
                        nick = N.Smooth(0.95f, 0.6f, dist);
                    }
                }
            }
            // scratches: long fine ones along the gun (cases, slings, racks), short ones any way
            float least = 2.2f * tx;
            float sLong = N.Scratch(p, c.n, Long, 0.021f, 0.00018f, least, c.wear * (0.08f + 0.22f * exposed), 0.45f, 31u, out float rndLong);
            float sShort = N.Scratch(p, c.n, Long, 0.0068f, 0.00022f, least, c.wear * (0.03f + 0.10f * exposed), 3f, 37u, out float rndShort);
            float hair = N.Scratch(p, c.n, Long, 0.011f, 0.00011f, least, c.wear * (0.35f + 0.5f * exposed), 0.9f, 41u, out _);
            sLong = Sat(sLong * 1.3f); sShort = Sat(sShort * 1.3f); hair = Sat(hair * 1.2f);
            // the magazine goes in and out of the well: scuffs along that way near its top
            if (c.magRub > 0f)
            {
                float up = N.Scratch(p, c.n, new Vector3(0f, 1f, 0.25f), 0.012f, 0.00030f, least, c.magRub * c.wear * 0.9f, 0.25f, 43u, out _);
                hair = Mathf.Max(hair, Sat(up * 1.3f));
            }
            float deep = Mathf.Max(rndLong > 0.86f ? sLong : 0f, rndShort > 0.80f ? sShort : 0f);
            // where this part of the gun has seen contact at all: long stretches stay clean
            float zone = N.Smooth(0.28f, 0.66f, big01 * 0.55f + N.Fbm01(p, 0.021f, 2, tx, 7u) * 0.45f + 0.30f * open - 0.12f + 0.25f * hand);
            float light = Mathf.Max(Mathf.Max(sLong, sShort), hair * 0.7f);

            // oil and handling film: patches that are smoother and a little darker
            Vector3 warp = p + new Vector3(N.At(p, 0.03f, tx, 51u), N.At(p, 0.03f, tx, 52u), N.At(p, 0.03f, tx, 53u)) * 0.012f;
            float oil = N.Smooth(0.42f, 0.72f, N.Fbm01(warp, 0.035f, 3, tx, 5u)) * (0.35f + 0.65f * exposed);
            // dirt in the hollows and creases
            float grime = Sat((occ - 0.16f) * 1.7f + crease * 0.55f) * (0.5f + 0.5f * mid01) * Mathf.Min(1f, 0.4f + c.wear);
            // a thin dust film on what faces up
            float film = N.Smooth(0.45f, 0.95f, c.n.y) * 0.24f * N.Fbm01(p, 0.02f, 2, tx, 6u) * (1f - oil);

            Vector3 col; float metal, smooth, height = nickH;
            switch (c.finish)
            {
                case PaintSteel: case BluedSteel: case Phosphate: case Anodized:
                {
                    Coat k = CoatOf(c.finish);
                    float amount = k.amount * c.wear;
                    // how far the wear reaches in from an edge: a hair's width on most edges, wider where the gun is handled.
                    // Thinner than a texel it fades instead of widening.
                    float reach = (0.00008f + 0.00024f * through * zone * amount + 0.00050f * rough * zone * amount * Sat(0.55f + 1.3f * alongRaw))
                        * (0.45f + 1.1f * mid01) * (0.5f + 0.8f * c.sharp) * (1f + 0.7f * rough * N.At(p, 0.0011f, tx, 78u));
                    float thin = Mathf.Min(1f, reach / (0.8f * tx));
                    float line = Sat(1f - c.edge / Mathf.Max(reach, 0.8f * tx)) * thin * N.Smooth(0.2f, 0.55f, zone + fine * 0.2f);
                    // a worn edge shows metal in dashes; an edge that is only rubbed shows it in a few faint spots
                    float e = c.sharp > 0f ? line * Mathf.Max(through * (0.25f + 0.75f * dash), 0.65f * rubbed * spot) : 0f;
                    float rub = exposed * N.Smooth(0.62f, 0.88f, big01 * 0.6f + mid01 * 0.4f + 0.25f * hand) * zone * amount;
                    // the selector lever drags its tip over the receiver every time it is moved
                    rub = Mathf.Max(rub, c.arc * (0.45f + 0.75f * mid01) * amount);
                    float field = Mathf.Max(e, rub * 0.8f) + fine * 0.08f * zone + (mid01 - 0.5f) * 0.10f * zone - occ * 0.5f;
                    float w = k.chips ? N.Smooth(0.44f, 0.52f, field) : N.Smooth(0.30f, 1.05f, field);
                    if (k.chips) w = Mathf.Max(w, nick); else w = Mathf.Max(w, nick * 0.8f);
                    w = Mathf.Max(w, bite * (k.chips ? 1f : 0.85f) * Sat(amount));
                    w = Mathf.Max(w, deep * 0.9f);
                    // the lever's track is the one mark every used AK has: bare and bright whatever the coat is
                    w = Mathf.Max(w, c.arc * (0.30f + 0.55f * mid01));
                    // the coat
                    Vector3 coat = k.col * (1f + 0.12f * big + 0.06f * mid);
                    float burnish = Sat(1f - c.edge / 0.0022f) * c.sharp * zone * rubbed * (0.35f + 0.65f * Sat(0.5f + 1.2f * alongRaw));   // a coat rubbed shiny before it wears through
                    float cSmooth = k.smooth + 0.08f * big + 0.04f * fine + 0.27f * oil + 0.09f * light + 0.12f * hand * exposed + 0.12f * zone * exposed + 0.20f * burnish;
                    coat *= 1f - 0.14f * oil;
                    // around worn edges the coat is thin and rubbed: a shade lighter, a little brown-grey
                    float halo = Sat(1f - c.edge / 0.0032f) * c.sharp * zone * (0.5f + 0.5f * mid01) * (1f - occ) * Mathf.Max(through, 0.45f * rubbed);
                    coat = Mix(coat, new Vector3(coat.x * 1.3f + 0.022f, coat.y * 1.3f + 0.019f, coat.z * 1.3f + 0.016f), halo * 0.8f);
                    cSmooth += 0.06f * halo;
                    coat = Mix(coat, coat * 1.5f + new Vector3(0.006f, 0.006f, 0.006f), light * 0.35f);   // scuffs read a little lighter
                    float cMetal = k.metal;
                    // the metal under it: brighter where rubbed, greyer where it has had time to dull
                    Vector3 bare = k.baseCol * (0.72f + 0.30f * mid01 * zone - 0.10f * (1f - open));
                    float bSmooth = k.baseSmooth + 0.14f * mid01 - 0.10f * hair + 0.05f * fine;
                    col = Mix(coat, bare, w); metal = Mix(cMetal, 1f, w); smooth = Mix(cSmooth, bSmooth, w);
                    // between coat and bare metal: undercoat on paint, thinned brown-grey film on the others
                    float band = N.Smooth(0.02f, 0.45f, w) * (1f - N.Smooth(0.5f, 0.98f, w));
                    if (k.chips) { col = Mix(col, new Vector3(0.085f, 0.08f, 0.075f), band * 0.85f); metal = Mix(metal, 0.45f, band); smooth = Mix(smooth, 0.34f, band); }
                    else if (c.finish != Anodized) col = Mix(col, new Vector3(col.x * 1.05f + 0.02f, col.y * 0.92f + 0.012f, col.z * 0.80f + 0.006f), band * 0.6f);   // plum-brown where bluing thins
                    // rust: specks and blooms on bare steel that is not rubbed clean, and pinpricks through the coat in hollows
                    if (k.rust > 0f)
                    {
                        float rf = N.Fbm01(p, 0.0042f, 3, tx, 9u);
                        float r = N.Smooth(0.60f, 0.76f, rf + 0.28f * occ - 0.25f * exposed) * Sat(w * 1.4f) * k.rust * Mathf.Min(1f, c.wear);
                        r = Mathf.Max(r, N.Smooth(0.80f, 0.90f, N.Fbm01(p, 0.0026f, 2, tx, 10u) + 0.1f * occ) * occ * 0.55f * k.rust * Mathf.Min(1f, c.wear));
                        col = Mix(col, Rust * (0.7f + 0.6f * mid01), r); metal *= 1f - r; smooth = Mix(smooth, 0.20f, r);
                        height += r * 6e-6f * (0.5f + fine);
                    }
                    height += (1f - w) * (k.thick + k.grain * N.At(p, k.grainLen, tx, 12u) + k.grain * 0.6f * N.At(p, k.grainLen * 2.3f, tx, 13u));
                    height += w * 1.2e-6f * N.At(new Vector3(p.x * 6f, p.y * 6f, p.z * 0.5f), 0.0012f, tx, 14u);   // drawn-out polish marks on bare metal
                    height -= light * 7e-6f + deep * 2.2e-5f;
                    break;
                }
                case BareSteel: case Spring: case Brass: case Copper: case Nickel:
                {
                    Vector3 b = c.finish == Brass ? new Vector3(0.86f, 0.66f, 0.30f) : c.finish == Copper ? new Vector3(0.80f, 0.45f, 0.30f)
                        : c.finish == Nickel ? new Vector3(0.66f, 0.61f, 0.54f) : c.finish == Spring ? new Vector3(0.20f, 0.20f, 0.21f) : new Vector3(0.36f, 0.355f, 0.35f);
                    // tarnish in the hollows, polish where it rubs
                    float tarnish = Sat(0.25f + 0.5f * occ + 0.35f * (1f - big01) - 0.4f * exposed);
                    float polish = Sat(edgeNear * 0.8f + exposed * N.Smooth(0.45f, 0.8f, big01) * 0.7f) * Mathf.Min(1f, c.wear);
                    col = b * (0.78f + 0.2f * mid01);
                    col = Mix(col, new Vector3(col.x * 0.50f, col.y * 0.44f, col.z * 0.38f), tarnish * (c.finish == BareSteel || c.finish == Spring ? 0.5f : 0.75f));
                    col = Mix(col, b * 1.18f, polish * 0.6f);
                    metal = 1f;
                    smooth = (c.finish == Spring ? 0.55f : 0.60f) + 0.16f * polish - 0.16f * tarnish + 0.06f * mid + 0.10f * oil - 0.08f * hair;
                    // machining: fine lines around the long axis
                    height += 1.6e-6f * N.At(new Vector3(p.x * 0.6f, p.y * 0.6f, p.z * 7f), 0.0016f, tx, 15u) * (1f - polish * 0.6f);
                    height -= light * 5e-6f + deep * 1.4e-5f;
                    if (c.finish == BareSteel)
                    {
                        float r = N.Smooth(0.66f, 0.8f, N.Fbm01(p, 0.004f, 3, tx, 9u) + 0.3f * occ - 0.3f * exposed) * 0.6f * Mathf.Min(1f, c.wear);
                        col = Mix(col, Rust * (0.7f + 0.6f * mid01), r); metal *= 1f - r; smooth = Mix(smooth, 0.2f, r);
                    }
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
                    // lacquer wears off on edges and where hands hold: raw wood is paler, greyer, matt
                    float reach = 0.0030f * c.wear * (0.3f + 1.4f * open) * (0.3f + 1.4f * mid01) + tx;
                    reach = reach * (0.20f + 0.75f * through + 0.9f * rough * Sat(0.55f + 1.3f * alongRaw)) + tx * 0.5f;
                    float e = c.sharp > 0f ? Sat(1f - c.edge / reach) * Mathf.Max(through * (0.3f + 0.7f * dash), 0.5f * rubbed * spot) : 0f;
                    e = Mathf.Max(e, bite);
                    float rub = exposed * N.Smooth(0.42f, 0.8f, big01 * 0.7f + mid01 * 0.3f + 0.3f * hand) * c.wear;
                    float w = N.Smooth(0.25f, 0.8f, Mathf.Max(e, rub) + fine * 0.1f - occ * 0.4f);
                    w = Mathf.Max(w, Mathf.Max(nick, N.Smooth(0.2f, 0.7f, deep)));
                    Vector3 raw = new Vector3(col.x * 0.9f + 0.10f, col.y * 1.1f + 0.075f, col.z * 1.2f + 0.05f);
                    col = Mix(col, raw, w * 0.8f);
                    col = Mix(col, col * 0.45f, nick * 0.6f);            // a dent bruises the wood dark
                    metal = 0f;
                    smooth = Mix(0.74f + 0.05f * big + 0.08f * oil, 0.30f + 0.08f * mid, w) - 0.12f * light;
                    height += (1f - w) * 2.0e-5f + w * (pore * -1.6e-5f + fibre * 5e-6f) - light * 1.0e-5f - deep * 3e-5f;
                    height += (1f - w) * 1.5e-6f * N.At(p, 0.0012f, tx, 65u);
                    height += nickH * 0.8f;   // wood dents deeper than metal
                    break;
                }
                case Bakelite:
                {
                    // phenolic resin with filler: clouds of orange-brown and dark red-brown, glossy when new
                    Vector3 q = p + new Vector3(N.At(p, 0.012f, tx, 71u), N.At(p, 0.012f, tx, 72u), N.At(p, 0.012f, tx, 73u)) * 0.008f;
                    float cloud = N.Fbm01(q, 0.014f, 4, tx, 74u);
                    float fleck = N.Smooth(0.72f, 0.9f, N.At(p, 0.0012f, tx, 75u) * 0.5f + 0.5f);
                    col = Mix(new Vector3(0.20f, 0.050f, 0.016f), new Vector3(0.105f, 0.027f, 0.011f), 0.25f + 0.5f * cloud);
                    col = Mix(col, new Vector3(0.26f, 0.09f, 0.03f), fleck * 0.16f);
                    float scuff = Sat(Mathf.Max(edgeNear, exposed * N.Smooth(0.5f, 0.8f, big01)) * c.wear + light * 0.6f);
                    col = Mix(col, new Vector3(col.x * 1.25f + 0.03f, col.y * 1.3f + 0.02f, col.z * 1.4f + 0.012f), scuff * 0.5f);
                    metal = 0f;
                    smooth = Mix(0.72f + 0.08f * oil, 0.40f, scuff) + 0.04f * big;
                    height += -light * 8e-6f - deep * 2.5e-5f + 1.2e-6f * fine;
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
                        case PolymerMag: b = new Vector3(0.030f, 0.028f, 0.026f); sm = 0.44f; bump = 4e-6f; bumpLen = 0.0006f; break;
                        case PolymerTan: b = new Vector3(0.36f, 0.26f, 0.15f); sm = 0.36f; bump = 9e-6f; bumpLen = 0.0005f; break;
                        case Rubber: b = new Vector3(0.018f, 0.018f, 0.019f); sm = 0.22f; bump = 6e-6f; bumpLen = 0.0007f; break;
                        case Window: b = new Vector3(0.11f, 0.075f, 0.040f); sm = 0.80f; bump = 0f; bumpLen = 0.001f; break;
                        case Follower: b = new Vector3(0.62f, 0.13f, 0.03f); sm = 0.50f; bump = 2e-6f; bumpLen = 0.0006f; break;
                        default: b = new Vector3(0.026f, 0.027f, 0.029f); sm = 0.36f; bump = 9e-6f; bumpLen = 0.00048f; break;   // glass-filled polymer, moulded matt
                    }
                    // wear polishes the moulded texture flat: shinier and a touch lighter; scuffs and scratches turn pale
                    float polish = Sat(edgeNear * 0.8f * zone + exposed * N.Smooth(0.5f, 0.85f, big01 * 0.7f + mid01 * 0.3f + 0.35f * hand) * 0.9f) * Mathf.Min(1.2f, c.wear);
                    polish = Sat(polish - occ * 0.5f);
                    col = b * (1f + 0.10f * big + 0.05f * mid);
                    col = Mix(col, col * 1.15f, polish * 0.5f);
                    float pale = Sat(light * 0.75f + nick * 0.8f + deep);
                    col = Mix(col, col * 1.8f + new Vector3(0.02f, 0.02f, 0.02f), pale * 0.45f);
                    // glass fibre: tiny pale flecks
                    if (c.finish == Polymer || c.finish == PolymerMag) col += new Vector3(0.03f, 0.03f, 0.03f) * N.Smooth(0.78f, 0.95f, N.At(p, 0.00055f, tx, 81u) * 0.5f + 0.5f);
                    metal = 0f;
                    smooth = sm + 0.26f * polish + 0.10f * oil + 0.04f * big - 0.10f * pale;
                    float pebble = N.At(p, bumpLen, tx, 82u) + 0.5f * N.At(p, bumpLen * 2.1f, tx, 83u);
                    height += bump * pebble * (1f - 0.8f * polish) - light * 9e-6f - deep * 3e-5f;
                    break;
                }
            }

            // what lies on top of every finish
            col = Mix(col, Soil * (0.8f + 0.4f * mid01), Sat(grime * 0.7f));
            float dusty = Sat(grime * 0.22f * N.Smooth(0.3f, 0.9f, c.n.y * 0.5f + 0.5f) + film + crease * crease * 0.6f * (0.4f + 0.6f * mid01) * Mathf.Min(1f, c.wear));
            col = Mix(col, Dust * (0.8f + 0.4f * mid01), dusty);
            smooth = Mix(smooth, 0.26f, Sat(grime * 0.8f + film * 1.5f));
            metal = Mix(metal, 0f, Sat(grime * 0.7f + film * 0.5f));
            height += grime * 5e-6f * (0.5f + fine);
            float soot = c.soot * (0.55f + 0.45f * mid01);
            soot = N.Smooth(0.05f, 0.75f, soot);
            col = Mix(col, Soot, soot * 0.92f); smooth = Mix(smooth, 0.24f, soot * 0.85f); metal = Mix(metal, 0.1f, soot * 0.7f);

            o.r = col.x; o.g = col.y; o.b = col.z;
            o.metal = Sat(metal); o.smooth = Mathf.Clamp(smooth, 0.05f, 0.95f);
            o.ao = Sat(1f - 0.72f * occ - 0.28f * crease);
            o.height = height;
        }
    }
}
#endif
