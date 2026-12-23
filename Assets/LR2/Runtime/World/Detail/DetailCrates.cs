using System;
using UnityEngine;
using Faces = LR2.World.Detail.DetailKit.Faces;

namespace LR2.World.Detail
{
    /// <summary>
    /// Wooden crates and goods on pallets. A crate is a case of single boards on battens over a dark inside, in six makes: painted army
    /// case with rope handles, raw case with braces, hinged chest with irons, broken raw case, banded case, braced painted case.
    /// </summary>
    internal sealed partial class DetailCrates : DetailFamily
    {
        public override string Id => "crates";
        public override int Budget => 112000;

        private static bool Goods(DetailHost h) => h.Kind == HostKind.Rack && h.Name.StartsWith("Goods", StringComparison.Ordinal);
        public override bool Takes(DetailHost h, DetailMap map) => h.Kind == HostKind.Crate && h.Materials.Length >= 3 || Goods(h) && h.Materials.Length >= 2 || Spool(h);
        // the spool keeps its own look, the rest is drawn anew
        public override bool Replaces(DetailHost h) => h.Kind != HostKind.Other;

        // which make: four painted ones to two raw ones, as the maps look now
        private const int Makes = 6;
        private static int Cm(float v) => Mathf.RoundToInt(v * 100f);
        public override int Share(DetailHost h)
        {
            if (Spool(h)) return 0;
            int size = ((Cm(h.Size.x) * 301 + Cm(h.Size.y)) * 301 + Cm(h.Size.z)) * 8;
            return Goods(h) ? size + ((h.Seed & 1) == 0 ? 7 : 0) : size + 1 + (int)((uint)h.Seed % Makes);
        }

        public override void Draw(DetailHost h, DetailMap map, DetailSink s)
        {
            if (Spool(h)) { SpoolOn(h, s); return; }
            if (Goods(h)) { Load(h, s); return; }
            // the make is not in the seed of a shared drawing: the key gives it back through its own hash
            int make = 0, key = Share(h) - 1 - (int)((uint)h.Seed % Makes);
            for (int i = 0; i < Makes; i++) if (DetailRng.Hash(key + 1 + i, 77) == h.Seed) make = i;
            Case(h, s, make);
        }

        // ------------------------------------------------------------------------------------------------ crates
    }
}
