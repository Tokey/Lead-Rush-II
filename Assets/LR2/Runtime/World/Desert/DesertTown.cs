using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>
    /// West Lane: Mud-brick town (flat-roofed adobe compounds with stepped worn parapets, protruding timber roof joists,
    /// recessed doors >= 1.5x2.35 m, exterior stairs), Market Street under sagging striped cloth roofs (registered for wind
    /// flutter in <see cref="DesertMotion"/>), and an industrial Steel Water Tower. NO mosque or dome shapes anywhere.
    /// </summary>
    public static class DesertTown
    {
        public static readonly List<Transform> MarketCloths = new List<Transform>();

        public static void Build(DesertContext c)
        {
            MarketCloths.Clear();
            var town = DesertContext.Child(c.Structures, "MudBrickTown");
            // 4 core courtyard houses flanking the market street (flat adobe roofs, zero dead ends, buried foundations)
            AdobeHouse(c, town, "House_SW", -36f, -11f, 10f, 10f, true, 100);
            AdobeHouse(c, town, "House_NW", -36f, 11f, 10f, 10f, true, 120);
            AdobeHouse(c, town, "House_SE", -15f, -12f, 7.6f, 10f, false, 140);
            AdobeHouse(c, town, "House_NE", -15f, 8f, 7.6f, 10f, true, 160);
            // Spawn-blocking outer adobe garden walls (1.9 m tall, worn tops)
            AdobeWall(c, town, "YardWall_S1", new Vector3(-28f, 0.2f, -25.5f), new Vector3(11f, 2.5f, 0.55f), 180);
            AdobeWall(c, town, "YardWall_S2", new Vector3(-16f, 0.2f, -26.5f), new Vector3(7f, 2.1f, 0.55f), 181);
            AdobeWall(c, town, "YardWall_N1", new Vector3(-22f, 0.2f, 29.0f), new Vector3(12f, 2.4f, 0.55f), 182);

            BuildMarketStreet(c, DesertContext.Child(c.Structures, "MarketStreet"));
            BuildWaterTower(c, DesertContext.Child(c.Structures, "WaterTower"));
        }

        private static void AdobeHouse(DesertContext c, Transform home, string name, float cx, float cz, float w, float d, bool stair, int seed)
        {
            float gy = DesertPlan.GroundY(cx, cz);
            float h = DesertPlan.RoofY - gy;
            // Thick foundation sunk 0.6 m into sand
            c.Solid(home, name + "_Floor", new Vector3(cx, gy - 0.25f, cz), new Vector3(w, 0.7f, d), SurfaceType.Concrete, DesertMat.AdobeDark);
            float hw = w * 0.5f, hd = d * 0.5f, t = 0.5f;

            // 4 perimeter walls with wide opposing doors (>= 2.2 m wide) so zero dead ends
            AdobeWall(c, home, name + "_W1", new Vector3(cx - hw, gy, cz - hd * 0.58f), new Vector3(t, h, hd * 0.72f), seed + 1);
            AdobeWall(c, home, name + "_W2", new Vector3(cx - hw, gy, cz + hd * 0.58f), new Vector3(t, h, hd * 0.72f), seed + 2);
            AdobeWall(c, home, name + "_E1", new Vector3(cx + hw, gy, cz - hd * 0.58f), new Vector3(t, h, hd * 0.72f), seed + 3);
            AdobeWall(c, home, name + "_E2", new Vector3(cx + hw, gy, cz + hd * 0.58f), new Vector3(t, h, hd * 0.72f), seed + 4);
            AdobeWall(c, home, name + "_S", new Vector3(cx, gy, cz - hd), new Vector3(w, h, t), seed + 5);
            AdobeWall(c, home, name + "_N", new Vector3(cx, gy, cz + hd), new Vector3(w, h, t), seed + 6);

            // Flat walkable mud-brick roof slab
            c.Solid(home, name + "_Roof", new Vector3(cx, DesertPlan.RoofY - 0.18f, cz), new Vector3(w + 0.3f, 0.36f, d + 0.3f), SurfaceType.Concrete, DesertMat.AdobePlaster);
            // Stepped worn parapets (1.1 m crouch cover, flat vernacular profile)
            AdobeWall(c, home, name + "_ParN", new Vector3(cx, DesertPlan.RoofY, cz + hd), new Vector3(w, 1.1f, 0.38f), seed + 7);
            AdobeWall(c, home, name + "_ParS", new Vector3(cx, DesertPlan.RoofY, cz - hd), new Vector3(w * 0.78f, 1.05f, 0.38f), seed + 8);
            AdobeWall(c, home, name + "_ParE", new Vector3(cx + hw, DesertPlan.RoofY, cz), new Vector3(0.38f, 1.1f, d * 0.7f), seed + 9);
            AdobeWall(c, home, name + "_ParW", new Vector3(cx - hw, DesertPlan.RoofY, cz), new Vector3(0.38f, 0.95f, d * 0.7f), seed + 10);

            // Protruding timber roof joists (authentic mud-brick detail)
            var joist = DesertMeshes.Cylinder(0.10f, 0.09f, 0.9f, 6);
            for (float jz = -hd + 1.2f; jz <= hd - 1.1f; jz += 1.6f)
            {
                c.Draw(DesertMat.Timber, joist, Matrix4x4.TRS(new Vector3(cx + hw + 0.05f, DesertPlan.RoofY - 0.36f, cz + jz), Quaternion.Euler(0f, 0f, -90f), Vector3.one));
                c.Draw(DesertMat.Timber, joist, Matrix4x4.TRS(new Vector3(cx - hw - 0.05f, DesertPlan.RoofY - 0.36f, cz + jz), Quaternion.Euler(0f, 0f, 90f), Vector3.one));
            }

            if (stair)
            {
                float sx = cx + (cx < -25f ? hw + 1.2f : -hw - 1.2f);
                DesertStair(c, home, name + "_Stair", new Vector3(sx, gy, cz - hd + 0.5f), new Vector3(sx, DesertPlan.RoofY, cz + 1.2f), 1.65f);
            }
        }

        private static void BuildMarketStreet(DesertContext c, Transform home)
        {
            var cloths = DesertContext.Child(home, "Cloth");
            DesertMat[] palette = { DesertMat.ClothOchre, DesertMat.ClothCream, DesertMat.ClothIndigo };
            var strip = DesertMeshes.ClothStrip(8.4f, 4.6f, 0.42f, "MarketCanopy");

            // Overhead striped sagging woven cloth canopies supported by buried timber poles
            for (int i = 0; i < 6; i++)
            {
                float z = -12.5f + i * 5.0f;
                float gy = DesertPlan.GroundY(-24f, z);
                // Timber corner posts buried 0.45 m
                foreach (float side in new[] { -4.1f, 4.1f })
                {
                    Vector3 pp = new Vector3(-24f + side, gy - 0.45f, z);
                    c.Draw(DesertMat.Timber, DesertMeshes.Cylinder(0.11f, 0.09f, 4.05f, 6), Matrix4x4.TRS(pp, Quaternion.identity, Vector3.one));
                }
                var go = new GameObject("MarketCloth_" + i);
                go.transform.SetParent(cloths, false);
                go.transform.SetPositionAndRotation(new Vector3(-24f, gy + 3.45f + (i % 2) * 0.14f, z), Quaternion.Euler(0f, (i % 2 == 0 ? 1.5f : -2f), 0f));
                go.AddComponent<MeshFilter>().sharedMesh = strip;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = c.Mat(palette[i % palette.Length]);
                MarketCloths.Add(go.transform);
            }

            // Wooden stalls & crates along both sides of the market street (walkable center >= 4.2 m clear)
            for (int i = 0; i < 5; i++)
            {
                float z = -11f + i * 5.5f;
                float x = (i % 2 == 0) ? -27.2f : -20.8f;
                float gy = DesertPlan.GroundY(x, z);
                var at = new Vector3(x, gy + 0.48f, z);
                c.Solid(home, "Stall_" + i, at, new Vector3(1.5f, 1.0f, 2.8f), SurfaceType.Wood, null);
                c.Draw(DesertMat.Timber, DesertMeshes.WornBlock(new Vector3(1.55f, 1.02f, 2.85f), 0.04f, 260 + i), Matrix4x4.TRS(at, Quaternion.identity, Vector3.one));
                // Draped awning cloth cap over stall
                c.Draw(palette[(i + 1) % palette.Length], DesertMeshes.Box(new Vector3(1.65f, 0.08f, 2.95f), at),
                    Matrix4x4.TRS(at + Vector3.up * 0.56f, Quaternion.identity, Vector3.one));
            }
        }

        private static void BuildWaterTower(DesertContext c, Transform home)
        {
            float x = -20f, z = 18f, gy = DesertPlan.GroundY(x, z), deck = DesertPlan.WaterTowerDeckY;
            // 4 concrete footings + cross-braced industrial steel legs
            float spread = 2.6f;
            Vector3[] corners =
            {
                new Vector3(x - spread, gy, z - spread), new Vector3(x + spread, gy, z - spread),
                new Vector3(x - spread, gy, z + spread), new Vector3(x + spread, gy, z + spread),
            };
            for (int i = 0; i < 4; i++)
            {
                c.Solid(home, "WT_Foot_" + i, corners[i] + Vector3.up * 0.25f, new Vector3(0.95f, 1.1f, 0.95f), SurfaceType.Concrete, DesertMat.Concrete);
                c.Draw(DesertMat.SteelRust, DesertMeshes.Box(new Vector3(0.28f, 11.4f, 0.28f), corners[i]),
                    Matrix4x4.TRS(corners[i] + Vector3.up * 6.0f, Quaternion.identity, Vector3.one));
            }
            // Horizontal steel cross-ties
            for (float h = 2.8f; h <= 9.2f; h += 3.2f)
            {
                c.Draw(DesertMat.SteelDark, DesertMeshes.Box(new Vector3(spread * 2f, 0.16f, 0.16f), new Vector3(x, h, z)), Matrix4x4.TRS(new Vector3(x, h, z - spread), Quaternion.identity, Vector3.one));
                c.Draw(DesertMat.SteelDark, DesertMeshes.Box(new Vector3(spread * 2f, 0.16f, 0.16f), new Vector3(x, h, z)), Matrix4x4.TRS(new Vector3(x, h, z + spread), Quaternion.identity, Vector3.one));
                c.Draw(DesertMat.SteelDark, DesertMeshes.Box(new Vector3(0.16f, 0.16f, spread * 2f), new Vector3(x, h, z)), Matrix4x4.TRS(new Vector3(x - spread, h, z), Quaternion.identity, Vector3.one));
                c.Draw(DesertMat.SteelDark, DesertMeshes.Box(new Vector3(0.16f, 0.16f, spread * 2f), new Vector3(x, h, z)), Matrix4x4.TRS(new Vector3(x + spread, h, z), Quaternion.identity, Vector3.one));
            }
            // Walkable metal observation catwalk at y = 5.2 m + stair + rail
            c.Solid(home, "WT_Deck", new Vector3(x, deck - 0.15f, z), new Vector3(6.4f, 0.30f, 6.4f), SurfaceType.Metal, DesertMat.SteelRust);
            c.Solid(home, "WT_Rail_E", new Vector3(x + 3.05f, deck + 0.55f, z), new Vector3(0.18f, 1.1f, 6.0f), SurfaceType.Metal, DesertMat.SteelDark);
            c.Solid(home, "WT_Rail_W", new Vector3(x - 3.05f, deck + 0.55f, z), new Vector3(0.18f, 1.1f, 6.0f), SurfaceType.Metal, DesertMat.SteelDark);
            DesertStair(c, home, "WT_Stair", new Vector3(x, gy, z + 9.2f), new Vector3(x, deck, z + 3.1f), 1.65f);

            // Riveted cylindrical steel water tank (y = 11.4..15.4 m) with conical industrial cap
            c.Draw(DesertMat.OilTank, DesertMeshes.Cylinder(3.1f, 3.1f, 4.0f, 14), Matrix4x4.TRS(new Vector3(x, 11.4f, z), Quaternion.identity, Vector3.one));
            c.Draw(DesertMat.SteelRust, DesertMeshes.Cylinder(3.25f, 0.25f, 1.3f, 14), Matrix4x4.TRS(new Vector3(x, 15.4f, z), Quaternion.identity, Vector3.one));
        }

        private static void AdobeWall(DesertContext c, Transform home, string name, Vector3 baseAt, Vector3 size, int seed)
        {
            Vector3 at = baseAt + Vector3.up * (size.y * 0.5f - 0.25f);
            Vector3 full = new Vector3(size.x, size.y + 0.5f, size.z);
            c.Solid(home, name, at, full, SurfaceType.Concrete, null);
            c.Draw(seed % 2 == 0 ? DesertMat.AdobeWall : DesertMat.AdobePlaster, DesertMeshes.WornBlock(full, 0.08f, seed), Matrix4x4.TRS(at, Quaternion.identity, Vector3.one));
        }

        private static void DesertStair(DesertContext c, Transform home, string name, Vector3 foot, Vector3 head, float width)
        {
            Vector3 run = head - foot, flat = new Vector3(run.x, 0f, run.z);
            float len = run.magnitude;
            var turn = Quaternion.LookRotation(run.normalized, Vector3.Cross(run, Vector3.Cross(Vector3.up, run)).normalized);
            Vector3 mid = (foot + head) * 0.5f - turn * Vector3.up * 0.16f;
            c.Solid(home, name, mid, new Vector3(width, 0.32f, len), turn, SurfaceType.Concrete, null);
            int n = Mathf.Max(4, Mathf.RoundToInt(Mathf.Abs(run.y) / 0.20f));
            float going = flat.magnitude / n, rise = run.y / n;
            var level = Quaternion.LookRotation(flat.normalized);
            var step = DesertMeshes.Box(new Vector3(width, Mathf.Abs(rise) + 0.06f, going + 0.04f), foot);
            for (int i = 0; i < n; i++)
                c.Draw(DesertMat.AdobeDark, step, Matrix4x4.TRS(foot + flat.normalized * (going * (i + 0.5f)) + Vector3.up * (rise * (i + 0.5f) - 0.04f), level, Vector3.one));
        }
    }
}
