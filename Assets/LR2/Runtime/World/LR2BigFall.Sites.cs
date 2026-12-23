using System;
using UnityEngine;

namespace LR2.World
{
    /// <summary>The steel structures and their places. All lengths are in the frame of the structure: x along the fall, y up, z across.</summary>
    internal sealed partial class LR2BigFall
    {
        internal struct Blow { public int body; public float above, power, wide; public Vector3 at, along; }
        internal struct WallHit { public string path; public Vector3 at; public float power; }

        internal sealed class Site
        {
            public string scene, name, crane;            // crane: the one of the map whose paint it takes
            public bool replaces, grenades;              // it takes the place of that crane; grenades at its feet can fell it
            public Vector3 foot;
            public float azimuth, high, letsGo, over, lean, wallPower;
            public Func<double, LR2LevoSim> plan;
            public Action<LR2BigFall> shapes;
            public int paint, dark, concrete, white, glass, extra, swings = -1;      // materials of that crane
            public LR2Fallout.Kind kind;
            public int struck;                           // the part that lightning hits
            public Vector3 strike, weakAt, dangerFrom, dangerTo, smokeFrom, smokeTo;
            public float dangerWide;
            public Blow[] blows;
            public string roof;
            public Vector3 roofHole;
            public float holeLong, holeWide;
            public WallHit[] walls = new WallHit[0];
            public float[] moments;
        }

        private const int Paint = 0, Dark = 1, Stone = 2, White = 3, Pane = 4, Extra = 5, Parts = 6;

