using UnityEngine;

namespace LR2.World
{
    /// <summary>B420: the water tower as it would stand: riveted plate, angle and channel steelwork with bolted gussets, a grating
    /// gallery, caged ladders, overflow and gauge; holed, burnt on one side and streaked with rust. Same bodies, same order of parts
    /// and the same colliders as before (LR2BigFall.Sites.cs).</summary>
    internal sealed partial class LR2BigFall
    {
        private const int Skin = 6, Steel = 7, Innards = 8, Bare = 9;

        private LR2BigDetail.Vessel _tank;

        private static void TowerCoat(LR2BigFall f)
        {
            if (!LR2BigDetail.On) return;
            const float pier = (float)LR2LevoPlans.PierHigh, leg = (float)LR2LevoPlans.LegHigh, r = (float)LR2LevoPlans.TankR, high = (float)LR2LevoPlans.TankHigh;
            const float low = pier + leg + 0.25f;
            var by = LR2BigDetail.OwnerOn(f.gameObject);
            var tank = f._tank = new LR2BigDetail.Vessel
            {
                foot = new Vector3(0f, low, 0f), r = r, high = high, roof = 0.95f, seed = 7,
                holeAt = 1.12f, holeY = 1.4f, holeR = 0.45f, burntAt = -0.45f, numberAt = 0.3f, numberY = 2.3f, number = "07",
                limeAt = -0.12f, gaugeAt = 0.02f, paint = new Color(0.34f, 0.5f, 0.47f), rusted = 0.2f, bullets = 34,
            };
            var rust = LR2BigDetail.Rust();
            var skin = tank.NewSheet(2048);
            var steel = new LR2BigDetail.Sheet(1024, 1024, 2f, 2f);
            var bare = new LR2BigDetail.Sheet(512, 512, 1f, 1f);
            var inner = new LR2BigDetail.Sheet(256, 256, 2f, 2f);
            var old = f._mats;
            var mats = new Material[Parts];
            for (int i = 0; i < Parts; i++) mats[i] = old[Mathf.Min(i, old.Length - 1)];
            mats[Skin] = LR2BigDetail.Painted(by, "tank plate", skin, Vector2.one, new Color(0.22f, 0.27f, 0.26f), () => tank.Paint(skin, rust));
            mats[Steel] = LR2BigDetail.Painted(by, "tower steel", steel, new Vector2(2f, 2f), new Color(0.1f, 0.08f, 0.07f), () => LR2BigDetail.SteelTile(steel, rust, new Color(0.19f, 0.22f, 0.21f), 0.36f, 21));
            mats[Bare] = LR2BigDetail.Painted(by, "torn steel", bare, Vector2.one, new Color(0.2f, 0.12f, 0.08f), () => LR2BigDetail.SteelTile(bare, rust, new Color(0.3f, 0.27f, 0.25f), 0.8f, 33));
            mats[Innards] = LR2BigDetail.Painted(by, "tank inside", inner, new Vector2(2f, 2f), new Color(0.03f, 0.02f, 0.02f), () => { LR2BigDetail.SteelTile(inner, rust, new Color(0.04f, 0.035f, 0.03f), 0.3f, 44); System.Array.Clear(inner.smooth, 0, inner.smooth.Length); System.Array.Clear(inner.metal, 0, inner.metal.Length); });
            if (mats[Skin] == null || mats[Steel] == null) { mats[Skin] = old[White]; mats[Steel] = old[Dark]; mats[Bare] = old[Dark]; mats[Innards] = old[Dark]; }
            f._mats = mats;
        }

