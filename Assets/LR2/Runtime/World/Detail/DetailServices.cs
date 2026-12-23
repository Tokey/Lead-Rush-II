using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>
    /// What runs along walls: conduits, boxes, vents, cables to the lamps, the lamps themselves. Lamps share a few meshes and carry them
    /// along when they are shot off; everything on a wall is drawn for its first part and held by the parts behind it; what hangs under a
    /// roof is drawn for the floor, as in <see cref="DetailRoofs"/>.
    /// </summary>
    internal sealed partial class DetailServices : DetailFamily
    {
        public override string Id => "services";
        public override int Budget => 114800;

        private static bool Has(string s, string part) => s.IndexOf(part, StringComparison.Ordinal) >= 0;
        private static bool WallLamp(DetailHost h) => h.Kind == HostKind.Lamp && h.Name == "Body" && Has(h.Path, "/Lamp_Wall_");
        private static bool TubeLamp(DetailHost h) => h.Kind == HostKind.Lamp && h.Name == "Body" && Has(h.Path, "/Lamp_Tube_");
        private static bool Beacon(DetailHost h) => h.Kind == HostKind.Lamp && h.Name == "Base" && Has(h.Path, "/Lamp_Beacon_");
        private static bool Cord(DetailHost h) => h.Kind == HostKind.Lamp && h.Name == "Cord";
        private static bool LampPost(DetailHost h) => h.Kind == HostKind.Furniture && h.Name.StartsWith("SM_Lantern_Pole", StringComparison.Ordinal);

        public override bool Takes(DetailHost h, DetailMap map)
        {
            if (h.Kind == HostKind.Lamp) return WallLamp(h) || TubeLamp(h) || Beacon(h) || Cord(h);
            if (LampPost(h)) return true;
            if (h.Kind == HostKind.Wall && map.WallOf(h)?.Parts[0] == h) return true;
            if (h.Kind == HostKind.Roof || h.Kind == HostKind.Ground)
                foreach (var b in map.Buildings)
                    if (b.Roofs.Count > 0 && (h.Kind == HostKind.Roof ? DetailFalls.RoofOf(map, b) : DetailHouse.AnchorOf(map, b)) == h) return true;
            if (h.Kind == HostKind.Deck) return Hung(h, map).Count > 0;
            return CarriesLamp(h, map);
        }

        public override bool Replaces(DetailHost h) => LampPost(h);

        public override int Share(DetailHost h) => LampPost(h) ? 31 + (h.Centre.x > 0f ? 1 : 0) : WallLamp(h) ? 11 + (h.Seed & 1) : TubeLamp(h) ? 1 + (h.Seed & 3) : Beacon(h) ? 21 : 0;

        public override void Draw(DetailHost h, DetailMap map, DetailSink s)
        {
            if (LampPost(h)) { Post(s, h); return; }
            if (WallLamp(h)) { Flood(s, h.Seed); return; }
            if (TubeLamp(h)) { Fitting(s, h.Seed); return; }
            if (Beacon(h)) { Guard(s); return; }
            if (Cord(h)) { Rose(h, s); return; }
            if (h.Kind == HostKind.Deck) { foreach (var l in Hung(h, map)) Under(h, l, s); return; }
            foreach (var l in Lamps(h, map)) Feed(h, l, map, s);
            if (h.Kind == HostKind.Wall && map.WallOf(h).Parts[0] == h) { Side(map.WallOf(h), map, s); return; }
            foreach (var b in map.Buildings)
            {
                bool falls = h.Kind == HostKind.Roof;
                if (b.Roofs.Count == 0 || (falls ? DetailFalls.RoofOf(map, b) : DetailHouse.AnchorOf(map, b)) != h) continue;
                var c = DetailHouse.Of(map, b);
                if (c == null) continue;
                Overhead(new DetailWork(c, map, s, falls));
            }
            if (h.Kind == HostKind.Ground) Spans(h, map, s);
        }

        /// <summary>Tube lamps that hang on rods under this deck.</summary>
        private static List<DetailHost> Hung(DetailHost deck, DetailMap map)
        {
            var l = new List<DetailHost>();
            foreach (var lamp in map.Hosts) if (TubeLamp(lamp) && Over(deck, lamp)) l.Add(lamp);
            return l;
        }
        private static bool Over(DetailHost deck, DetailHost lamp)
        {
            Vector3 p = deck.Local(lamp.Centre); float up = -deck.Size.y * 0.5f - p.y;
            return up > 0.15f && up < 1.6f && Mathf.Abs(p.x) < deck.Size.x * 0.5f && Mathf.Abs(p.z) < deck.Size.z * 0.5f;
        }

        /// <summary>A thing that holds a wall lamp: the nearest one behind the lamp, so each lamp has one.</summary>
        private static bool CarriesLamp(DetailHost h, DetailMap map)
        {
            if (h.Kind != HostKind.Wall && h.Kind != HostKind.OuterWall && h.Kind != HostKind.Trench && h.Kind != HostKind.Container) return false;
            return Lamps(h, map).Count > 0;
        }
        private static List<DetailHost> Lamps(DetailHost h, DetailMap map)
        {
            var l = new List<DetailHost>();
            if (h.Kind != HostKind.Wall && h.Kind != HostKind.OuterWall && h.Kind != HostKind.Trench && h.Kind != HostKind.Container) return l;
            foreach (var lamp in map.Hosts)
            {
                if (!WallLamp(lamp) || (lamp.Centre - h.Centre).sqrMagnitude > h.Size.sqrMagnitude * 0.25f + 4f) continue;
                Vector3 behind = lamp.World(new Vector3(0f, -0.02f, -0.13f - 0.06f));
                float gap = DetailMap.Gap(h, behind);
                if (gap > 0.06f) continue;
                bool other = false;
                foreach (var o in map.Near(behind, 0.06f))
                {
                    if (o == h || o.Kind != HostKind.Wall && o.Kind != HostKind.OuterWall && o.Kind != HostKind.Trench && o.Kind != HostKind.Container) continue;
                    float g = DetailMap.Gap(o, behind);
                    if (g < gap || g == gap && o.Id < h.Id) other = true;
                }
                if (!other) l.Add(lamp);
            }
            return l;
        }

        private static readonly Vector3 X = new Vector3(1f, 0f, 0f), Y = new Vector3(0f, 1f, 0f), Z = new Vector3(0f, 0f, 1f);
        private static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
        private static Vector2 P(float x, float y) => new Vector2(x, y);
    }
}
