using LR2.Combat;
using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>Three pieces of cover up the strip that close the long looks from the back spawn: a cut bank of earth and
    /// logs, the plane's lost wing stood on edge, and a wall of air freight. Lanes stay open on both sides of each.</summary>
    internal sealed partial class Ruin
    {
        public void Screens()
        {
            Rng = C.Rng("screens");
            K.World();
            Bank(On(14.3f, -25.75f), On(19.7f, -23.25f), 2.45f, 1.6f);
            TornWing(16.5f, 14.5f, 30f);
            Freight(28.5f, 13f, 2f);
        }

        // the outer wing that was snapped off, dragged up and wedged upright with timber
        private void TornWing(float x, float z, float yaw)
        {
            var mid = On(x, z, 1.32f);
            var turn = Yaw(yaw);
            Solid("Wing_Screen", mid, new Vector3(6f, 2.9f, 0.34f), turn, SurfaceType.Metal);
            K.Space(mid, turn * Quaternion.Euler(-93f, 0f, 0f));
            Wing(new Vector3(-3f, 0f, 0f), Vector3.right, 6f, 2.95f, 2.6f, 0f, 0.34f, RM.Skin, true);
            K.World();
            foreach (float s in new[] { -1f, 1f })
            {
                // what tells it is a wing: rib and spar seams under the paint, the aileron's gap and its hinges, a filler cap
                K.Use(RM.Iron, true);
                for (float u = -2.55f; u < 2.6f; u += 0.85f) K.Box(mid + turn * new Vector3(u, 0.05f, s * 0.165f), new Vector3(0.022f, 2.2f, 0.012f), turn);
                foreach (float y in new[] { 0.55f, -0.1f }) K.Box(mid + turn * new Vector3(0f, y, s * 0.17f), new Vector3(5.7f, 0.018f, 0.01f), turn);
                K.Use(RM.Black, true);
                K.Box(mid + turn * new Vector3(0.9f, -0.72f, s * 0.15f), new Vector3(3.6f, 0.06f, 0.03f), turn);
                foreach (float u in new[] { -0.6f, 0.9f, 2.4f }) K.Box(mid + turn * new Vector3(u, -0.72f, s * 0.17f), new Vector3(0.12f, 0.16f, 0.035f), turn);
                K.Rod(mid + turn * new Vector3(-1.7f, 0.25f, s * 0.15f), mid + turn * new Vector3(-1.7f, 0.25f, s * 0.2f), 0.13f, 12);
            }
            K.Use(RM.Skin);
            Block(mid + turn * new Vector3(1.4f, -1.1f, 0.4f), new Vector3(2.1f, 0.46f, 0.07f), turn * Quaternion.Euler(-32f, 0f, 9f), 0.02f, 0.2f);
            K.World();
            K.Use(RM.WoodDark);
            foreach (float u in new[] { -2.2f, 0.2f, 2.3f })
                foreach (float s in new[] { -1f, 1f })
                    K.Rod(On(x, z) + turn * new Vector3(u + s * 0.12f, -0.12f, s * F(0.75f, 1f)), mid + turn * new Vector3(u, F(0.1f, 0.6f), s * 0.2f), 0.065f, 8);
            for (int i = 0; i < 9; i++)
            {
                var p = On(x, z) + turn * new Vector3(F(-2.9f, 2.9f), 0.04f, F(-0.5f, 0.5f));
                Rubble(p, 0.3f, 3, 0.14f, RM.Earth);
            }
            Burst(mid + turn * new Vector3(-0.9f, 0.3f, -0.26f), turn * Vector3.back, 0.7f, 9, RM.Alloy);
            Burst(mid + turn * new Vector3(1.3f, -0.2f, 0.26f), turn * Vector3.forward, 0.6f, 7, RM.Alloy);
            Litter(On(x, z), 2.6f, 16);
        }

        // crates off the plane piled three high, a canvas over part of the top
        private void Freight(float x, float z, float yaw)
        {
            var turn = Yaw(yaw);
            var foot = On(x, z, -0.03f);
            for (int level = 0; level < 3; level++)
                for (int i = 0; i < 3; i++)
                {
                    var at = foot + turn * new Vector3((i - 1) * 1.33f + F(-0.04f, 0.04f), level * 0.86f, F(-0.07f, 0.07f));
                    Crate(at, yaw + F(-4f, 4f), new Vector3(1.34f - level * 0.03f, 0.87f, F(0.85f, 1f)), true, (i + level) % 2 == 0);
                }
            float ph = F(0f, 9f);
            K.World();
            K.Use(RM.Tarp);
            K.Sheet((u, v) =>
            {
                float a = Mathf.Lerp(-2.15f, 0.5f, u), b = Mathf.Lerp(-0.95f, 0.8f, v);
                float over = Mathf.Max(Mathf.Max(0f, Mathf.Abs(b) - 0.5f), Mathf.Max(0f, -a - 2f));
                float y = 2.62f - over * 3.4f + (Mathf.PerlinNoise(a * 4f + ph, b * 4f) - 0.5f) * 0.1f + Mathf.Sin(a * 14f + ph) * 0.02f;
                return foot + turn * new Vector3(a, Mathf.Max(0.05f, y), b + Mathf.Sign(b) * Mathf.Clamp01(over * 3f) * Mathf.Sin(a * 12f + ph) * 0.05f);
            }, 26, 18, 0.012f);
            Jerrycan(On(x + 1.6f, z - 0.85f), 35f);
            AmmoTin(On(x + 1.1f, z - 0.8f), 12f, true);
            Litter(On(x, z), 2.4f, 14);
        }
    }
}
