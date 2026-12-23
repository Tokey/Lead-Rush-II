using System;
using UnityEngine;
using Faces = LR2.World.Detail.DetailKit.Faces;

namespace LR2.World.Detail
{
    /// <summary>
    /// Generators, consoles, the AC unit, desks, lockers, chairs, benches, racks, supply stations. Every part lies on or outside the old
    /// faces, because the old mesh stays as the caster and would lay its shadow on anything behind them.
    /// </summary>
    internal sealed partial class DetailMachines : DetailFamily
    {
        public override string Id => "machines";
        public override int Budget => 84000;

        private enum What { None, Generator, Console, Cooler, Desk, Lockers, Chair, Bench, Lantern, Station, Upright, Shelf }
        private static bool Is(DetailHost h, string name) => h.Name.StartsWith(name, StringComparison.Ordinal);
        private static What Of(DetailHost h)
        {
            if (h.Kind == HostKind.Station) return What.Station;
            if (h.Kind == HostKind.Rack) return Is(h, "Upright") ? What.Upright : Is(h, "Shelf") ? What.Shelf : What.None;
            if (h.Materials.Length == 0) return What.None;
            if (h.Kind == HostKind.Machine) return Is(h, "Generator") ? What.Generator : Is(h, "ControlConsole") ? What.Console : Is(h, "ACUnit") ? What.Cooler : What.None;
            if (h.Kind != HostKind.Furniture || h.Breakable) return What.None;
            if (Is(h, "Desk")) return What.Desk;
            if (Is(h, "Lockers")) return What.Lockers;
            if (Is(h, "SM_Chair") && h.Size.y > 0.6f) return What.Chair;
            if (Is(h, "Workbench")) return What.Bench;
            // the lamp post on the quay keeps its look: nothing here tells at which end of its box the post stands
            return Is(h, "SM_Lantern") && h.Size.y < 0.8f && h.Materials.Length >= 3 ? What.Lantern : What.None;
        }

        public override bool Takes(DetailHost h, DetailMap map) => Of(h) != What.None;
        public override bool Replaces(DetailHost h) => Of(h) != What.Upright;
        public override int Share(DetailHost h)
        {
            var w = Of(h);
            if (w == What.Upright || w == What.Shelf) return 0;
            int Cm(float v) => Mathf.RoundToInt(v * 100f);
            int make = w == What.Generator ? GeneratorMake(h) : w == What.Console ? ConsoleMake(h) : w == What.Lockers || w == What.Desk || w == What.Chair ? h.Seed & 1 : w == What.Station && Is(h, "LR2_Grenade") ? 1 : 0;
            return (((Cm(h.Size.x) * 400 + Cm(h.Size.y)) * 400 + Cm(h.Size.z)) % 60000000) * 32 + (int)w * 2 + make;
        }

        public override void Draw(DetailHost h, DetailMap map, DetailSink s)
        {
            switch (Of(h))
            {
                case What.Generator: Generator(h, s); break;
                case What.Console: Console(h, s); break;
                case What.Cooler: Cooler(h, s); break;
                case What.Desk: Desk(h, s); break;
                case What.Lockers: Lockers(h, s); break;
                case What.Chair: Chairs(h, s); break;
                case What.Bench: Bench(h, s); break;
                case What.Lantern: Lantern(h, s); break;
                case What.Station: Station(h, s); break;
                case What.Upright: Upright(h, s); break;
                case What.Shelf: Shelf(h, s); break;
            }
        }

        private static readonly Quaternion Front = Quaternion.LookRotation(Vector3.back, Vector3.up), Rear = Quaternion.identity,
            East = Quaternion.LookRotation(Vector3.right, Vector3.up), West = Quaternion.LookRotation(Vector3.left, Vector3.up), Up = Quaternion.LookRotation(Vector3.up, Vector3.forward);
        private static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        /// <summary>Door hinge in few triangles: a pin with caps and one leaf.</summary>
        private static void Pin(DetailSink s, Vector3 at, Vector3 outward, float length, float d, float leaf = 0f, float side = 1f)
        {
            Vector3 a = Vector3.up * (length * 0.5f);
            DetailKit.Rod(s, at - a, at + a, d * 0.5f, true, 8);
            if (leaf > 0f) DetailKit.Box(s, at - outward * (d * 0.40f) + Vector3.Cross(Vector3.up, outward) * (side * leaf * 0.5f), V(leaf, length, d * 0.2f), Quaternion.LookRotation(outward, Vector3.up), 0f, Faces.Back);
        }
    }
}