        private static void TowerBuilt(LR2BigFall f)
        {
            const float pier = (float)LR2LevoPlans.PierHigh, leg = (float)LR2LevoPlans.LegHigh, w = (float)LR2LevoPlans.LegOut, r = (float)LR2LevoPlans.TankR, high = (float)LR2LevoPlans.TankHigh;
            const float ring = pier + leg, low = ring + 0.25f, deck = ring + 0.12f;
            Vector3 V(float x, float y, float z = 0f) => new Vector3(x, y, z);
            Vector3 At(float a, float radius, float y) => new Vector3(Mathf.Cos(a) * radius, y, Mathf.Sin(a) * radius);

            var tank = f._tank;

            // ---------------------------------------------------------------- what stays: the piers
            var s = New();
            for (int i = -1; i <= 1; i += 2)
            {
                s.Box(Stone, V(-w, pier * 0.5f, i * w), V(0.8f, pier, 0.8f));
                s.Box(Stone, V(-w, 0.06f, i * w), V(0.98f, 0.12f, 0.98f));
                s.Box(Stone, V(w, 0.12f, i * w), V(0.86f, 0.24f, 0.86f));
                s.Box(Steel, V(-w, pier + 0.012f, i * w), V(0.44f, 0.024f, 0.44f));
                for (int a = -1; a <= 1; a += 2)
                    for (int b = -1; b <= 1; b += 2)
                    {
                        s.Rod(Steel, V(-w + a * 0.16f, pier, i * w + b * 0.16f), V(-w + a * 0.16f, pier + 0.09f, i * w + b * 0.16f), 0.018f);
                        s.Stud(Steel, V(-w + a * 0.16f, pier + 0.02f, i * w + b * 0.16f), Vector3.up, 0.035f, 0.03f, 6);
                        // the bars the burst feet left standing
                        Vector3 root = V(w + a * 0.3f, 0.2f, i * w + b * 0.3f), mid = root + V(a * 0.04f, 0.16f + 0.05f * b, b * 0.03f);
                        s.Rod(Bare, root, mid, 0.012f, 5);
                        s.Rod(Bare, mid, mid + V(0.12f + 0.06f * a, 0.05f * b, b * 0.07f), 0.012f, 5);
                    }
                // broken concrete lying round them
                for (int k = 0; k < 9; k++)
                {
                    float g = k * 2.3f + i, d = 0.45f + 0.09f * (k % 5);
                    float size = 0.06f + 0.035f * (k * 7 % 4);
                    s.Box(Stone, V(w + Mathf.Cos(g) * d, size * 0.3f, i * w + Mathf.Sin(g) * d), V(size * 1.6f, size * 0.7f, size), Quaternion.Euler(k * 23f, k * 71f, k * 13f));
                }
            }
            // the stump of the pipe, with its flange
            s.Rod(Steel, V(0f, 0f), V(0f, 1.1f), 0.11f, 16);
            void Flange(float y)
            {
                s.Tube(Steel, V(0f, y - 0.025f), V(0f, 0.05f), 0.19f, 0.19f, 20, 1, true);
                for (int k = 0; k < 8; k++) { s.Stud(Steel, At(k * Mathf.PI / 4f, 0.15f, y + 0.025f), Vector3.up, 0.022f, 0.028f, 6); s.Stud(Steel, At(k * Mathf.PI / 4f, 0.15f, y - 0.025f), Vector3.down, 0.022f, 0.02f, 6); }
            }
            Flange(0.12f);
            Flange(1.04f);
            f.Stay(s);

            // ---------------------------------------------------------------- the frame and the gallery
            s = New();
            float Spread(float t) => Mathf.Lerp(w, w * 0.86f, t);
            Vector3 Leg(int sx, int sz, float t) => V(sx * Spread(t), pier + leg * t, sz * Spread(t));
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 foot = Leg(sx, sz, 0f) - V(0f, sx > 0 ? 0.26f : 0f), top = Leg(sx, sz, 1f);
                    s.Angle(Steel, foot + V(sx * 0.1f, 0f, sz * 0.1f), top + V(sx * 0.1f, 0f, sz * 0.1f), V(-sx, 0f, 0f), V(0f, 0f, -sz), 0.21f, 0.024f);
                    s.Box(Steel, foot + V(0f, 0.015f), V(0.34f, 0.03f, 0.34f));
                    if (sx > 0) s.Box(Stone, V(w, pier - 0.13f, sz * w), V(0.62f, 0.26f, 0.62f), Quaternion.Euler(0f, 9f * sz, 0f));
                    // splice plates, a third and two thirds up
                    for (int k = 1; k <= 2; k++)
                    {
                        Vector3 p = Leg(sx, sz, k / 3f - 0.16f);
                        s.Gusset(Steel, p + V(sx * 0.115f, 0f, sz * 0.015f), V(0f, 0f, 1f), Vector3.up, 0.17f, 0.52f);
                        s.Gusset(Steel, p + V(sx * 0.015f, 0f, sz * 0.115f), V(1f, 0f, 0f), Vector3.up, 0.17f, 0.52f);
                    }
                }
            for (int k = 0; k <= 3; k++)
            {
                float t = k / 3f, t1 = (k + 1) / 3f;
                for (int face = 0; face < 4; face++)
                {
                    int ax = face == 0 ? 1 : face == 2 ? -1 : 0, az = face == 1 ? 1 : face == 3 ? -1 : 0;
                    Vector3 n = V(ax, 0f, az), along = V(-az, 0f, ax);
                    Vector3 Corner(float share, int side) => n * Spread(share) + along * (side * Spread(share)) + Vector3.up * (pier + leg * share);
                    Vector3 L = Corner(t, -1), R = Corner(t, 1);
                    if (k > 0)
                    {
                        if (k == 2 && face == 3)
                        {
                            // one strut is struck and kinked
                            Vector3 mid = Vector3.Lerp(L, R, 0.58f) + V(0f, -0.34f, 0f) + n * 0.12f;
                            s.Channel(Steel, L, mid, Vector3.up, n, 0.13f, 0.06f, 0.012f);
                            s.Channel(Steel, mid, R, Vector3.up, n, 0.13f, 0.06f, 0.012f);
                        }
                        else s.Channel(Steel, L, R, Vector3.up, n, 0.13f, 0.06f, 0.012f);
                    }
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector3 c = Corner(t, side) - along * (side * 0.17f) + n * 0.11f + Vector3.up * (k == 0 ? 0.26f : 0f);
                        s.Gusset(Steel, c, along, Vector3.up, 0.34f, k == 0 || k == 3 ? 0.36f : 0.5f);
                    }
                    if (k == 3) continue;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector3 a = Corner(t, side) - along * (side * 0.22f) + Vector3.up * 0.14f + n * (0.1f + 0.022f * side);
                        Vector3 b = Corner(t1, -side) + along * (side * 0.22f) - Vector3.up * 0.14f + n * (0.1f + 0.022f * side);
                        bool broken = face == 0 && k == 1 && side == 1 || face == 1 && k == 0 && side == -1;
                        if (broken)
                        {
                            Vector3 end = Vector3.Lerp(a, b, 0.42f);
                            s.Rod(Steel, a, end + V(0f, -0.1f), 0.024f);
                            s.Rod(Steel, b, b + (Vector3.down + n * 0.12f).normalized * (Vector3.Distance(a, b) * 0.4f), 0.024f);
                            continue;
                        }
                        s.Rod(Steel, a, b, 0.024f);
                        // turnbuckle: the sleeve and its two lock nuts
                        Vector3 d = (b - a).normalized, m = Vector3.Lerp(a, b, side > 0 ? 0.3f : 0.34f);
                        s.Rod(Steel, m - d * 0.17f, m + d * 0.17f, 0.052f, 6);
                        s.Rod(Steel, m - d * 0.23f, m - d * 0.18f, 0.044f, 6);
                        s.Rod(Steel, m + d * 0.18f, m + d * 0.23f, 0.044f, 6);
                    }
                }
            }
            // the riser pipe in the middle
            s.Rod(Steel, V(0f, 1.1f), V(0f, leg - 0.6f), 0.11f, 16);
            foreach (float y in new[] { 1.18f, 3.6f, 6.1f, 8.6f }) Flange(y);
            foreach (float y in new[] { pier + leg / 3f, pier + leg * 2f / 3f })
                for (int k = -1; k <= 1; k += 2) s.Flat(Steel, V(k * Spread((y - pier) / leg), y, k * Spread((y - pier) / leg)), V(0f, y), Vector3.up, 0.05f, 0.012f);
            // ring girder and the beams that carry the tank
            for (int i = 0; i < 10; i++)
            {
                float a = (i + 0.5f) * Mathf.PI / 5f;
                Vector3 across = At(a + Mathf.PI * 0.5f, 1f, 0f);
                for (int e = -1; e <= 0; e++) s.Flat(Steel, At(a, 0.2f, ring + (e < 0 ? -0.09f : 0.09f)), At(a, r + 0.6f, ring + (e < 0 ? -0.09f : 0.09f)), across, 0.13f, 0.016f);
                s.Flat(Steel, At(a, 0.2f, ring), At(a, r + 0.6f, ring), Vector3.up, 0.18f, 0.012f);
                s.Rod(Steel, At(a, r + 0.42f, ring - 0.08f), At(a, Spread(1f) * 1.02f, ring - 1.05f), 0.032f);
            }
            for (int face = 0; face < 4; face++)
            {
                Quaternion q = Quaternion.Euler(0f, face * 90f, 0f);
                s.Channel(Steel, q * V(Spread(1f), ring - 0.08f, -Spread(1f) - 0.1f), q * V(Spread(1f), ring - 0.08f, Spread(1f) + 0.1f), Vector3.up, q * Vector3.right, 0.22f, 0.08f, 0.016f);
            }
            // grating: bearing bars out from the middle, rings across them
            const int Bars = 168;
            for (int i = 0; i < Bars; i++)
            {
                float a = i * Mathf.PI * 2f / Bars;
                if (i >= 33 && i <= 36) continue;      // a piece is shot out
                s.Flat(Steel, At(a, r - 0.25f, deck), At(a, r + 0.62f, deck), Vector3.up, 0.05f, 0.011f);
            }
            for (int ringNo = 0; ringNo < 6; ringNo++)
            {
                float rr = r - 0.2f + ringNo * 0.162f;
                for (int i = 0; i < 56; i++) s.Flat(Steel, At(i * Mathf.PI / 28f, rr, deck + 0.02f), At((i + 1) * Mathf.PI / 28f, rr, deck + 0.02f), Vector3.up, 0.02f, 0.012f);
            }
            // toe board, posts and rails
            const int Posts = 20;
            for (int i = 0; i < Posts; i++)
            {
                float a0 = i * Mathf.PI * 2f / Posts, a1 = (i + 1) * Mathf.PI * 2f / Posts, am = (a0 + a1) * 0.5f, out_ = r + 0.6f;
                for (int h = 0; h < 2; h++)
                {
                    float b0 = h == 0 ? a0 : am, b1 = h == 0 ? am : a1;
                    s.Flat(Steel, At(b0, out_ + 0.035f, deck + 0.07f), At(b1, out_ + 0.035f, deck + 0.07f), Vector3.up, 0.12f, 0.008f);
                }
                bool down = i == 3;      // the rail is torn by the hole
                Vector3 p = At(a0, out_, deck), lean = i == 4 ? At(a0, 0.2f, -0.06f) : Vector3.zero;
                s.Angle(Steel, p, p + Vector3.up * 1.05f + lean, -At(a0, 1f, 0f), At(a0 + 1.5708f, 1f, 0f), 0.055f, 0.008f);
                for (int rail = 0; rail < 2; rail++)
                {
                    float y = deck + (rail == 0 ? 1.05f : 0.55f);
                    Vector3 p0 = At(a0, out_, y) + lean * ((y - deck) / 1.05f), p1 = At(a1, out_, y) + (i == 3 ? At(a1, 0.2f, -0.06f) * ((y - deck) / 1.05f) : Vector3.zero), pm = At(am, out_, y);
                    if (down) { s.Rod(Steel, p0, pm + V(0f, -0.3f - 0.3f * rail) + At(am, 0.22f, 0f), rail == 0 ? 0.024f : 0.017f); continue; }
                    s.Rod(Steel, p0, pm, rail == 0 ? 0.024f : 0.017f);
                    s.Rod(Steel, pm, p1, rail == 0 ? 0.024f : 0.017f);
                }
            }
            // the ladder up the frame, caged, from above a man's head
            CagedLadder(s, Steel, V(0f, 2.3f, w + 0.14f), V(0f, ring + 1.15f, w * 0.86f + 0.14f), Vector3.forward, 3.4f, -1f);
            for (int k = 1; k <= 3; k++) s.Flat(Steel, V(-0.3f, pier + leg * k / 3f, Spread(k / 3f)), V(-0.3f, pier + leg * k / 3f, Spread(k / 3f) + 0.14f), Vector3.up, 0.06f, 0.012f);
            // the overflow: from the tank down past the gallery to a leg, open a man's height up
            {
                float a = -0.14f;
                Vector3 o0 = At(a, r + 0.02f, low + high - 0.25f), o1 = At(a, r + 0.72f, low + high - 0.3f), o2 = At(a, r + 0.72f, ring - 0.3f);
                Vector3 o3 = Leg(1, -1, 0.93f) + V(0.2f, 0f, 0f), o4 = Leg(1, -1, 0.14f) + V(0.2f, 0f, 0f);
                s.Rod(Steel, o0, o1, 0.075f, 10); s.Rod(Steel, o1, o2, 0.075f, 10); s.Rod(Steel, o2, o3, 0.075f, 10); s.Rod(Steel, o3, o4, 0.075f, 10);
                s.Rod(Bare, o4, o4 + V(0.12f, -0.1f), 0.085f, 10);
                foreach (var p in new[] { o0, o1, o2, o3, Vector3.Lerp(o3, o4, 0.5f) }) s.Rod(Steel, p + V(0f, -0.04f), p + V(0f, 0.04f), 0.11f, 12);
            }
            f.Part(s);

            // ---------------------------------------------------------------- the tank
            s = New();
            tank.Build(s, Skin, Innards, Bare);
            // the eave angle and the bottom ring
            const int Round = 72;
            for (int i = 0; i < Round; i++)
            {
                float a = i * Mathf.PI * 2f / Round, b = (i + 1) * Mathf.PI * 2f / Round;
                s.Flat(Skin, At(a, r + 0.04f, low + 0.03f), At(b, r + 0.04f, low + 0.03f), Vector3.up, 0.09f, 0.04f);
                s.Flat(Skin, At(a, r + 0.035f, low + high - 0.02f), At(b, r + 0.035f, low + high - 0.02f), Vector3.up, 0.07f, 0.03f);
            }
            // roof hatch with hinges and hasp, a vent, the rod the lightning finds
            {
                float a = 0.55f, t = 0.45f, roofTop = low + high;
                Vector3 p = At(a, Mathf.Lerp(r + 0.09f, 0.12f, t), roofTop + 0.95f * t);
                Quaternion q = Quaternion.LookRotation(At(a, 1f, 0f), Vector3.up) * Quaternion.Euler(24f, 0f, 0f);
                s.Box(Skin, p + Vector3.up * 0.07f, V(0.62f, 0.14f, 0.62f), q);
                s.Box(Steel, p + Vector3.up * 0.16f + q * V(0f, 0.02f, -0.06f), V(0.66f, 0.04f, 0.66f), q * Quaternion.Euler(-14f, 0f, 0f));
                for (int k = -1; k <= 1; k += 2) s.Rod(Steel, p + q * V(k * 0.2f - 0.07f, 0.16f, -0.36f), p + q * V(k * 0.2f + 0.07f, 0.16f, -0.36f), 0.028f);
                Vector3 vent = At(3.9f, 0.4f, roofTop + 0.86f);
                s.Rod(Steel, vent - Vector3.up * 0.12f, vent + Vector3.up * 0.24f, 0.11f, 12);
                s.Tube(Steel, vent + Vector3.up * 0.25f, Vector3.up * 0.11f, 0.26f, 0.05f, 16, 1, true);
                s.Rod(Steel, V(0f, roofTop + 0.9f), V(0f, roofTop + 1.12f), 0.14f, 12);
                s.Rod(Steel, V(0f, roofTop + 1.1f), V(0.05f, 15.3f), 0.022f);
            }
            // the ladder on the tank, over the eave onto the roof
            CagedLadder(s, Steel, At(1.62f, r + 0.2f, low + 0.05f), At(1.62f, r + 0.2f, low + high + 0.55f), At(1.62f, 1f, 0f), low + 1.9f, 1f);
            for (int k = 0; k < 4; k++) s.Flat(Steel, At(1.62f, r, low + 0.4f + k), At(1.62f, r + 0.2f, low + 0.4f + k), Vector3.up, 0.05f, 0.012f);
            // the gauge: its rail and the pointer
            {
                float a = 0.02f;
                Vector3 n = At(a, 1f, 0f);
                for (int k = -1; k <= 1; k += 2) s.Rod(Steel, At(a + k * 0.022f, r + 0.07f, low + 0.25f), At(a + k * 0.022f, r + 0.07f, low + high - 0.25f), 0.012f, 5);
                s.Box(Bare, At(a, r + 0.09f, low + 1.1f), V(0.05f, 0.09f, 0.2f), Quaternion.LookRotation(Vector3.Cross(n, Vector3.up), Vector3.up));
                s.Rod(Steel, At(a, r + 0.07f, low + 1.1f), At(a, r + 0.07f, low + high), 0.005f, 4);
            }
            f.Part(s);

            for (int i = -1; i <= 1; i += 2)
                for (int j = -1; j <= 1; j += 2)
                {
                    f.Block(-1, V(j * w, j < 0 ? pier * 0.5f : 0.12f, i * w), V(0.8f, j < 0 ? pier : 0.24f, 0.8f), 0f, false, false);
                    f.Block(LR2LevoPlans.TowerFrame, V(j * w * 0.93f, pier + leg * 0.5f, i * w * 0.93f), V(0.24f, leg, 0.24f), j * 1.3f, false, true);
                }
            f.Block(LR2LevoPlans.TowerFrame, V(0f, ring), V(2f * w, 0.3f, 2f * w), 0f, false, true);
            f.Drum(LR2LevoPlans.TowerTank, V(0f, low + high * 0.5f), r, high);
        }

        /// <summary>A ladder with stringers, round rungs and, from <paramref name="cageFrom"/> up, hoops and straps that stand out
        /// towards <paramref name="n"/>.</summary>
        private static void CagedLadder(LR2SteelShape s, int part, Vector3 a, Vector3 b, Vector3 n, float cageFrom, float dentAt)
        {
            n = n.normalized;
            Vector3 up = (b - a).normalized, side = Vector3.Cross(up, n).normalized;
            float l = Vector3.Distance(a, b);
            for (int i = -1; i <= 1; i += 2) s.Flat(part, a + side * (0.22f * i), b + side * (0.22f * i), n, 0.065f, 0.012f);
            for (float y = 0.15f; y < l - 0.05f; y += 0.28f) s.Rod(part, a + up * y - side * 0.22f, a + up * y + side * 0.22f, 0.014f, 5);
            float from = Mathf.Max(0f, (cageFrom - a.y) / Mathf.Max(0.01f, up.y));
            if (from >= l - 0.5f) return;
            const int Seg = 8;
            const float Out_ = 0.36f;
            Vector3 Hoop(float y, int k)
            {
                float g = Mathf.PI * k / Seg;
                float bent = dentAt > 0f ? 0f : Mathf.Max(0f, 1f - Mathf.Abs(y - l * 0.55f) / 1.1f) * 0.16f * Mathf.Sin(g);
                return a + up * y - side * (Mathf.Cos(g) * 0.36f) + n * (Mathf.Sin(g) * (Out_ * 1.35f) - bent);
            }
            float last = from;
            for (float y = from; y <= l; y += 0.8f)
            {
                for (int k = 0; k < Seg; k++) s.Flat(part, Hoop(y, k), Hoop(y, k + 1), up, 0.055f, 0.01f);
                last = y;
            }
            for (int k = 1; k < Seg; k += 1)
                if (k % 2 == 0 || k == 3)
                    for (float y = from; y < last - 0.01f; y += 0.8f)
                        s.Flat(part, Hoop(y, k), Hoop(y + 0.8f, k), side, 0.035f, 0.008f);
        }
    }
}
