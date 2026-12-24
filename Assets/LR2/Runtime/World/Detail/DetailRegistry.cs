using System;
using System.Collections.Generic;

namespace LR2.World.Detail
{
    /// <summary>All families. Nobody but the owner of the core changes this file.</summary>
    public static class DetailRegistry
    {
        public static readonly IDetailFamily[] All =
        {
            new DetailOpenings(), new DetailRoofs(), new DetailServices(), new DetailContainers(), new DetailBarriers(), new DetailCrates(),
            new DetailMachines(), new DetailShelters(), new DetailStairs(), new DetailRails(), new DetailGround(), new DetailModels(), new DetailWrecks()
        };

        /// <summary>One host drawn by one family.</summary>
        public sealed class Drawing
        {
            public IDetailFamily Family;
            public DetailHost Host;
            /// <summary>The hosts that show this drawing: one, or all with the same share key.</summary>
            public readonly List<DetailHost> Shown = new List<DetailHost>(1);
            public int Key;
            public DetailLod Lod;
            public List<DetailSink.Piece> Pieces;
            /// <summary>Nothing came of it.</summary>
            public bool Empty;
            /// <summary>The box of what was drawn, host space.</summary>
            public UnityEngine.Vector3 Low, High;
        }

        /// <summary>What is to be drawn on a map, in a fixed order; <see cref="Draw"/> each on any thread.</summary>
        public static List<Drawing> Plan(DetailMap map, IReadOnlyList<IDetailFamily> families)
        {
            var all = new List<Drawing>();
            var shared = new Dictionary<int, List<Drawing>>();
            foreach (var f in families)
            {
                shared.Clear();
                foreach (var h in map.Hosts)
                {
                    if (!f.Takes(h, map)) continue;
                    int key = f.Share(h);
                    if (key == 0) { var d = new Drawing { Family = f, Host = h, Lod = DetailLod.Cell }; d.Shown.Add(h); all.Add(d); continue; }
                    if (!shared.TryGetValue(key, out var same)) shared[key] = same = new List<Drawing>(1);
                    // things of one key must be equally large; one that is not gets a mesh of its own
                    var s = same.Find(d => (d.Host.Size - h.Size).magnitude <= 0.02f);
                    if (s == null)
                    {
                        var c = h.Copy();
                        c.Seed = DetailRng.Hash(key, 77);
                        s = new Drawing { Family = f, Host = c, Key = key, Lod = DetailLod.For(h.Size.magnitude * 0.5f) };
                        same.Add(s);
                        all.Add(s);
                    }
                    s.Shown.Add(h);
                }
            }
            return all;
        }

        public static void Draw(Drawing d, DetailMap map)
        {
            var s = new DetailSink();
            s.Start(d.Host, d.Family.Id, d.Lod);
            d.Family.Draw(d.Host, d.Key == 0 ? map : null, s);
            s.End();
            d.Pieces = s.Pieces;
        }

        /// <summary>Things that open cell by cell or bend keep their own look; only parts may be added to them. Concrete blocks may be
        /// replaced although they can open: the core gives the old look back when that happens.</summary>
        public static bool MayReplace(DetailHost h) => (!h.Breakable || h.Kind == HostKind.Block) && h.Kind != HostKind.Wall && h.Kind != HostKind.OuterWall && h.Kind != HostKind.Rail && h.Kind != HostKind.Parapet
                                                       && h.Kind != HostKind.Baffle && h.Kind != HostKind.Trench && h.Kind != HostKind.Panel && h.Kind != HostKind.Fence;
    }
}
