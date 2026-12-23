using System;

namespace LR2.World
{
    /// <summary>
    /// 12-22: the three steel structures of <see cref="LR2BigFall"/> as numbers: what they weigh, where they give way, and what is in the
    /// way of the fall. x is metres from the foot along the fall, y above the ground, t = 0 the moment the lightning hits. Checked
    /// outside the game against the real maps (falling times, where every part comes to rest).
    /// </summary>
    internal static class LR2LevoPlans
    {
        /// <summary>From the strike to the first part that lets go.</summary>
        public const double Creak = 2.0;

        // ------------------------------------------------------------------------------------------------ tower crane

        public const double MastTop = 27, MastKnee = 3.6, MastMid = 15.2, JibY = 28.4, ApexY = 33.5;
        /// <summary>Which body is which, in the order they are made.</summary>
        public const int CraneLow = 0, CraneHigh = 1, CraneHead = 2, CraneCounter = 3, CraneJib = 4, CraneJibTip = 5;

        /// <summary>The bolt hits the apex and burns through the tie bar of the jib. The jib folds down along the mast, the counterweight
        /// is alone on its side then and pulls the mast over; it buckles just above the foot.</summary>
        public static LR2LevoSim TowerCrane(double weak)
        {
            var s = new LR2LevoSim();
            var low = s.Bar("mast low", 0, MastKnee, 0, MastMid, 1.6, 2600);
            var high = s.Bar("mast high", 0, MastMid, 0, MastTop, 1.6, 2500);
            var head = s.Bar("head", 0, MastTop, 0, ApexY, 1.4, 3200);
            var counter = s.Bar("counterjib", 1.1, JibY, 9.1, JibY, 0.9, 1300);
            s.Weight(counter, 7.7, JibY - 1.2, 11500, 1.1, 1.0);
            var jib = s.Bar("jib", -1.1, JibY, -13.1, JibY, 1.1, 1500);
            var tip = s.Bar("jib tip", -13.1, JibY, -25.1, JibY, 1.1, 1100);
            foreach (var b in s.Bodies) b.freeAt = Creak;
            low.freeAt = high.freeAt = head.freeAt = counter.freeAt = Creak + 0.6;       // the mast stands until the jib has gone
            // moments in newton metres
            s.Pin(null, low, 0, MastKnee, 170e3 * weak, -1.62, 0.1);
            s.Pin(low, high, 0, MastMid, 900e3, -0.5, 0.5);
            s.Pin(high, head, 0, MastTop, 1500e3, -0.35, 0.35);
            s.Pin(head, counter, 0.8, JibY, 1250e3, -1.45, 1.35);
            s.Pin(head, jib, -0.8, JibY, 25e3, -0.2, 1.42);
            s.Pin(jib, tip, -13.1, JibY, 160e3, -0.35, 0.35);
            s.Boxes.Add(new LR2LevoSim.Box { name = "ground", x0 = -60, x1 = 80, y0 = -20, y1 = 0 });
            s.Boxes.Add(new LR2LevoSim.Box { name = "edge wall", x0 = 11.9, x1 = 12.5, y0 = 0, y1 = 2.4 });
            s.Boxes.Add(new LR2LevoSim.Box { name = "roof", x0 = 21.3, x1 = 34, y0 = 3.95, y1 = 4.25, limit = 9000 });
            s.Boxes.Add(new LR2LevoSim.Box { name = "corner", x0 = 21.1, x1 = 21.5, y0 = 0, y1 = 4.05 });
            return s;
        }

        // ------------------------------------------------------------------------------------------------ quay crane

        public const double HeelY = 7.2, BoomLong = 23, BoomUp = 65 * Math.PI / 180, HookDrop = 16.4, BoxLong = 6.06, BoxHigh = 2.59, BoxWide = 2.44;
        public const int BoomLow = 0, BoomMid = 1, BoomTip = 2, BoomLoad = 3;

