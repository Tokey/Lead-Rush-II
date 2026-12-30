// Written by Tools/city/dress_textures.py. Do not edit: change the script and run it.
using UnityEngine;

namespace LR2.World.City
{
    /// <summary>Places on the three sheets of the dressing (c_signs, c_screens, c_marks): u, v, width, height.</summary>
    internal static class DressSheet
    {
        public static class Sign
        {
            public static readonly Rect AlderAv = new Rect(0.00024f, 0.96891f, 0.20459f, 0.03092f);
            public static readonly Rect CutterSt = new Rect(0.20825f, 0.96891f, 0.20459f, 0.03092f);
            public static readonly Rect OneWay = new Rect(0.41626f, 0.95785f, 0.20459f, 0.04199f);
            public static readonly Rect Taxi = new Rect(0.62427f, 0.97087f, 0.14600f, 0.02897f);
            public static readonly Rect PlateA = new Rect(0.77368f, 0.96761f, 0.09717f, 0.03223f);
            public static readonly Rect PlateB = new Rect(0.87427f, 0.96761f, 0.09717f, 0.03223f);
            public static readonly Rect Subway = new Rect(0.00024f, 0.88428f, 0.43896f, 0.07129f);
            public static readonly Rect SubwayWall = new Rect(0.44263f, 0.91357f, 0.25342f, 0.04199f);
            public static readonly Rect SubwayOut = new Rect(0.69946f, 0.92660f, 0.20947f, 0.02897f);
            public static readonly Rect HeadLamp = new Rect(0.00024f, 0.84001f, 0.11670f, 0.04199f);
            public static readonly Rect TailLamp = new Rect(0.12036f, 0.84001f, 0.09717f, 0.04199f);
            public static readonly Rect Grille = new Rect(0.22095f, 0.84001f, 0.17529f, 0.04199f);
            public static readonly Rect Vent = new Rect(0.39966f, 0.79769f, 0.12646f, 0.08431f);
            public static readonly Rect Panel = new Rect(0.52954f, 0.79769f, 0.12646f, 0.08431f);
            public static readonly Rect Hazard = new Rect(0.65942f, 0.84066f, 0.19482f, 0.04134f);
            public static readonly Rect RoadWork = new Rect(0.00024f, 0.75407f, 0.19482f, 0.04134f);
            public static readonly Rect RedWhite = new Rect(0.19849f, 0.75407f, 0.19482f, 0.04134f);
            public static readonly Rect Steam = new Rect(0.39673f, 0.66553f, 0.12451f, 0.12988f);
            public static readonly Rect Curfew = new Rect(0.52466f, 0.68506f, 0.24951f, 0.11035f);
            public static readonly Rect Check = new Rect(0.00024f, 0.55290f, 0.24951f, 0.11035f);
            public static readonly Rect Ration = new Rect(0.25317f, 0.55290f, 0.24951f, 0.11035f);
            public static readonly Rect NoEntry = new Rect(0.50610f, 0.55290f, 0.24951f, 0.11035f);
            public static readonly Rect Quiet = new Rect(0.75903f, 0.49430f, 0.18506f, 0.16895f);
            public static readonly Rect Care = new Rect(0.00024f, 0.32308f, 0.18506f, 0.16895f);
            public static readonly Rect Evac = new Rect(0.18872f, 0.39469f, 0.24951f, 0.09733f);
            public static readonly Rect BusSign = new Rect(0.44165f, 0.45980f, 0.30225f, 0.03223f);
            public static readonly Rect BusSide = new Rect(0.00024f, 0.25602f, 0.34131f, 0.06478f);
            public static readonly Rect Sector7 = new Rect(0.34497f, 0.25602f, 0.16064f, 0.06478f);
            public static readonly Rect News = new Rect(0.50903f, 0.19092f, 0.14600f, 0.12988f);
            public static readonly Rect Form = new Rect(0.65845f, 0.21045f, 0.12646f, 0.11035f);
            public static readonly Rect Card = new Rect(0.78833f, 0.23779f, 0.12451f, 0.08301f);
            public static readonly Rect Ply = new Rect(0.00024f, 0.10563f, 0.19482f, 0.08301f);
            public static readonly Rect BrickRed = new Rect(0.19849f, 0.14730f, 0.06201f, 0.04134f);
            public static readonly Rect BrickOld = new Rect(0.26392f, 0.14730f, 0.06201f, 0.04134f);
            public static readonly Rect BrickBlack = new Rect(0.32935f, 0.14730f, 0.06201f, 0.04134f);
            public static readonly Rect Stone = new Rect(0.39478f, 0.14730f, 0.06201f, 0.04134f);
            public static readonly Rect StoneDark = new Rect(0.46021f, 0.14730f, 0.06201f, 0.04134f);
            public static readonly Rect BagBlack = new Rect(0.52563f, 0.14730f, 0.06201f, 0.04134f);
            public static readonly Rect Tarp = new Rect(0.59106f, 0.14730f, 0.06201f, 0.04134f);
            public static readonly Rect Olive = new Rect(0.65649f, 0.14730f, 0.06201f, 0.04134f);
            public static readonly Rect ClothRed = new Rect(0.72192f, 0.14730f, 0.06201f, 0.04134f);
            public static readonly Rect ClothBlue = new Rect(0.78735f, 0.14730f, 0.06201f, 0.04134f);
            public static readonly Rect ClothGrey = new Rect(0.85278f, 0.14730f, 0.06201f, 0.04134f);
            public static readonly Rect White = new Rect(0.91821f, 0.14730f, 0.06201f, 0.04134f);
            public static readonly Rect Orange = new Rect(0.00024f, 0.06201f, 0.06201f, 0.04134f);
            public static readonly Rect GlassGreen = new Rect(0.06567f, 0.06201f, 0.06201f, 0.04134f);
            public static readonly Rect Wood = new Rect(0.13110f, 0.06201f, 0.06201f, 0.04134f);
            public static readonly Rect WoodDark = new Rect(0.19653f, 0.06201f, 0.06201f, 0.04134f);
            public static readonly Rect Brass = new Rect(0.26196f, 0.06201f, 0.06201f, 0.04134f);
            public static readonly Rect Black = new Rect(0.32739f, 0.06201f, 0.06201f, 0.04134f);
            public static readonly Rect Seat = new Rect(0.39282f, 0.06201f, 0.06201f, 0.04134f);
            public static readonly Rect Green = new Rect(0.45825f, 0.06201f, 0.06201f, 0.04134f);
            public static readonly Rect Red = new Rect(0.52368f, 0.06201f, 0.06201f, 0.04134f);
            public static readonly Rect Silver = new Rect(0.58911f, 0.06201f, 0.06201f, 0.04134f);
        }
        public static class Screen
        {
            public static readonly Rect Quiet = new Rect(0.00024f, 0.68774f, 0.48779f, 0.31201f);
            public static readonly Rect Care = new Rect(0.49146f, 0.68774f, 0.48779f, 0.31201f);
            public static readonly Rect Warn = new Rect(0.00024f, 0.47974f, 0.48779f, 0.20459f);
            public static readonly Rect Tall = new Rect(0.49146f, 0.24536f, 0.24365f, 0.43896f);
            public static readonly Rect Dead = new Rect(0.73853f, 0.24536f, 0.24365f, 0.43896f);
        }
        /// <summary>Tools/city/vehicles/wear.py. The top of Edge and Runs is the wall, the top of Skid where the wheels began to slip.</summary>
        public static class Wear
        {
            private static Rect Cell(float x, float y, float w, float h) => new Rect((x + 1f) / 2048f, 1f - (y + h - 1f) / 2048f, (w - 2f) / 2048f, (h - 2f) / 2048f);
            public static readonly Rect Wheels = Cell(0, 0, 512, 1024), Skid = Cell(512, 0, 512, 1024), Oil0 = Cell(1024, 0, 512, 512), Oil1 = Cell(1536, 0, 512, 512), Tide = Cell(1024, 512, 512, 512), Rust = Cell(1536, 512, 512, 512),
                Soot = Cell(0, 1024, 512, 512), Runs = Cell(512, 1024, 512, 512), Chips = Cell(1024, 1024, 512, 512), Dust = Cell(1536, 1024, 512, 512), Edge0 = Cell(0, 1536, 1024, 256), Edge1 = Cell(0, 1792, 1024, 256), Crack = Cell(1024, 1536, 1024, 512);
        }
        public static class Mark
        {
            public static readonly Rect LineWhite = new Rect(0.00024f, 0.70719f, 0.02881f, 0.29264f);
            public static readonly Rect LineYellow = new Rect(0.03247f, 0.70719f, 0.02881f, 0.29264f);
            public static readonly Rect Bar = new Rect(0.06470f, 0.70719f, 0.06787f, 0.29264f);
            public static readonly Rect Only = new Rect(0.13599f, 0.86344f, 0.17529f, 0.13639f);
            public static readonly Rect Bus = new Rect(0.31470f, 0.86344f, 0.17529f, 0.13639f);
            public static readonly Rect Arrow = new Rect(0.49341f, 0.77230f, 0.11670f, 0.22754f);
            public static readonly Rect Num0 = new Rect(0.61353f, 0.92529f, 0.20459f, 0.07454f);
            public static readonly Rect Num1 = new Rect(0.00024f, 0.63037f, 0.20459f, 0.07454f);
            public static readonly Rect Num2 = new Rect(0.20825f, 0.63037f, 0.20459f, 0.07454f);
            public static readonly Rect Num3 = new Rect(0.41626f, 0.63037f, 0.20459f, 0.07454f);
            public static readonly Rect Keep = new Rect(0.62427f, 0.63037f, 0.25342f, 0.07454f);
            public static readonly Rect Halt = new Rect(0.00024f, 0.55355f, 0.25342f, 0.07454f);
            public static readonly Rect Sealed = new Rect(0.25708f, 0.55355f, 0.25342f, 0.07454f);
            public static readonly Rect Spray0 = new Rect(0.51392f, 0.56331f, 0.31201f, 0.06478f);
            public static readonly Rect Spray1 = new Rect(0.00024f, 0.48649f, 0.31201f, 0.06478f);
            public static readonly Rect Spray2 = new Rect(0.31567f, 0.48649f, 0.31201f, 0.06478f);
            public static readonly Rect Spray3 = new Rect(0.63110f, 0.48649f, 0.31201f, 0.06478f);
            public static readonly Rect Ring = new Rect(0.00024f, 0.38688f, 0.14600f, 0.09733f);
            public static readonly Rect Tar = new Rect(0.14966f, 0.19157f, 0.04346f, 0.29264f);
            public static readonly Rect Patch = new Rect(0.19653f, 0.34912f, 0.14404f, 0.13509f);
            public static readonly Rect Soot = new Rect(0.34399f, 0.28923f, 0.19482f, 0.19499f);
        }
    }
}