        internal static readonly Site[] Sites =
        {
            // the tower crane behind the north west corner: comes down on the transit depot, the counterweight goes through its roof
            new Site
            {
                scene = "LR2_Deadsector", name = "tower crane", crane = "SM_Crane_01", replaces = true,
                foot = new Vector3(-38.16f, 0f, 38.77f), azimuth = 138.1f, high = (float)LR2LevoPlans.ApexY, letsGo = 2.6f, over = 9.6f, lean = 2.2f,
                plan = LR2LevoPlans.TowerCrane, shapes = Crane, paint = 1, dark = 4, concrete = 0, white = 2, glass = 3, extra = 2, kind = LR2Fallout.Kind.Concrete,
                strike = new Vector3(0f, (float)LR2LevoPlans.ApexY + 0.1f, 0f), struck = LR2LevoPlans.CraneHead, weakAt = new Vector3(0.8f, (float)LR2LevoPlans.MastKnee, 0f),
                dangerFrom = new Vector3(17f, 0f, 0f), dangerTo = new Vector3(27f, 0f, 0f), dangerWide = 4.2f, smokeFrom = new Vector3(21.5f, 0f, 0f), smokeTo = new Vector3(26f, 0f, 0f),
                blows = new[]
                {
                    new Blow { body = LR2LevoPlans.CraneJibTip, above = 5.6f },
                    new Blow { body = LR2LevoPlans.CraneCounter, above = 0.12f, power = 1f, wide = 0.85f, at = new Vector3(23.7f, 0f, 0f), along = new Vector3(0.8f, 0f, 0f) },
                    new Blow { body = LR2LevoPlans.CraneHigh, above = 7.0f, power = 0.75f, wide = 0.3f, at = new Vector3(20.2f, 0f, 0f), along = new Vector3(1.2f, 0f, 0f) },
                },
                roof = "Structures/TransitDepot_NW/RoofWest", roofHole = new Vector3(23.9f, 4.14f, 0f), holeLong = 2.3f, holeWide = 1.7f,
                walls = new[]
                {
                    new WallHit { path = "Structures/TransitDepot_NW/WallW/Seg2", at = new Vector3(22.5f, 1.7f, 1.2f), power = 1.4f },
                    new WallHit { path = "Structures/TransitDepot_NW/WallN/Seg0", at = new Vector3(22.7f, 1.7f, -1.3f), power = 1.4f },
                },
                moments = new[] { 0.6f, 1.6f, 2.3f, 3.2f, 4.2f, 5.2f, 6.0f, 6.6f, 7.1f, 7.5f, 7.8f, 8.3f, 9.4f, 12f }
            },
            // a quay crane with a container on its hook: that comes down on the quay, the boom over the container row onto the salt heap
            new Site
            {
                scene = "LR2_Saltworks", name = "quay crane", crane = "SM_Crane_02", replaces = true,
                foot = new Vector3(11f, 0.03f, 31.2f), azimuth = 196.4f, high = 28.6f, letsGo = 2.55f, over = 6.6f, lean = 0.8f,
                plan = LR2LevoPlans.QuayCrane, shapes = Quay, paint = 3, dark = 7, concrete = 6, white = 4, glass = 5, extra = 0, swings = LR2LevoPlans.BoomLoad, kind = LR2Fallout.Kind.Steel,
                strike = Tip(LR2LevoPlans.BoomLong) + Vector3.up * 0.7f, struck = LR2LevoPlans.BoomTip, weakAt = new Vector3(-3.4f, 14f, 0f),
                dangerFrom = new Vector3(6.5f, 0f, 0f), dangerTo = new Vector3(23.5f, 0f, 0f), dangerWide = 3.9f, smokeFrom = new Vector3(8f, 0f, 0f), smokeTo = new Vector3(21f, 0f, 0f),
                blows = new[]
                {
                    new Blow { body = LR2LevoPlans.BoomLoad, above = 0.12f, power = 1f, wide = 1.35f, along = new Vector3(0f, 0f, 2.6f) },
                    new Blow { body = LR2LevoPlans.BoomMid, above = 5.3f },
                    new Blow { body = LR2LevoPlans.BoomTip, above = 2.0f, power = 0.7f, wide = 0.5f, at = new Vector3(21.2f, 0f, 0f), along = new Vector3(0.8f, 0f, 0f) },
                },
                moments = new[] { 0.6f, 1.6f, 2.3f, 2.8f, 3.1f, 3.4f, 3.8f, 4.3f, 4.7f, 5.0f, 5.3f, 5.5f, 6.2f, 9f }
            },
            // a water tower at the east edge: over the open ground, the tank bursts by the shatter yard
            new Site
            {
                scene = "LR2_TestRange", name = "water tower", crane = "SM_Crane_01", grenades = true,
                foot = new Vector3(33f, 0f, 3f), azimuth = 285f, high = 14.6f, letsGo = 2.05f, over = 7.8f, lean = 3f,
                plan = LR2LevoPlans.WaterTower, shapes = Tower, paint = 4, dark = 4, concrete = 0, white = 2, glass = 3, extra = 1, kind = LR2Fallout.Kind.Water,
                strike = new Vector3(0f, 15.3f, 0f), struck = LR2LevoPlans.TowerTank, weakAt = new Vector3(1.6f, 0.5f, 0f),
                dangerFrom = new Vector3(2f, 0f, 0f), dangerTo = new Vector3(18.5f, 0f, 0f), dangerWide = 3.4f, smokeFrom = new Vector3(6f, 0f, 0f), smokeTo = new Vector3(17f, 0f, 0f),
                blows = new[]
                {
                    new Blow { body = LR2LevoPlans.TowerTank, above = 0.12f, power = 1f, wide = 2.1f, along = new Vector3(1.2f, 0f, 0f) },
                    new Blow { body = LR2LevoPlans.TowerTank, above = 0.02f, power = 0.6f, wide = 1.7f, at = new Vector3(8.5f, 0f, 0f), along = new Vector3(3f, 0f, 0f) },
                },
                moments = new[] { 0.6f, 1.6f, 2.3f, 3.2f, 4.0f, 4.6f, 5.1f, 5.5f, 5.8f, 6.0f, 6.2f, 6.6f, 7.4f, 11f }
            },
        };

        private static Vector3 Tip(double along) => new Vector3((float)(along * Math.Cos(LR2LevoPlans.BoomUp)), (float)(LR2LevoPlans.HeelY + along * Math.Sin(LR2LevoPlans.BoomUp)), 0f);

        private static LR2SteelShape New() => new LR2SteelShape(Parts);

