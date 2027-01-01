using System.Collections.Generic;
using LR2.Combat;
using UnityEngine;

namespace LR2.World.Desert
{
    /// <summary>
    /// The east of the map: a war-torn oil installation held by soldiers. This file only calls the parts: OilWells (pump jacks,
    /// rig), OilPlant (tank farm, pipes, trailers), OilHouses (workshop, pump house, cabins, containers), OilArmy (checkpoint,
    /// nests, camp, wrecks, mast); DesertOilKit draws and merges. The culvert bridge is here as before.
    /// </summary>
    public static class DesertOilField
    {
        public static readonly List<Transform> PumpBeams = new List<Transform>();
        public static Transform MastBoom;

        public static void Build(DesertContext c)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            PumpBeams.Clear();
            MastBoom = null;
            OilEmit.Triangles = OilEmit.Renderers = 0;
            BuildCulvertBridge(c, DesertContext.Child(c.Structures, "CulvertBridge"));

            var site = new OilSite(c, DesertContext.Child(c.Structures, "OilSite"));
            OilWells.Build(site);
            OilPlant.Build(site);
            OilHouses.Build(site);
            OilArmy.Build(site);
            site.Draw();
            OilDrums.Build(site);
            s_site = site;
            Debug.Log($"[LR2] DESERT oil field placed in {clock.ElapsedMilliseconds} ms");
        }

        private static OilSite s_site;

        public static void Abort() => s_site = null;

        public static void Finish()
        {
            if (s_site == null) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            s_site.Finish();
            s_site = null;
            Debug.Log($"[LR2] DESERT oil field: {OilEmit.Triangles} tris, {OilEmit.Renderers} renderers, made in {clock.ElapsedMilliseconds} ms after the rest");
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
    }
}
