using System.Collections.Generic;
using LR2.Combat;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.Desert
{
    /// <summary>
    /// East &amp; Center landmarks: Wadi Culvert Bridge (passable tunnel under road deck), Guyed Lattice Radio Mast,
    /// 3 Nodding-Donkey Pumpjacks (walking beams registered for <see cref="DesertMotion"/>), 3 Oil Storage Tanks (1 burning),
    /// gathering pipelines with crossover bridges, and 4 burnt vehicles with fuelScorch decals.
    /// </summary>
    public static class DesertOilField
    {
        public static readonly List<Transform> PumpBeams = new List<Transform>();
        public static Transform MastBoom;

        public static void Build(DesertContext c)
        {
            PumpBeams.Clear();
            MastBoom = null;
            BuildCulvertBridge(c, DesertContext.Child(c.Structures, "CulvertBridge"));
            BuildRadioMast(c, DesertContext.Child(c.Structures, "RadioMast"));
            BuildPumpjacks(c, DesertContext.Child(c.Structures, "Pumpjacks"));
            BuildTankCompound(c, DesertContext.Child(c.Structures, "OilTanks"));
            BuildBurntVehicles(c, DesertContext.Child(c.Props, "BurntVehicles"));
        }

        private static void BuildCulvertBridge(DesertContext c, Transform home)
        {
            float cy = DesertPlan.CulvertTopY;
            // Side piers leaving a wide walkable tunnel underneath along the wadi bed (-2.2 m)
            c.Solid(home, "Culvert_Pier_W", new Vector3(-6.4f, -1.0f, 1f), new Vector3(3.2f, 2.8f, 6.8f), SurfaceType.Concrete, DesertMat.Concrete);
            c.Solid(home, "Culvert_Pier_E", new Vector3(3.6f, -1.0f, 1f), new Vector3(3.2f, 2.8f, 6.8f), SurfaceType.Concrete, DesertMat.Concrete);
            c.Solid(home, "Culvert_Deck", new Vector3(-1.4f, cy - 0.25f, 1f), new Vector3(13.2f, 0.5f, 6.8f), SurfaceType.Concrete, DesertMat.AsphaltWorn);
            // Low concrete jersey parapets (1.05 m crouch cover)
            c.Solid(home, "Culvert_Par_S", new Vector3(-1.4f, cy + 0.52f, -2.1f), new Vector3(11.6f, 1.05f, 0.48f), SurfaceType.Concrete, DesertMat.Concrete);
            c.Solid(home, "Culvert_Par_N", new Vector3(-1.4f, cy + 0.52f, 4.1f), new Vector3(11.6f, 1.05f, 0.48f), SurfaceType.Concrete, DesertMat.Concrete);
            // Approach ramps into banks
            c.Solid(home, "Culvert_Ramp_W", new Vector3(-9.6f, 0.22f, 1f), new Vector3(4.0f, 0.36f, 6.0f), Quaternion.Euler(0f, 0f, 4f), SurfaceType.Concrete, DesertMat.AsphaltWorn, false);
            c.Solid(home, "Culvert_Ramp_E", new Vector3(6.8f, 0.22f, 1f), new Vector3(4.0f, 0.36f, 6.0f), Quaternion.Euler(0f, 0f, -4f), SurfaceType.Concrete, DesertMat.AsphaltWorn, false);
        }

        private static void BuildRadioMast(DesertContext c, Transform home)
        {
            float x = 18f, z = -18f, gy = DesertPlan.GroundY(x, z);
            // Concrete mast pad buried into sand
            c.Solid(home, "Mast_Pad", new Vector3(x, gy - 0.1f, z), new Vector3(3.2f, 0.8f, 3.2f), SurfaceType.Concrete, DesertMat.Concrete);
            // 28 m open steel lattice truss (4 corner legs + horizontal struts every 4 m)
            float hw = 0.72f;
            for (int i = 0; i < 4; i++)
            {
                float sx = (i & 1) == 0 ? -hw : hw, sz = (i & 2) == 0 ? -hw : hw;
                c.Draw(DesertMat.SteelRust, DesertMeshes.Box(new Vector3(0.16f, 28f, 0.16f), new Vector3(x, 14f, z)),
                    Matrix4x4.TRS(new Vector3(x + sx, gy + 14f, z + sz), Quaternion.identity, Vector3.one));
            }
            for (float h = 3.5f; h <= 27f; h += 3.5f)
            {
                c.Draw(DesertMat.SteelDark, DesertMeshes.Box(new Vector3(hw * 2f, 0.10f, 0.10f), new Vector3(x, h, z)), Matrix4x4.TRS(new Vector3(x, h, z - hw), Quaternion.identity, Vector3.one));
                c.Draw(DesertMat.SteelDark, DesertMeshes.Box(new Vector3(hw * 2f, 0.10f, 0.10f), new Vector3(x, h, z)), Matrix4x4.TRS(new Vector3(x, h, z + hw), Quaternion.identity, Vector3.one));
                c.Draw(DesertMat.SteelDark, DesertMeshes.Box(new Vector3(0.10f, 0.10f, hw * 2f), new Vector3(x, h, z)), Matrix4x4.TRS(new Vector3(x - hw, h, z), Quaternion.identity, Vector3.one));
                c.Draw(DesertMat.SteelDark, DesertMeshes.Box(new Vector3(0.10f, 0.10f, hw * 2f), new Vector3(x, h, z)), Matrix4x4.TRS(new Vector3(x + hw, h, z), Quaternion.identity, Vector3.one));
            }
            // Guy wires anchored to concrete blocks
            for (int g = 0; g < 3; g++)
            {
                float a = g * 120f * Mathf.Deg2Rad;
                Vector3 anchor = new Vector3(x + Mathf.Cos(a) * 9.5f, gy - 0.1f, z + Mathf.Sin(a) * 9.5f);
                anchor.y = DesertPlan.GroundY(anchor.x, anchor.z);
                c.Solid(home, "GuyAnchor_" + g, anchor + Vector3.up * 0.25f, new Vector3(1.0f, 0.8f, 1.0f), SurfaceType.Concrete, DesertMat.Concrete);
                Vector3 top = new Vector3(x, gy + 21f, z);
                Vector3 d = top - anchor;
                c.Draw(DesertMat.SteelDark, DesertMeshes.Cylinder(0.035f, 0.035f, d.magnitude, 4), Matrix4x4.TRS(anchor, Quaternion.FromToRotation(Vector3.up, d.normalized), Vector3.one));
            }
            // Corrugated radio comms shack beside mast
            c.Solid(home, "CommsShack", new Vector3(x - 3.6f, gy + 1.45f, z - 2.6f), new Vector3(3.6f, 2.9f, 4.4f), SurfaceType.Metal, DesertMat.Corrugated);

            // Detachable upper auxiliary comms boom (dropped by DesertSandstorm event)
            var boom = c.Solid(home, "Event_MastBoom", DesertPlan.MastBoomStart, new Vector3(0.85f, 0.85f, 6.2f), Quaternion.Euler(14f, -35f, 0f), SurfaceType.Metal, DesertMat.SteelRust, true);
            MastBoom = boom.transform;
        }

        private static void BuildPumpjacks(DesertContext c, Transform home)
        {
            var motion = DesertContext.Child(home, "Motion");
            Vector3[] places = { new Vector3(17f, 0f, -2f), new Vector3(35f, 0f, -12f), new Vector3(21f, 0f, 14f) };
            float[] yaws = { 18f, -12f, 165f };
            for (int i = 0; i < places.Length; i++)
            {
                float x = places[i].x, z = places[i].z, gy = DesertPlan.GroundY(x, z);
                var q = Quaternion.Euler(0f, yaws[i], 0f);
                Vector3 p = new Vector3(x, gy, z);
                // Concrete base pad + solid engine box + A-frame Samson post
                c.Solid(home, "PumpPad_" + i, p + Vector3.up * 0.1f, new Vector3(3.2f, 0.6f, 6.2f), q, SurfaceType.Concrete, DesertMat.Concrete);
                c.Solid(home, "PumpEngine_" + i, p + q * new Vector3(0f, 0.95f, -1.8f), new Vector3(1.5f, 1.5f, 1.9f), q, SurfaceType.Metal, DesertMat.SteelDark);
                c.Draw(DesertMat.SteelRust, DesertMeshes.Box(new Vector3(0.45f, 3.6f, 0.45f), p), Matrix4x4.TRS(p + q * new Vector3(-0.45f, 1.9f, 0.4f), q * Quaternion.Euler(12f, 0f, 0f), Vector3.one));
                c.Draw(DesertMat.SteelRust, DesertMeshes.Box(new Vector3(0.45f, 3.6f, 0.45f), p), Matrix4x4.TRS(p + q * new Vector3(0.45f, 1.9f, 0.4f), q * Quaternion.Euler(-12f, 0f, 0f), Vector3.one));
                // Animated walking beam + horsehead
                var beam = new GameObject("PumpBeam_" + i);
                beam.transform.SetParent(motion, false);
                beam.transform.SetPositionAndRotation(p + q * new Vector3(0f, 3.7f, 0.4f), q);
                var bMesh = DesertMeshes.Box(new Vector3(0.48f, 0.55f, 5.4f), Vector3.zero);
                var bm = beam.AddComponent<MeshFilter>(); bm.sharedMesh = bMesh;
                beam.AddComponent<MeshRenderer>().sharedMaterial = c.Mat(DesertMat.SteelRust);
                var head = new GameObject("Horsehead");
                head.transform.SetParent(beam.transform, false);
                head.transform.localPosition = new Vector3(0f, -0.35f, 2.75f);
                head.AddComponent<MeshFilter>().sharedMesh = DesertMeshes.Box(new Vector3(0.62f, 1.55f, 0.72f), Vector3.zero);
                head.AddComponent<MeshRenderer>().sharedMaterial = c.Mat(DesertMat.SteelDark);
                PumpBeams.Add(beam.transform);
            }
        }

        private static void BuildTankCompound(DesertContext c, Transform home)
        {
            float gy = DesertPlan.GroundY(34f, 18f);
            // Low concrete bund containment wall (1.1 m crouch cover)
            c.Solid(home, "Bund_W", new Vector3(28.5f, gy + 0.45f, 18f), new Vector3(0.55f, 1.15f, 16f), SurfaceType.Concrete, DesertMat.Concrete);
            c.Solid(home, "Bund_S", new Vector3(34.5f, gy + 0.45f, 10.2f), new Vector3(12f, 1.15f, 0.55f), SurfaceType.Concrete, DesertMat.Concrete);

            Vector3[] tanks = { new Vector3(33f, gy, 15f), new Vector3(33f, gy, 22f), new Vector3(39.5f, gy, 18.5f) };
            for (int i = 0; i < tanks.Length; i++)
            {
                float h = i == 0 ? 5.8f : 6.4f, r = 2.6f;
                c.Solid(home, "OilTank_" + i, tanks[i] + Vector3.up * (h * 0.5f - 0.2f), new Vector3(r * 1.8f, h, r * 1.8f), SurfaceType.Metal, null);
                c.Draw(i == 0 ? DesertMat.BurntMetal : DesertMat.OilTank, DesertMeshes.Cylinder(r, r, h, 14), Matrix4x4.TRS(tanks[i] - Vector3.up * 0.4f, Quaternion.identity, Vector3.one));
            }
            // Gathering pipelines on sleepers + stepped crossover bridge
            c.Solid(home, "Pipeline_A", new Vector3(23f, gy + 0.35f, 4f), new Vector3(18f, 0.55f, 0.55f), SurfaceType.Metal, DesertMat.SteelRust);
            c.Solid(home, "PipeCross_A", new Vector3(26f, gy + 0.85f, 4f), new Vector3(2.2f, 0.32f, 3.2f), SurfaceType.Metal, DesertMat.SteelDark);

            // Burning oil tank top fire + tall black smoke plume
            var fireGo = DesertContext.Child(home, "TankFire").gameObject;
            fireGo.AddComponent<DesertTankFire>().at = tanks[0] + Vector3.up * 5.6f;
        }

        private static void BuildBurntVehicles(DesertContext c, Transform home)
        {
            var lib = LR2FxLibrary.Instance;
            void Wreck(string name, Vector3 pos, float yaw, float roll, Vector3 sz)
            {
                pos.y = DesertPlan.GroundY(pos.x, pos.z);
                var q = Quaternion.Euler(0f, yaw, roll);
                var at = pos + Vector3.up * (sz.y * 0.42f);
                c.Solid(home, name, at, sz, q, SurfaceType.Metal, null);
                c.Draw(DesertMat.BurntMetal, DesertMeshes.WornBlock(sz, 0.08f, name.GetHashCode()), Matrix4x4.TRS(at, q, Vector3.one));
                // Cab hood silhouette
                c.Draw(DesertMat.SteelRust, DesertMeshes.WornBlock(new Vector3(sz.x * 0.9f, sz.y * 0.65f, sz.z * 0.42f), 0.05f, name.GetHashCode() + 7),
                    Matrix4x4.TRS(at + q * new Vector3(0f, sz.y * 0.52f, sz.z * 0.08f), q, Vector3.one));
                // Wheels sunk in sand
                var tyre = DesertMeshes.Cylinder(0.42f, 0.42f, 0.28f, 8);
                foreach (float sx in new[] { -sz.x * 0.48f, sz.x * 0.48f })
                    foreach (float szz in new[] { -sz.z * 0.34f, sz.z * 0.34f })
                        c.Draw(DesertMat.Rubber, tyre, Matrix4x4.TRS(pos + q * new Vector3(sx, 0.32f, szz), q * Quaternion.Euler(0f, 0f, 90f), Vector3.one));
                if (lib != null && lib.fuelScorch != null)
                {
                    var sc = new GameObject(name + "_Scorch");
                    sc.transform.SetParent(home, false);
                    sc.transform.SetPositionAndRotation(pos + Vector3.up * 0.22f, Quaternion.Euler(90f, yaw, 0f));
                    var dp = sc.AddComponent<DecalProjector>();
                    dp.material = lib.fuelScorch;
                    dp.size = new Vector3(sz.z * 1.45f, sz.z * 1.45f, 0.8f);
                }
            }
            Wreck("BurntPickup_Culvert", new Vector3(-2.0f, 0f, 1.0f), 74f, 0f, new Vector3(2.0f, 1.1f, 4.4f));
            Wreck("BurntTanker_Oil", new Vector3(25.2f, 0f, -4.5f), -18f, 22f, new Vector3(2.4f, 1.8f, 6.2f));
            Wreck("BurntTruck_South", new Vector3(30.5f, 0f, -24.5f), 28f, 0f, new Vector3(2.3f, 1.7f, 5.4f));
            Wreck("BurntSedan_North", new Vector3(21.2f, 0f, 18.0f), 142f, -6f, new Vector3(1.85f, 1.0f, 4.1f));
        }
    }
}