        // ------------------------------------------------------------------------------------------------ shapes (measures of the map's own crane)

        private static void Crane(LR2BigFall f)
        {
            const float knee = (float)LR2LevoPlans.MastKnee, mid = (float)LR2LevoPlans.MastMid, top = (float)LR2LevoPlans.MastTop, yJ = (float)LR2LevoPlans.JibY, apex = (float)LR2LevoPlans.ApexY;
            Vector3 V(float x, float y, float z = 0f) => new Vector3(x, y, z);
            var s = New();
            s.Box(Stone, V(0f, 0.5f), V(4.6f, 1f, 4.6f));
            s.Lattice(Paint, V(0f, 1f), V(0f, knee), 1.6f, 1.6f, 1, 0.14f, 0.07f, Vector3.forward, 0.12f);
            f.Stay(s);

            s = New();
            s.Lattice(Paint, V(0f, knee), V(0f, mid), 1.6f, 1.6f, 5, 0.14f, 0.07f, Vector3.forward, 0.1f);
            Ladder(s, V(0f, knee, 0.6f), V(0f, mid, 0.6f));
            f.Part(s);
            s = New();
            s.Lattice(Paint, V(0f, mid), V(0f, top), 1.6f, 1.6f, 5, 0.14f, 0.07f, Vector3.forward, 0.1f);
            Ladder(s, V(0f, mid, 0.6f), V(0f, top, 0.6f));
            f.Part(s);
            s = New();
            s.Box(Paint, V(0f, top + 0.35f), V(2.2f, 0.7f, 2.2f));
            s.Box(White, V(0.4f, top - 0.4f, 1.55f), V(1.4f, 1.8f, 1.2f));
            s.Box(Pane, V(0.4f, top - 0.2f, 2.16f), V(1.2f, 0.8f, 0.02f));
            s.Lattice(Paint, V(0f, top + 0.7f), V(0f, apex), 1f, 1f, 3, 0.12f, 0.06f, Vector3.forward);
            f.Part(s);
            s = New();
            s.Lattice(Paint, V(1.1f, yJ), V(9.1f, yJ), 1.1f, 0.9f, 4, 0.12f, 0.06f, Vector3.up);
            // four slabs side by side, as they are hung in
            for (int i = 0; i < 4; i++) s.Box(Stone, V(6.87f + i * 0.553f, yJ - 1.2f), V(0.53f, 2f, 1.5f));
            f.Part(s);
            s = New();
            s.Lattice(Paint, V(-1.1f, yJ), V(-13.1f, yJ), 1.1f, 1.2f, 6, 0.12f, 0.06f, Vector3.up, 0.08f);
            s.Box(Dark, V(-12.3f, yJ - 0.8f), V(0.9f, 0.35f, 1f));
            f.Part(s);
            s = New();
            s.Lattice(Paint, V(-13.1f, yJ), V(-25.1f, yJ), 1.1f, 1.2f, 6, 0.12f, 0.06f, Vector3.up, 0.08f);
            f.Part(s);

            f.Rope(LR2LevoPlans.CraneHead, V(0f, apex), LR2LevoPlans.CraneJibTip, V(-16f, yJ + 0.6f), 2f, 0.05f);
            f.Rope(LR2LevoPlans.CraneHead, V(0f, apex - 0.2f), LR2LevoPlans.CraneJib, V(-8f, yJ + 0.6f), 2.02f, 0.05f);
            f.Rope(LR2LevoPlans.CraneHead, V(0f, apex), LR2LevoPlans.CraneCounter, V(9.1f, yJ + 0.45f), 999f, 0.05f);
            f.Rope(LR2LevoPlans.CraneJib, V(-12.3f, yJ - 1f), LR2LevoPlans.CraneJib, V(-12.3f, yJ - 9.6f), 0f, 0.03f);

            f.Block(-1, V(0f, 0.5f), V(4.6f, 1f, 4.6f), 0f, false, false);
            f.Block(LR2LevoPlans.CraneCounter, V(7.7f, yJ - 1.2f), V(2.2f, 2f, 1.5f), 0f, true, true);
            f.Block(LR2LevoPlans.CraneCounter, V(5f, yJ), V(8f, 0.95f, 1.15f), 0f, false, true);
            for (int i = -1; i <= 1; i += 2)
            {
                f.Block(LR2LevoPlans.CraneLow, V(i * 0.8f, (knee + mid) * 0.5f), V(0.16f, mid - knee, 1.6f), 0f, false, true);
                f.Block(LR2LevoPlans.CraneHigh, V(i * 0.8f, (mid + top) * 0.5f), V(0.16f, top - mid, 1.6f), 0f, false, true);
            }
            f.Block(LR2LevoPlans.CraneHead, V(0.2f, top + 0.1f), V(2.2f, 1.6f, 2.6f), 0f, false, true);
        }

