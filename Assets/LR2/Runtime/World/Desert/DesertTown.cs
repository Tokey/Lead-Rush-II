using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace LR2.World.Desert
{
    /// <summary>
    /// West lane: a small war-worn mud-brick town. Ten houses (two of them two-storey), two shelled ruins, a workshop, an inn,
    /// courts with arched gates, a market under torn cloth and the steel water tower. NO mosque or dome shapes anywhere.
    /// The pieces are in DesertTownKit (meshes), Walls, Houses, Props and Sites.
    /// </summary>
    public static class DesertTown
    {
        public static readonly List<Transform> MarketCloths = new List<Transform>();

        public static void Build(DesertContext c)
        {
            var clock = Stopwatch.StartNew();
            MarketCloths.Clear();
            var town = DesertContext.Child(c.Structures, "MudBrickTown");
            var k = new TownKit(c, town);

            TownBuild.HouseSouthWest(k, c.Rng("town sw"));
            TownBuild.HouseNorthWest(k, c.Rng("town nw"));
            TownBuild.Shop(k, c.Rng("town shop"));
            TownBuild.HouseNorthEast(k, c.Rng("town ne"));
            TownBuild.Inn(k, c.Rng("town inn"));
            TownBuild.Cottage(k, c.Rng("town cottage"));
            TownBuild.Store(k, c.Rng("town store"));
            TownBuild.Workshop(k, c.Rng("town workshop"));
            TownBuild.Ruin(k, c.Rng("town ruin south"), -46.5f, -39.8f, -38f, -30.5f);
            TownBuild.Ruin(k, c.Rng("town ruin north"), -46.8f, -39.6f, 24f, 32.5f);
            TownBuild.Courts(k, c.Rng("town courts"));
            TownBuild.Market(k, c.Rng("town market"), MarketCloths);
            TownBuild.WaterTower(k, c.Rng("town tower"));
            TownBuild.Lines(k, c.Rng("town lines"));

            k.Flush();
            Debug.Log($"[LR2] DESERT town: built in {clock.ElapsedMilliseconds} ms, {k.BigTris} big + {k.SmallTris} small tris, {k.Renderers} renderers");
        }
    }
}
