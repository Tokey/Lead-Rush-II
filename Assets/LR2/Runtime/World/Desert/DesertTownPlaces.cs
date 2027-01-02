using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>The houses of the town, one by one. Coordinates are world metres; u runs from the west or south end of a side.</summary>
    public static partial class TownBuild
    {
        private const float Floor = 0.2f;
        private static Vector3 V(float x, float z, float up = 0f) => new Vector3(x, Floor + up, z);

        public static void HouseSouthWest(TownKit k, System.Random rng)
        {
            var h = new House { x0 = -42f, x1 = -31f, z0 = -16f, z1 = -6f, skin = TM.Plaster, wear = 0.55f };
            h.open[Side.E].AddRange(new[] { Opening.Win(1.7f), Opening.Door(4.5f), Opening.Win(7.3f, true) });
            h.open[Side.N].AddRange(new[] { Opening.Win(2.1f), Opening.Door(5.6f), Opening.Win(9f) });
            h.open[Side.S].AddRange(new[] { Opening.Door(2.6f), Opening.Win(6f, true), Opening.Win(8.8f) });
            h.open[Side.W].Add(Opening.Win(8.4f));
            h.gap[Side.E] = new Vector2(4.9f, 7.1f);
            h.gap[Side.W] = new Vector2(1.55f, 3.25f);
            Walls(k, rng, h);
            Roof(k, rng, h);
            // the outside stair on the west side and the room on the roof
            Stair(k, rng, V(-42.72f, -7.55f), Vector3.back, 1.4f, h.top, 1.6f);
            var up = new House { x0 = -42f, x1 = -37.3f, z0 = -12.4f, z1 = -6f, skin = TM.PlasterPale, floor = h.top, top = 6.7f, parapet = 0.45f, wear = 0.5f, joistsX = false };
            up.open[Side.E].AddRange(new[] { Opening.Door(1.7f), Opening.Win(4.2f, true) });
            up.open[Side.S].Add(Opening.Win(2.3f));
            up.open[Side.N].Add(Opening.Win(2.3f));
            up.open[Side.W].Add(Opening.Breach(2.6f, 1.3f, 1.0f, 2.2f));
            Walls(k, rng, up);
            Roof(k, rng, up);
            // an awning on poles on the terrace
            foreach (var p in new[] { V(-34.6f, -15.6f), V(-31.5f, -15.6f), V(-34.6f, -12.6f), V(-31.5f, -12.6f) })
                k.Rod(TM.Wood, p + Vector3.up * 3.6f, p + Vector3.up * 6.1f, 0.045f, 6);
            Cloth(k, rng, new Vector3(-33.05f, 6.3f, -14.1f), 0f, 3.4f, 3.3f, 0.2f, TM.ClothOchre, 0.06f);
            WaterTank(k, new Vector3(-40.6f, 6.7f, -7.6f), 0.55f, 1.0f);
            Dish(k, new Vector3(-38.4f, 6.7f, -11f), 205f, 0.55f);

            Rug(k, V(-37.5f, -10.8f), 4f, 2.6f, 1.9f, TM.ClothRed, TM.ClothIndigo);
            Table(k, rng, V(-37.5f, -10.8f), 4f, 1.3f, 0.75f);
            Stool(k, V(-38.6f, -10.6f), 20f);
            Stool(k, V(-36.4f, -11.5f), 70f, true);
            Mattress(k, rng, V(-40.8f, -14.3f), 3f);
            Shelf(k, rng, V(-41.35f, -10.6f), 90f, 1.4f);
            Stove(k, V(-32.2f, -14.9f), -20f, 3.3f);
            Sacks(k, rng, V(-32.3f, -7.4f), 5);
            Table(k, rng, V(-34.2f, -8.6f), 160f, 1.1f, 0.6f, true);
            Lamp(k, new Vector3(-36.6f, 2.95f, -11f), 2600f, 7f, 0.55f);
        }

        public static void HouseNorthWest(TownKit k, System.Random rng)
        {
            var h = new House { x0 = -42f, x1 = -31f, z0 = 6f, z1 = 16f, skin = TM.PlasterPale, wear = 0.45f };
            h.open[Side.E].AddRange(new[] { Opening.Win(1.6f, true), Opening.Door(4.6f), Opening.Win(7.5f) });
            h.open[Side.S].AddRange(new[] { Opening.Win(3f), Opening.Win(5.4f), Opening.Door(8.2f) });
            h.open[Side.N].Add(Opening.Win(9.6f));
            h.open[Side.W].AddRange(new[] { Opening.Win(2.4f), Opening.Breach(6.4f, 1.6f, 0f, 2.3f) });
            h.gap[Side.N] = new Vector2(5.75f, 7.5f);
            Walls(k, rng, h);
            Roof(k, rng, h);
            Stair(k, rng, V(-41.4f, 16.72f), Vector3.right, 1.4f, h.top, 1.6f);
            WaterTank(k, new Vector3(-40.4f, 3.8f, 7.6f), 0.7f, 1.3f);
            Dish(k, new Vector3(-32.4f, 3.8f, 14.4f), 160f, 0.62f);
            // bags on the roof edge above the market
            RoofBags(k, rng, new Vector3(-31.75f, 3.8f, 9.4f), 90f, 2.2f, 3);

            Rug(k, V(-36.6f, 10.6f), -6f, 2.4f, 1.8f, TM.ClothIndigo, TM.ClothOchre);
            Mattress(k, rng, V(-40.6f, 8.4f), 2f);
            Mattress(k, rng, V(-39.3f, 8.3f), -6f);
            Table(k, rng, V(-35f, 8.4f), 12f, 1.2f, 0.7f);
            Stool(k, V(-35.9f, 8.7f), -15f);
            Table(k, rng, V(-33.6f, 13.2f), 200f, 1.2f, 0.7f, true);
            Shelf(k, rng, V(-37.1f, 15.3f), 180f, 1.3f);
            Stove(k, V(-32.3f, 15f), 215f, 3.3f);
            Sacks(k, rng, V(-32.4f, 7.5f), 4);
            Lamp(k, new Vector3(-36.2f, 2.95f, 11.2f), 2600f, 7f, 0.55f);
        }

        private static void RoofBags(TownKit k, System.Random rng, Vector3 at, float yaw, float length, int courses)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            for (int c = 0; c < courses; c++)
                for (int i = 0; i < Mathf.RoundToInt(length / 0.56f) - (c & 1); i++)
                {
                    float x = -length * 0.5f + 0.56f * (i + 0.5f + 0.5f * (c & 1));
                    k.Blob(TM.Sack, at + q * new Vector3(x, 0.2f * (c + 0.5f), 0f), q * Quaternion.Euler(0f, R(rng, -8f, 8f), R(rng, -4f, 4f)), new Vector3(0.58f, 0.25f, 0.4f), rng, 10, 5, 0.05f, 0.55f);
                }
            k.Col("TownRoofBags", at + Vector3.up * (0.1f * courses), new Vector3(length, 0.2f * courses, 0.34f), SurfaceType.Dirt, q);
        }

        public static void Shop(TownKit k, System.Random rng)
        {
            var h = new House { x0 = -18.8f, x1 = -12f, z0 = -17.5f, z1 = -6.2f, skin = TM.PlasterRose, wear = 0.5f, joistsX = true };
            var front = Opening.Breach(3.4f, 2.6f, 0.95f, 2.45f);
            front.soot = true;
            h.open[Side.W].AddRange(new[] { front, Opening.Door(7.6f) });
            h.open[Side.N].AddRange(new[] { Opening.Door(3.4f, false), Opening.Win(5.5f) });
            h.open[Side.S].AddRange(new[] { Opening.Win(2f), Opening.Win(5f, true) });
            h.open[Side.E].AddRange(new[] { Opening.Door(5f, false), Opening.Win(8.4f) });
            Walls(k, rng, h);
            Roof(k, rng, h);
            // the front: counter, shutter rolled up, awning towards the market
            float z = -17.08f + 3.4f;
            k.Box(TM.Wood, new Vector3(-18.92f, 1.17f, z), new Vector3(0.68f, 0.08f, 2.75f));
            k.Rod(TM.Tin, new Vector3(-18.86f, 2.6f, z - 1.4f), new Vector3(-18.86f, 2.6f, z + 1.4f), 0.14f, 10);
            foreach (float d in new[] { -1.5f, 1.5f })
            {
                k.Rod(TM.Iron, new Vector3(-18.8f, 2.9f, z + d), new Vector3(-20.05f, 2.45f, z + d), 0.022f, 5);
                k.Rod(TM.Iron, new Vector3(-18.8f, 2.0f, z + d), new Vector3(-20.0f, 2.45f, z + d), 0.018f, 5);
            }
            Cloth(k, rng, new Vector3(-19.45f, 2.72f, z), 90f, 3.3f, 1.45f, 0.08f, TM.ClothIndigo, 0.05f, 20f);
            // a painted board without letters over the door
            k.Box(TM.WoodGreen, new Vector3(-18.86f, 2.85f, -9.5f), new Vector3(0.07f, 0.42f, 1.7f));
            k.Box(TM.ClothCream, new Vector3(-18.9f, 2.85f, -9.5f), new Vector3(0.02f, 0.06f, 1.4f));
            bool was = k.Small; k.Small = true;
            for (int i = 0; i < 4; i++) Jar(k, new Vector3(-18.9f, 1.21f, z - 1.05f + i * 0.36f), R(rng, 0.22f, 0.36f), TM.Pottery);
            Basket(k, rng, new Vector3(-18.92f, 1.21f, z + 0.7f), 0.24f, TM.FruitRed);
            k.Small = was;
            Shelf(k, rng, V(-12.62f, -15.6f), 270f, 1.5f);
            Table(k, rng, V(-16.6f, -15.6f), 8f, 1.2f, 0.65f);
            Sacks(k, rng, V(-13.4f, -16.3f), 5);
            Sacks(k, rng, V(-17.6f, -16.5f), 3);
            Rug(k, V(-15.6f, -13f), 2f, 2.2f, 1.6f, TM.ClothOchre, TM.ClothRed);
            Lamp(k, new Vector3(-15.6f, 2.95f, -12.6f), 2400f, 6.5f, 0.55f);
            WaterTank(k, new Vector3(-13.6f, 3.8f, -16f), 0.62f, 1.15f);
            Dish(k, new Vector3(-13.3f, 3.8f, -7.8f), 190f, 0.5f);
        }

        public static void HouseNorthEast(TownKit k, System.Random rng)
        {
            var h = new House { x0 = -18.8f, x1 = -13.5f, z0 = 3f, z1 = 13f, skin = TM.Plaster, wear = 0.62f };
            h.open[Side.S].Add(Opening.Door(2.7f));
            h.open[Side.N].Add(Opening.Door(2.6f));
            h.open[Side.E].AddRange(new[] { Opening.Win(1.6f), Opening.Door(5.4f, false), Opening.Win(7.8f, true) });
            h.gap[Side.E] = new Vector2(2f, 4.1f);
            h.gap[Side.W] = new Vector2(4.8f, 6.5f);
            Walls(k, rng, h);
            Roof(k, rng, h);
            Stair(k, rng, V(-19.52f, 2.5f), Vector3.forward, 1.4f, h.top, 1.7f);
            RoofBags(k, rng, new Vector3(-16.2f, 3.8f, 12.55f), 0f, 2.2f, 3);
            Mattress(k, rng, V(-17.6f, 11.4f), 90f);
            Table(k, rng, V(-14.5f, 11.6f), 90f, 1.1f, 0.65f);
            Stool(k, V(-14.7f, 10.6f), 40f);
            Shelf(k, rng, V(-17.95f, 7.4f), 90f, 1.3f);
            Sacks(k, rng, V(-14.6f, 4.4f), 4);
            Rug(k, V(-16.2f, 8.4f), 90f, 2.4f, 1.7f, TM.ClothRed, TM.ClothCream);
            Lamp(k, new Vector3(-16.2f, 2.95f, 8.2f), 2400f, 6.5f, 0.55f);
        }

        public static void Inn(TownKit k, System.Random rng)
        {
            var h = new House { x0 = -36f, x1 = -27.6f, z0 = 20f, z1 = 27.4f, skin = TM.PlasterPale, wear = 0.42f, parapet = 0f, joistsX = false };
            h.open[Side.E].AddRange(new[] { Opening.Door(1.9f), Opening.Win(4.6f) });
            h.open[Side.S].AddRange(new[] { Opening.Win(1.6f), Opening.Door(4.6f), Opening.Win(7f, true) });
            h.open[Side.W].AddRange(new[] { Opening.Door(3f, false), Opening.Win(5.2f) });
            h.open[Side.N].AddRange(new[] { Opening.Win(2f), Opening.Win(5.8f) });
            Walls(k, rng, h);
            Roof(k, rng, h);
            var up = new House { x0 = -36f, x1 = -27.6f, z0 = 20f, z1 = 27.4f, skin = TM.PlasterPale, floor = h.top, top = 6.9f, parapet = 0.7f, wear = 0.5f };
            up.open[Side.S].AddRange(new[] { Opening.Win(1.7f, false, 0.9f), Opening.Door(4.2f), Opening.Win(6.6f, true, 0.9f) });
            up.open[Side.E].AddRange(new[] { Opening.Win(1.8f, true, 0.9f), Opening.Win(4.8f, false, 0.9f) });
            up.open[Side.W].Add(Opening.Win(3f, false, 0.9f));
            up.open[Side.N].AddRange(new[] { Opening.Win(2.2f), Opening.Breach(6f, 1.8f, 1.1f, 3f) });
            Walls(k, rng, up);
            Roof(k, rng, up);
            Balcony(k, rng, new Vector3(-31.8f, 3.8f, 20f), Vector3.back, 6.6f, 0.95f);
            Balcony(k, rng, new Vector3(-27.6f, 3.8f, 23.4f), Vector3.right, 4.6f, 0.85f);
            Laundry(k, rng, new Vector3(-34.8f, 4.75f, 19.12f), new Vector3(-30.4f, 4.75f, 19.12f));
            WaterTank(k, new Vector3(-34.6f, 6.9f, 25.8f), 0.65f, 1.2f);
            Dish(k, new Vector3(-29f, 6.9f, 21.4f), 140f, 0.6f);
            Cloth(k, rng, new Vector3(-26.85f, 2.75f, 21.9f), 270f, 2.2f, 1.5f, 0.1f, TM.ClothRed, 0.04f, 20f);
            foreach (float z in new[] { 20.85f, 22.95f }) k.Rod(TM.Wood, V(-26.15f, z, -0.2f), V(-26.15f, z, 2.3f), 0.04f, 6);

            Table(k, rng, V(-33.6f, 22.3f), 8f, 1.1f, 0.75f);
            Stool(k, V(-34.5f, 22.4f), 0f); Stool(k, V(-32.7f, 22f), 30f);
            Table(k, rng, V(-30.2f, 25.2f), -14f, 1.1f, 0.75f);
            Stool(k, V(-31.1f, 25.1f), 10f, true); Stool(k, V(-29.3f, 25.6f), 55f);
            Table(k, rng, V(-31f, 22.6f), 70f, 1.0f, 0.65f, true);
            // the bar
            k.Box(TM.WoodBlue, V(-33.8f, 25.6f, 0.52f), new Vector3(2.4f, 1.04f, 0.5f));
            k.Box(TM.Wood, V(-33.8f, 25.58f, 1.08f), new Vector3(2.55f, 0.07f, 0.64f));
            k.Col("TownBar", V(-33.8f, 25.6f, 0.55f), new Vector3(2.45f, 1.1f, 0.55f), SurfaceType.Wood);
            Shelf(k, rng, V(-33.8f, 26.75f), 180f, 2.2f);
            Stove(k, V(-28.5f, 26.4f), 220f, 3.3f);
            Rug(k, V(-31.6f, 23.6f), 0f, 3.2f, 2.2f, TM.ClothRed, TM.ClothIndigo);
            Lamp(k, new Vector3(-31.8f, 2.95f, 23.6f), 3000f, 7.5f, 0.55f);
            Lamp(k, new Vector3(-27.05f, 2.55f, 20.4f), 1500f, 5f, 0.12f);
        }

        private static void Balcony(TownKit k, System.Random rng, Vector3 wall, Vector3 n, float length, float deep)
        {
            var q = Quaternion.LookRotation(n);
            Vector3 a = q * Vector3.right;
            Vector3 mid = wall + n * (deep * 0.5f);
            for (float x = -length * 0.5f; x < length * 0.5f - 0.05f; x += 0.21f)
                k.Box(TM.Wood, mid + a * (x + 0.1f) + Vector3.down * 0.04f, q, new Vector3(0.19f, 0.06f, deep + R(rng, -0.08f, 0.02f)), 0, 0.008f, rng);
            for (float x = -length * 0.5f + 0.2f; x < length * 0.5f; x += 1.2f)
            {
                Vector3 p = wall + a * x;
                k.Rod(TM.Wood, p + Vector3.down * 0.12f, p + n * (deep + 0.06f) + Vector3.down * 0.12f, 0.065f, 7);
                k.Rod(TM.Wood, p + Vector3.down * 0.75f, p + n * (deep * 0.75f) + Vector3.down * 0.15f, 0.045f, 6);
            }
            for (float x = -length * 0.5f; x <= length * 0.5f; x += 0.19f)
            {
                if (rng.Next(9) == 0) continue;
                Vector3 p = wall + a * x + n * (deep - 0.04f);
                k.Box(TM.WoodBlue, p + Vector3.up * 0.46f, q, new Vector3(0.045f, 0.92f, 0.028f));
            }
            k.Box(TM.Wood, wall + n * (deep - 0.04f) + Vector3.up * 0.95f, q, new Vector3(length + 0.08f, 0.07f, 0.1f));
            k.Col("TownBalcony", mid + Vector3.down * 0.08f, new Vector3(length, 0.14f, deep), SurfaceType.Wood, q);
        }

        public static void Cottage(TownKit k, System.Random rng)
        {
            var h = new House { x0 = -17.6f, x1 = -12.2f, z0 = 21.8f, z1 = 27.4f, skin = TM.PlasterRose, wear = 0.66f, top = 3.5f };
            h.open[Side.W].AddRange(new[] { Opening.Door(1.5f), Opening.Win(3.7f) });
            h.open[Side.S].AddRange(new[] { Opening.Door(2.6f, false) });
            h.open[Side.E].Add(Opening.Win(2.4f, true));
            h.open[Side.N].Add(Opening.Win(2.6f));
            Walls(k, rng, h);
            Roof(k, rng, h);
            Mattress(k, rng, V(-13.3f, 25.8f), 0f);
            Table(k, rng, V(-15.8f, 26.4f), 0f, 1.0f, 0.6f);
            Shelf(k, rng, V(-12.85f, 23.2f), 270f, 1.1f);
            Sacks(k, rng, V(-16.6f, 26.5f), 3);
            WaterTank(k, new Vector3(-13.4f, 3.5f, 26f), 0.55f, 0.95f);
            Laundry(k, rng, new Vector3(-17.3f, 4.85f, 22.2f), new Vector3(-12.6f, 4.85f, 26.8f));
            foreach (var p in new[] { new Vector3(-17.3f, 3.4f, 22.2f), new Vector3(-12.6f, 3.4f, 26.8f) }) k.Rod(TM.Iron, p, p + Vector3.up * 1.5f, 0.025f, 5);
        }

        public static void Store(TownKit k, System.Random rng)
        {
            var h = new House { x0 = -20.6f, x1 = -13.6f, z0 = -24.6f, z1 = -19.5f, skin = TM.Plaster, wear = 0.7f, top = 3.4f, parapet = 0.55f };
            h.open[Side.W].Add(Opening.Door(2.1f));
            h.open[Side.E].Add(Opening.Door(2.2f, false));
            h.open[Side.N].AddRange(new[] { Opening.Win(2f, false, 1.5f), Opening.Win(4.8f, true, 1.5f) });
            h.open[Side.S].Add(Opening.Breach(4.6f, 1.5f, 0.8f, 2.4f));
            Walls(k, rng, h);
            Roof(k, rng, h);
            Sacks(k, rng, V(-18.6f, -23.5f), 6);
            Sacks(k, rng, V(-17.4f, -23.6f), 5);
            Shelf(k, rng, V(-15.6f, -23.9f), 0f, 1.5f);
            bool was = k.Small; k.Small = true;
            for (int i = 0; i < 5; i++) Jar(k, V(-19.2f + i * 0.55f, -20.3f + R(rng, -0.1f, 0.1f)), R(rng, 0.5f, 0.8f), TM.Pottery);
            k.Small = was;
            k.Col("TownJars", V(-18.1f, -20.3f, 0.3f), new Vector3(2.7f, 0.6f, 0.45f), SurfaceType.Concrete);
        }
    }
}