        private static void Ladder(LR2SteelShape s, Vector3 a, Vector3 b)
        {
            for (int i = -1; i <= 1; i += 2) s.Bar(Dark, a + Vector3.right * (0.18f * i), b + Vector3.right * (0.18f * i), 0.035f);
            int n = Mathf.RoundToInt((b.y - a.y) / 0.6f);
            for (int i = 1; i < n; i++) { Vector3 p = Vector3.Lerp(a, b, i / (float)n); s.Bar(Dark, p - Vector3.right * 0.18f, p + Vector3.right * 0.18f, 0.025f); }
        }

        private static void Quay(LR2BigFall f)
        {
            const float heel = (float)LR2LevoPlans.HeelY, turn = 65f;
            Vector3 V(float x, float y, float z = 0f) => new Vector3(x, y, z);
            Vector3 k1 = Tip(13.0), k2 = Tip(18.5), tip = Tip(LR2LevoPlans.BoomLong), aTop = V(-2.6f, 16.5f);
            var s = New();
            // a portal on rails, the turning house on it, the frame that carries the luffing ropes
            for (int i = -1; i <= 1; i += 2)
            {
                s.Box(Dark, V(0f, 0.08f, i * 2.4f), V(9f, 0.16f, 0.12f));
                for (int j = -1; j <= 1; j += 2)
                {
                    s.Bar(Paint, V(j * 2.4f, 0.5f, i * 2.4f), V(j * 1.7f, 4.6f, i * 1.7f), 0.42f);
                    s.Box(Dark, V(j * 2.4f, 0.32f, i * 2.4f), V(1.1f, 0.5f, 0.4f));
                }
                s.Bar(Paint, V(-2.2f, 1.6f, i * 2.25f), V(2.2f, 1.6f, i * 2.25f), 0.2f);
                s.Bar(Paint, V(i * 2.2f, 1.6f, -2.2f), V(i * 2.2f, 1.6f, 2.2f), 0.2f);
            }
            s.Box(Paint, V(0f, 4.75f), V(4.2f, 0.4f, 4.2f));
            s.Tube(Dark, V(0f, 4.95f), V(0f, 0.6f), 1.5f, 1.5f, 20, 1, false);
            s.Box(Paint, V(-2.1f, 7f), V(5f, 2.9f, 3.6f));
            s.Box(Stone, V(-5f, 6.7f), V(1f, 2.2f, 3.4f));
            s.Box(White, V(0.7f, 7f, 1.9f), V(1.5f, 2f, 1.3f));
            s.Box(Pane, V(1.46f, 7.2f, 1.9f), V(0.02f, 1.1f, 1.1f));
            s.Box(Pane, V(0.7f, 7.2f, 2.56f), V(1.2f, 1.1f, 0.02f));
            for (int i = -1; i <= 1; i += 2)
            {
                s.Bar(Paint, V(0.1f, 8.3f, i * 1.5f), aTop + V(0f, 0f, i * 0.4f), 0.28f);
                s.Bar(Paint, V(-4.4f, 8.3f, i * 1.5f), aTop + V(0f, 0f, i * 0.4f), 0.22f);
                s.Box(Dark, V(0f, heel, i * 0.75f), V(0.5f, 0.7f, 0.16f));
            }
            s.Bar(Paint, V(-1.3f, 12.4f, -0.9f), V(-1.3f, 12.4f, 0.9f), 0.16f);
            s.Bar(Dark, aTop + V(0f, 0f, -0.6f), aTop + V(0f, 0f, 0.6f), 0.3f);
            f.Stay(s);

            Vector3 up = V(-Mathf.Sin(turn * Mathf.Deg2Rad), Mathf.Cos(turn * Mathf.Deg2Rad));
            s = New();
            s.Lattice(Paint, Tip(0.2), k1, 1.4f, 1.1f, 7, 0.13f, 0.065f, up, 0.06f);
            f.Part(s);
            s = New();
            s.Lattice(Paint, k1, k2, 1.3f, 1.1f, 3, 0.12f, 0.06f, up, 0.08f);
            f.Part(s);
            s = New();
            s.Lattice(Paint, k2, tip, 1.1f, 0.95f, 3, 0.11f, 0.055f, up, 0.06f);
            for (int i = -1; i <= 1; i += 2) s.Tube(Dark, tip + V(0f, 0f, i * 0.3f - 0.05f), V(0f, 0f, 0.1f), 0.42f, 0.42f, 16, 1, true);
            s.Box(Paint, tip, V(0.6f, 0.4f, 1f));
            f.Part(s);
            const float long_ = (float)LR2LevoPlans.BoxLong, high = (float)LR2LevoPlans.BoxHigh, wide = (float)LR2LevoPlans.BoxWide;
            var load = V(tip.x, tip.y - (float)LR2LevoPlans.HookDrop - high * 0.5f);
            s = New();
            s.Container(Extra, Dark, load, Vector3.forward, Vector3.up, long_, high, wide, 0f);
            Vector3 hook = load + V(0f, high * 0.5f + 2.1f);
            s.Box(Paint, hook + V(0f, 0.35f), V(0.35f, 0.7f, 0.5f));
            for (int i = 0; i < 4; i++) s.Bar(Dark, hook, load + V((i & 1) == 0 ? -wide * 0.45f : wide * 0.45f, high * 0.5f, (i & 2) == 0 ? -long_ * 0.46f : long_ * 0.46f), 0.03f);
            f.Part(s);
            f.Dented(LR2LevoPlans.BoomLoad, load, long_, high, wide);

            for (int i = -1; i <= 1; i += 2) f.Rope(-1, aTop + V(0f, 0.1f, i * 0.4f), LR2LevoPlans.BoomTip, tip + V(0f, 0.2f, i * 0.35f), i < 0 ? 2.5f : 2.57f, 0.06f);
            for (int i = -1; i <= 1; i += 2) f.Rope(LR2LevoPlans.BoomTip, tip + V(0.4f, 0f, i * 0.12f), LR2LevoPlans.BoomLoad, hook + V(0f, 0.6f, i * 0.12f), 2f, 0.035f);

            for (int i = -1; i <= 1; i += 2) for (int j = -1; j <= 1; j += 2) f.Block(-1, V(j * 2.05f, 2.4f, i * 2.05f), V(0.6f, 4.8f, 0.6f), 0f, false, false);
            f.Block(LR2LevoPlans.BoomLoad, load, V(wide, high, long_), 0f, true, true);
            f.Block(LR2LevoPlans.BoomLow, (Tip(0.2) + k1) * 0.5f, V(12.8f, 1.1f, 1.4f), turn, false, true);
            f.Block(LR2LevoPlans.BoomMid, (k1 + k2) * 0.5f, V(5.5f, 1.1f, 1.3f), turn, false, true);
            f.Block(LR2LevoPlans.BoomTip, (k2 + tip) * 0.5f, V(4.7f, 1f, 1.1f), turn, false, true);
        }