        /// <summary>The bolt hits the head of the boom: the hoist rope parts first and the container drops, then the luffing ropes run out and
        /// the boom comes down over the container row and bends over its edge.</summary>
        public static LR2LevoSim QuayCrane(double weak)
        {
            var s = new LR2LevoSim();
            double c = Math.Cos(BoomUp), n = Math.Sin(BoomUp);
            const double k1 = 13.0, k2 = 18.5;
            var low = s.Bar("boom low", 0, HeelY, k1 * c, HeelY + k1 * n, 1.1, 1700);
            var mid = s.Bar("boom mid", k1 * c, HeelY + k1 * n, k2 * c, HeelY + k2 * n, 1.1, 700);
            var tip = s.Bar("boom tip", k2 * c, HeelY + k2 * n, BoomLong * c, HeelY + BoomLong * n, 1.1, 1000);
            double tx = BoomLong * c, ty = HeelY + BoomLong * n, by = ty - HookDrop;
            var box = s.Bar("container", tx - BoxWide / 2, by - BoxHigh / 2, tx + BoxWide / 2, by - BoxHigh / 2, BoxHigh, 6500);
            box.freeAt = Creak; box.only = 0;
            box.w = 0;
            low.freeAt = mid.freeAt = tip.freeAt = Creak + 0.55;
            s.Pin(null, low, 0, HeelY, 15e3, -1.9, 0.05);
            s.Pin(low, mid, k1 * c, HeelY + k1 * n, 210e3 * weak, -0.7, 0.25);
            s.Pin(mid, tip, k2 * c, HeelY + k2 * n, 130e3 * weak, -0.8, 0.25);
            s.Boxes.Add(new LR2LevoSim.Box { name = "ground", x0 = -60, x1 = 80, y0 = -20, y1 = 0 });
            // the salt heap behind the container row
            s.Boxes.Add(new LR2LevoSim.Box { name = "heap foot", x0 = 18.8, x1 = 20.2, y0 = -20, y1 = 0.9 });
            s.Boxes.Add(new LR2LevoSim.Box { name = "heap", x0 = 20.2, x1 = 30, y0 = -20, y1 = 1.9 });
            s.Boxes.Add(new LR2LevoSim.Box { name = "containers", x0 = 13.55, x1 = 16.05, y0 = 0, y1 = 5.18 });
            s.Boxes.Add(new LR2LevoSim.Box { name = "edge wall", x0 = 4.6, x1 = 5.6, y0 = 0, y1 = 3.3 });
            // the container that fell lies there by then
            s.Boxes.Add(new LR2LevoSim.Box { name = "load", x0 = tx - BoxWide / 2, x1 = tx + BoxWide / 2, y0 = 0, y1 = BoxHigh });
            return s;
        }

        // ------------------------------------------------------------------------------------------------ water tower

        public const double LegHigh = 9.6, LegOut = 1.6, TankR = 2.15, TankHigh = 3.6, PierHigh = 0.5;
        public const int TowerFrame = 0, TowerTank = 1;

        /// <summary>The bolt runs down the wet steel into the ground and the steam bursts the two concrete feet on the side of the fall: the
        /// frame drops on that side and tips over its toes, the tank tears off its ring when it lands.</summary>
        public static LR2LevoSim WaterTower(double weak)
        {
            var s = new LR2LevoSim();
            var frame = s.Bar("frame", 0, PierHigh, 0, PierHigh + LegHigh, 2 * LegOut, 3400);
            double ty = PierHigh + LegHigh + 0.25 + TankHigh / 2;
            var tank = s.Bar("tank", 0, ty - TankHigh / 2, 0, ty + TankHigh / 2, 2 * TankR, 14000);
            // a round shell full of water: its corners as they are, its inertia as a cylinder's
            frame.freeAt = tank.freeAt = Creak;
            s.Pin(frame, tank, 0, PierHigh + LegHigh + 0.1, 260e3 * weak, -0.55, 0.3);
            frame.w = tank.w = 0;
            s.Boxes.Add(new LR2LevoSim.Box { name = "ground left", x0 = -60, x1 = 0.2, y0 = -20, y1 = PierHigh });      // the feet that hold
            s.Boxes.Add(new LR2LevoSim.Box { name = "ground", x0 = 0.2, x1 = 80, y0 = -20, y1 = 0 });
            s.friction = 0.6;
            return s;
        }
    }
}