        private static void Tower(LR2BigFall f)
        {
            const float pier = (float)LR2LevoPlans.PierHigh, leg = (float)LR2LevoPlans.LegHigh, w = (float)LR2LevoPlans.LegOut, r = (float)LR2LevoPlans.TankR, high = (float)LR2LevoPlans.TankHigh;
            float ring = pier + leg, low = ring + 0.25f;
            Vector3 V(float x, float y, float z = 0f) => new Vector3(x, y, z);
            var s = New();
            for (int i = -1; i <= 1; i += 2)
            {
                s.Box(Stone, V(-w, pier * 0.5f, i * w), V(0.8f, pier, 0.8f));
                s.Box(Stone, V(w, 0.12f, i * w), V(0.86f, 0.24f, 0.86f));
            }
            s.Tube(Dark, V(0f, 0f), V(0f, 1.1f), 0.11f, 0.11f, 12, 1, true);       // the stump of the pipe
            f.Stay(s);

            s = New();
            for (int i = -1; i <= 1; i += 2)
                for (int j = -1; j <= 1; j += 2)
                {
                    s.Bar(Dark, V(j * w, pier - (j > 0 ? 0.26f : 0f), i * w), V(j * w * 0.86f, ring, i * w * 0.86f), 0.2f);
                    if (j > 0) s.Box(Stone, V(w, pier - 0.13f, i * w), V(0.62f, 0.26f, 0.62f), Quaternion.Euler(0f, 9f * i, 0f));      // what is left of the feet hangs on the anchors
                }
            for (int k = 0; k < 3; k++)
            {
                float y0 = pier + leg * k / 3f, y1 = pier + leg * (k + 1) / 3f, a = Mathf.Lerp(w, w * 0.86f, k / 3f), b = Mathf.Lerp(w, w * 0.86f, (k + 1) / 3f);
                for (int i = -1; i <= 1; i += 2)
                {
                    s.Bar(Dark, V(-b, y1, i * b), V(b, y1, i * b), 0.12f);
                    s.Bar(Dark, V(i * b, y1, -b), V(i * b, y1, b), 0.12f);
                    s.Bar(Dark, V(-a, y0, i * a), V(b, y1, i * b), 0.05f);
                    s.Bar(Dark, V(a, y0, i * a), V(-b, y1, i * b), 0.05f);
                    s.Bar(Dark, V(i * a, y0, -a), V(i * b, y1, b), 0.05f);
                    s.Bar(Dark, V(i * a, y0, a), V(i * b, y1, -b), 0.05f);
                }
            }
            s.Tube(Dark, V(0f, 1.1f), V(0f, leg - 0.6f), 0.11f, 0.11f, 12, 1, false);
            s.Tube(Dark, V(0f, ring - 0.02f), V(0f, 0.14f), r + 0.55f, r + 0.55f, 24, 1, true);      // the gallery
            for (int i = 0; i < 16; i++)
            {
                float a0 = i * Mathf.PI / 8f, a1 = (i + 1) * Mathf.PI / 8f;
                Vector3 p = V(Mathf.Cos(a0) * (r + 0.5f), ring + 0.12f, Mathf.Sin(a0) * (r + 0.5f)), q = V(Mathf.Cos(a1) * (r + 0.5f), ring + 0.12f, Mathf.Sin(a1) * (r + 0.5f));
                s.Bar(Dark, p, p + Vector3.up * 1f, 0.04f);
                s.Bar(Dark, p + Vector3.up * 1f, q + Vector3.up * 1f, 0.04f);
                s.Bar(Dark, p + Vector3.up * 0.55f, q + Vector3.up * 0.55f, 0.025f);
            }
            f.Part(s);

            s = New();
            s.Tube(White, V(0f, low), V(0f, high), r, r, 28, 1, true);
            for (int k = 0; k < 4; k++) s.Tube(Dark, V(0f, low + 0.05f + k * (high - 0.2f) / 3f), V(0f, 0.09f), r + 0.03f, r + 0.03f, 28, 1, true);
            s.Tube(White, V(0f, low + high), V(0f, 0.95f), r + 0.08f, 0.12f, 28, 1, false);
            s.Bar(Dark, V(0f, low + high + 0.8f), V(0f, 15.3f), 0.05f);
            Ladder(s, V(0f, low, r + 0.12f), V(0f, low + high, r + 0.12f));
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
    }
}
