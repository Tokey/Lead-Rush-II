using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>What the collection reads from the scene for one thing; the same record comes from the host lists for offline work.</summary>
    public sealed class DetailSource
    {
        public string Path;
        /// <summary>The thing it is a drawn part of, or -1.</summary>
        public int Of = -1;
        public Vector3 Size;
        /// <summary>Middle of the box and rotation, no scale.</summary>
        public Matrix4x4 ToWorld;
        public string[] Materials = Array.Empty<string>();
        public bool Solid, Drawn, Destructible;
        /// <summary>The collider is the unit box of its transform (what CellWall asks for).</summary>
        public bool UnitBox;
        public object Object;
    }

    public enum OpeningKind { Door, Gate, Window, Gap }

    /// <summary>A hole in a building wall: the gap between its parts.</summary>
    public sealed class DetailOpening
    {
        public int Id, Seed;
        public OpeningKind Kind;
        public DetailWall Wall;
        /// <summary>In metres of the wall line: x along, y up from the foot of the wall.</summary>
        public Rect Rect;
        /// <summary>The wall parts beside, over and under it; null where there is none (a gate to the top, a door to the floor).</summary>
        public DetailHost Left, Right, Over, Under;
        /// <summary>Draws for this opening: exactly one host has it (<see cref="DetailMap.OpeningsOf"/>).</summary>
        public DetailHost Owner;
        /// <summary>The pane in it, or null.</summary>
        public DetailHost Glass;
        /// <summary>Middle of the lower edge, in the middle of the thickness; x along the wall, y up, z to the outside.</summary>
        public Matrix4x4 ToWorld;
        public float Width => Rect.width;
        public float Height => Rect.height;
    }

    /// <summary>One side of a building: the wall parts that stand in a line.</summary>
    public sealed class DetailWall
    {
        public string Name;
        public DetailBuilding Building;
        public readonly List<DetailHost> Parts = new List<DetailHost>();
        /// <summary>Where each part lies on the line: x along, y up, metres; same order as Parts.</summary>
        public readonly List<Rect> Rects = new List<Rect>();
        public readonly List<DetailOpening> Openings = new List<DetailOpening>();
        public float Length, Height, Thick;
        /// <summary>Lower end of the line at the foot, middle of the thickness; x along, y up, z to the outside. Faces at z = +-Thick / 2.</summary>
        public Matrix4x4 ToWorld;
        public Vector3 Outward => ToWorld.GetColumn(2);
        public Vector3 World(float x, float y, float z) => ToWorld.MultiplyPoint3x4(new Vector3(x, y, z));

        /// <summary>The part at (x, y) of the line, or null in an opening.</summary>
        public DetailHost At(float x, float y)
        {
            for (int i = 0; i < Rects.Count; i++) { var r = Rects[i]; if (x >= r.xMin && x <= r.xMax && y >= r.yMin && y <= r.yMax) return Parts[i]; }
            return null;
        }

        /// <summary>Area of the line in the metres of one of its parts, for <see cref="DetailSink.Fix(DetailHost, Rect)"/>.</summary>
        public Rect OnPart(DetailHost part, Rect line)
        {
            Vector3 a = Wall(part, World(line.xMin, line.yMin, 0f)), b = Wall(part, World(line.xMax, line.yMax, 0f));
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }
        private static Vector3 Wall(DetailHost h, Vector3 world) => DetailSink.Inverse(h.WallSpace).MultiplyPoint3x4(h.Local(world));

        /// <summary>Holds the current piece on every part that the area of the line lies on.</summary>
        public void Fix(DetailSink s, Rect line)
        {
            for (int i = 0; i < Rects.Count; i++)
            {
                var r = Rects[i];
                float x0 = Mathf.Max(r.xMin, line.xMin), x1 = Mathf.Min(r.xMax, line.xMax), y0 = Mathf.Max(r.yMin, line.yMin), y1 = Mathf.Min(r.yMax, line.yMax);
                if (x1 - x0 > 0.005f && y1 - y0 > 0.005f) s.Fix(Parts[i], OnPart(Parts[i], Rect.MinMaxRect(x0, y0, x1, y1)));
            }
        }

        /// <summary>True when the area (grown by margin) is wall all over: no opening, not past an end.</summary>
        public bool Free(Rect line, float margin = 0.05f)
        {
            if (line.xMin < margin || line.xMax > Length - margin || line.yMax > Height + 0.001f) return false;
            foreach (var o in Openings)
                if (line.xMin < o.Rect.xMax + margin && line.xMax > o.Rect.xMin - margin && line.yMin < o.Rect.yMax + margin && line.yMax > o.Rect.yMin - margin) return false;
            return true;
        }
    }

    public sealed class DetailBuilding
    {
        public string Name;
        public int Seed;
        public readonly List<DetailWall> Walls = new List<DetailWall>();
        public readonly List<DetailHost> Roofs = new List<DetailHost>(), Parapets = new List<DetailHost>();
        /// <summary>Middle at floor height.</summary>
        public Vector3 Centre;
        public float FloorY, TopY;
        /// <summary>The first wall part: families that draw once per building do it for this host.</summary>
        public DetailHost First;
    }

    /// <summary>
    /// The whole map as families may look at it: read only, worked out once. Knows what each thing is, which wall parts form a side and
    /// which sides a building, where the holes in them are, and what stands at a place.
    /// </summary>
    public sealed class DetailMap
    {
        public readonly string Name;
        public readonly List<DetailHost> Hosts = new List<DetailHost>();
        public readonly List<DetailBuilding> Buildings = new List<DetailBuilding>();
        public readonly List<DetailOpening> Openings = new List<DetailOpening>();
        private readonly Dictionary<int, DetailWall> _wallOf = new Dictionary<int, DetailWall>();
        private readonly Dictionary<int, List<DetailOpening>> _openingsOf = new Dictionary<int, List<DetailOpening>>();
        private readonly Dictionary<long, List<DetailHost>> _grid = new Dictionary<long, List<DetailHost>>();
        private const float Grid = 4f;
        private static readonly List<DetailOpening> s_none = new List<DetailOpening>();

        public DetailMap(string name) { Name = name; }

        // ------------------------------------------------------------------------------------------------ questions

        /// <summary>The side of the building that a wall part belongs to, or null.</summary>
        public DetailWall WallOf(DetailHost h) => _wallOf.TryGetValue(h.Id, out var w) ? w : null;
        /// <summary>The openings this host draws for.</summary>
        public List<DetailOpening> OpeningsOf(DetailHost h) => _openingsOf.TryGetValue(h.Id, out var l) ? l : s_none;

        /// <summary>Hosts whose box comes within <paramref name="reach"/> metres of the point.</summary>
        public List<DetailHost> Near(Vector3 world, float reach)
        {
            var l = new List<DetailHost>();
            foreach (var h in InCells(world, reach)) if (Gap(h, world) <= reach) l.Add(h);
            return l;
        }

        /// <summary>Height of the highest thing to stand on (floor, deck, steps, ground) that is not above the point by more than 30 cm.</summary>
        public float FloorAt(Vector3 world)
        {
            float y = -1e9f;
            foreach (var h in InCells(world, 0.01f))
            {
                if (h.Kind != HostKind.Ground && h.Kind != HostKind.Deck && h.Kind != HostKind.Stair && h.Kind != HostKind.Roof) continue;
                Vector3 p = h.Local(world);
                if (Mathf.Abs(p.x) > h.Size.x * 0.5f + 0.02f || Mathf.Abs(p.z) > h.Size.z * 0.5f + 0.02f) continue;
                float top = h.World(new Vector3(p.x, h.Size.y * 0.5f, p.z)).y;
                if (top <= world.y + 0.3f && top > y) y = top;
            }
            return y > -1e8f ? y : 0f;
        }

        /// <summary>A solid thing in the box (world axes)? For free space in front of a wall. <paramref name="but"/> is left out.</summary>
        public bool Blocked(Bounds b, DetailHost but = null)
        {
            Vector3 e = b.extents;
            foreach (var h in InCells(b.center, e.magnitude))
            {
                if (h == but || !h.Solid) continue;
                // the axes of the thing and those of the world, enough for upright boxes
                Vector3 p = h.Local(b.center);
                Vector3 X = h.ToWorld.GetColumn(0), Y = h.ToWorld.GetColumn(1), Z = h.ToWorld.GetColumn(2);
                float R(Vector3 a) => Mathf.Abs(a.x) * e.x + Mathf.Abs(a.y) * e.y + Mathf.Abs(a.z) * e.z;
                if (Mathf.Abs(p.x) > h.Size.x * 0.5f + R(X) || Mathf.Abs(p.y) > h.Size.y * 0.5f + R(Y) || Mathf.Abs(p.z) > h.Size.z * 0.5f + R(Z)) continue;
                Vector3 s = h.Size * 0.5f, d = h.Centre - b.center;
                if (Mathf.Abs(d.x) > e.x + Mathf.Abs(X.x) * s.x + Mathf.Abs(Y.x) * s.y + Mathf.Abs(Z.x) * s.z) continue;
                if (Mathf.Abs(d.y) > e.y + Mathf.Abs(X.y) * s.x + Mathf.Abs(Y.y) * s.y + Mathf.Abs(Z.y) * s.z) continue;
                if (Mathf.Abs(d.z) > e.z + Mathf.Abs(X.z) * s.x + Mathf.Abs(Y.z) * s.y + Mathf.Abs(Z.z) * s.z) continue;
                return true;
            }
            return false;
        }

        /// <summary>Metres from the point to the box of the host, 0 inside.</summary>
        public static float Gap(DetailHost h, Vector3 world)
        {
            Vector3 p = h.Local(world), s = h.Size * 0.5f;
            return new Vector3(Mathf.Max(0f, Mathf.Abs(p.x) - s.x), Mathf.Max(0f, Mathf.Abs(p.y) - s.y), Mathf.Max(0f, Mathf.Abs(p.z) - s.z)).magnitude;
        }

        /// <summary>Inside the walls of a building and under its roof.</summary>
        public bool Indoor(Vector3 world, out DetailBuilding building)
        {
            building = null;
            foreach (var b in Buildings)
            {
                if (world.y < b.FloorY - 0.5f || world.y > b.TopY + 0.05f || b.Roofs.Count == 0) continue;
                bool inside = b.Walls.Count > 2;
                foreach (var w in b.Walls)
                {
                    Vector3 o = w.World(w.Length * 0.5f, 0f, 0f);
                    if (Vector3.Dot(world - o, w.Outward) > -w.Thick * 0.4f) { inside = false; break; }
                }
                if (!inside) continue;
                building = b;
                foreach (var r in b.Roofs) { Vector3 p = r.Local(world); if (Mathf.Abs(p.x) < r.Size.x * 0.5f && Mathf.Abs(p.z) < r.Size.z * 0.5f && p.y < 0f) return true; }
                return false;
            }
            return false;
        }

        private static long Cell(int x, int z) => ((long)x << 32) ^ (uint)z;
        private HashSet<DetailHost> InCells(Vector3 p, float r)
        {
            var set = new HashSet<DetailHost>();
            int x0 = Mathf.FloorToInt((p.x - r) / Grid), x1 = Mathf.FloorToInt((p.x + r) / Grid), z0 = Mathf.FloorToInt((p.z - r) / Grid), z1 = Mathf.FloorToInt((p.z + r) / Grid);
            for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++) if (_grid.TryGetValue(Cell(x, z), out var l)) foreach (var h in l) set.Add(h);
            return set;
        }

        // ------------------------------------------------------------------------------------------------ making it

        public static DetailMap Make(string name, IReadOnlyList<DetailSource> sources)
        {
            var map = new DetailMap(name);
            var of = new DetailHost[sources.Count];
            for (int i = 0; i < sources.Count; i++)
            {
                var s = sources[i];
                if (s.Of >= 0) continue;
                int cut = s.Path.LastIndexOf('/');
                Vector3 c = s.ToWorld.GetColumn(3);
                var h = new DetailHost
                {
                    Id = map.Hosts.Count, Name = s.Path.Substring(cut + 1), Path = s.Path, Size = s.Size, ToWorld = s.ToWorld, Materials = s.Materials, Solid = s.Solid,
                    Destructible = s.Destructible, LengthOnZ = s.Size.z > s.Size.x, Source = s.Object
                };
                h.Seed = DetailRng.Hash(DetailRng.Hash(s.Path), DetailRng.Hash(DetailRng.Hash(Mathf.RoundToInt(c.x * 20f), Mathf.RoundToInt(c.y * 20f)), Mathf.RoundToInt(c.z * 20f)));
                h.Kind = KindOf(h);
                float thick = h.Thick;
                h.Breakable = s.UnitBox && s.Solid && ((Vector3)s.ToWorld.GetColumn(1)).y >= 0.97f && thick >= 0.02f && thick <= 0.65f && h.Length >= 0.8f && h.Height >= 0.8f && h.Length * h.Height <= 450f;
                of[i] = h;
                map.Hosts.Add(h);
            }
            var parts = new Dictionary<int, List<DetailPart>>();
            for (int i = 0; i < sources.Count; i++)
            {
                var s = sources[i];
                if (s.Of < 0) continue;
                int o = s.Of, guard = 0;
                while (sources[o].Of >= 0 && guard++ < 8) o = sources[o].Of;
                if (of[o] == null) continue;
                if (!parts.TryGetValue(o, out var l)) parts[o] = l = new List<DetailPart>();
                l.Add(new DetailPart { Name = s.Path.Substring(s.Path.LastIndexOf('/') + 1), Size = s.Size, Materials = s.Materials, ToHost = DetailSink.Inverse(of[o].ToWorld) * s.ToWorld });
            }
            foreach (var kv in parts) of[kv.Key].Parts = kv.Value.ToArray();
            foreach (var h in map.Hosts) map.ToGrid(h);
            map.MakeBuildings();
            foreach (var h in map.Hosts) if (h.Kind != HostKind.Wall && h.Kind != HostKind.Roof && h.Kind != HostKind.Parapet) h.Indoor = map.Indoor(h.Centre, out _);
            return map;
        }

        private void ToGrid(DetailHost h)
        {
            Vector3 s = h.Size * 0.5f, c = h.Centre, X = h.ToWorld.GetColumn(0), Y = h.ToWorld.GetColumn(1), Z = h.ToWorld.GetColumn(2);
            float ex = Mathf.Abs(X.x) * s.x + Mathf.Abs(Y.x) * s.y + Mathf.Abs(Z.x) * s.z, ez = Mathf.Abs(X.z) * s.x + Mathf.Abs(Y.z) * s.y + Mathf.Abs(Z.z) * s.z;
            for (int x = Mathf.FloorToInt((c.x - ex) / Grid); x <= Mathf.FloorToInt((c.x + ex) / Grid); x++)
                for (int z = Mathf.FloorToInt((c.z - ez) / Grid); z <= Mathf.FloorToInt((c.z + ez) / Grid); z++)
                {
                    long k = Cell(x, z);
                    if (!_grid.TryGetValue(k, out var l)) _grid[k] = l = new List<DetailHost>();
                    l.Add(h);
                }
        }

        private static bool Starts(string s, params string[] any) { foreach (var a in any) if (s.StartsWith(a, StringComparison.Ordinal)) return true; return false; }

        /// <summary>What a thing is, from its name, the names above it and its materials.</summary>
        public static HostKind KindOf(DetailHost h)
        {
            string n = h.Name, p = h.Path;
            int c = p.LastIndexOf('/'), d = c > 0 ? p.LastIndexOf('/', c - 1) : -1;
            string up = c > 0 ? p.Substring(d + 1, c - d - 1) : "";
            if (Starts(n, "Lamp_") || p.Contains("/PracticalLamps/")) return HostKind.Lamp;
            if (Starts(n, "Wall_Edge")) return HostKind.OuterWall;
            if (Starts(n, "Berm", "RubbleChunk")) return HostKind.Berm;
            if (Starts(n, "Seg") && Starts(up, "Wall")) return HostKind.Wall;
            if (Starts(n, "Parapet", "DeckParapet")) return HostKind.Parapet;
            if (Starts(n, "SpawnBaffle", "CatwalkOccluder")) return HostKind.Baffle;
            if (Starts(n, "Ret") && up == "Ground") return HostKind.Trench;
            if (Starts(n, "Roof") && h.Size.y < 1f) return HostKind.Roof;
            if (Starts(n, "Step")) return HostKind.Stair;
            if (Starts(n, "Rail", "StairRail", "StairPost", "Stringer") || n == "Post") return HostKind.Rail;
            if (h.Has("LR2_Container_")) return HostKind.Container;
            if (Starts(n, "SM_Jersey") || n == "Mesh" && Starts(up, "StairPocket")) return HostKind.Barrier;
            if (Starts(n, "ConcreteBlock")) return HostKind.Block;
            if (Starts(n, "SM_Crate", "Crate_", "MantleTestBox")) return HostKind.Crate;
            if (Starts(n, "SM_Barrel", "RS_SM_Barrel")) return HostKind.Drum;
            if (Starts(n, "Generator", "ControlConsole", "ACUnit")) return HostKind.Machine;
            if (Starts(n, "Desk", "Lockers", "Chair", "Workbench", "ToolRack", "SM_Chair", "SM_Table", "SM_Lantern")) return HostKind.Furniture;
            if (up == "Rack") return HostKind.Rack;
            if (Starts(n, "Barricade_Shelter")) return HostKind.Shelter;
            if (Starts(n, "CoverWall", "ShelterWall", "ShedWall", "LowWall", "WoodLowWall", "WoodScreen", "Booth", "ShelterBackWall", "ShelterSideWall", "WindowCover")) return HostKind.Panel;
            if (Starts(up, "GlassFrame") || Starts(n, "Glass", "PaneFrame", "TestGlass")) return HostKind.Window;
            if (Starts(n, "Fence")) return HostKind.Fence;
            if (Starts(n, "LR2_AmmoCrate", "LR2_GrenadeStation")) return HostKind.Station;
            if (Starts(n, "CatPillar", "Column", "PipeBridgeSupport", "DeckSupport", "Pillar") || Starts(up, "Column")) return HostKind.Column;
            if (Starts(n, "PipeBridge", "CatDeck", "Bridge", "Catwalk", "Landing", "StairsTopLanding", "OverwatchDeck", "Upper")) return HostKind.Deck;
            if (up == "Ground" || Starts(n, "Floor", "Platform", "Ramp", "Sidewalk", "EdgeStripe", "Curb")) return HostKind.Ground;
            return HostKind.Other;
        }

        private void MakeBuildings()
        {
            var byWall = new Dictionary<string, DetailWall>();
            var byName = new Dictionary<string, DetailBuilding>();
            foreach (var h in Hosts)
            {
                if (h.Kind != HostKind.Wall) continue;
                string line = h.Path.Substring(0, h.Path.LastIndexOf('/')), house = line.Substring(0, line.LastIndexOf('/'));
                if (!byName.TryGetValue(house, out var b)) { byName[house] = b = new DetailBuilding { Name = house.Substring(house.LastIndexOf('/') + 1), Seed = DetailRng.Hash(house), First = h }; Buildings.Add(b); }
                if (!byWall.TryGetValue(line, out var w)) { byWall[line] = w = new DetailWall { Name = line.Substring(line.LastIndexOf('/') + 1), Building = b }; b.Walls.Add(w); }
                w.Parts.Add(h); _wallOf[h.Id] = w;
            }
            foreach (var h in Hosts)
            {
                if (h.Kind != HostKind.Roof && h.Kind != HostKind.Parapet) continue;
                int c = h.Path.LastIndexOf('/');
                if (c > 0 && byName.TryGetValue(h.Path.Substring(0, c), out var b)) (h.Kind == HostKind.Roof ? b.Roofs : b.Parapets).Add(h);
            }
            foreach (var b in Buildings)
            {
                Vector3 lo = new Vector3(1e9f, 1e9f, 1e9f), hi = -lo;
                foreach (var w in b.Walls) foreach (var h in w.Parts)
                    {
                        Vector3 a = h.World(new Vector3(-h.Size.x * 0.5f, -h.Size.y * 0.5f, -h.Size.z * 0.5f)), z = h.World(h.Size * 0.5f);
                        lo = Vector3.Min(lo, Vector3.Min(a, z)); hi = Vector3.Max(hi, Vector3.Max(a, z));
                    }
                b.Centre = new Vector3((lo.x + hi.x) * 0.5f, lo.y, (lo.z + hi.z) * 0.5f);
                b.TopY = hi.y;
                b.FloorY = FloorAt(b.Centre + Vector3.up * 0.2f);
                foreach (var w in b.Walls) MakeWall(b, w);
            }
        }

        private void MakeWall(DetailBuilding b, DetailWall w)
        {
            var big = w.Parts[0];
            foreach (var h in w.Parts) if (h.Length > big.Length) big = h;
            Vector3 x = big.WorldDir(big.LengthOnZ ? new Vector3(0f, 0f, 1f) : new Vector3(1f, 0f, 0f)), y = Vector3.up;
            x.y = 0f; x = x / x.magnitude;
            Vector3 z = Vector3.Cross(x, y);
            if (Vector3.Dot(big.Centre - b.Centre, z) < 0f) { x = -x; z = -z; }
            float x0 = 1e9f, x1 = -1e9f, y0 = 1e9f, y1 = -1e9f;
            Vector3 o = big.Centre;
            var rects = new List<Rect>();
            foreach (var h in w.Parts)
            {
                float u = Vector3.Dot(h.Centre - o, x), v = h.Centre.y;
                // two parts of one line may have their long sides across each other when a part is narrower than it is thick
                bool same = Mathf.Abs(Vector3.Dot(h.WorldDir(new Vector3(1f, 0f, 0f)), x)) > 0.7f;
                float half = (same ? h.Size.x : h.Size.z) * 0.5f;
                rects.Add(Rect.MinMaxRect(u - half, v - h.Size.y * 0.5f, u + half, v + h.Size.y * 0.5f));
                x0 = Mathf.Min(x0, u - half); x1 = Mathf.Max(x1, u + half); y0 = Mathf.Min(y0, v - h.Size.y * 0.5f); y1 = Mathf.Max(y1, v + h.Size.y * 0.5f);
            }
            foreach (var r in rects) w.Rects.Add(new Rect(r.xMin - x0, r.yMin - y0, r.width, r.height));
            w.Length = x1 - x0; w.Height = y1 - y0; w.Thick = big.Thick;
            Vector3 foot = o + x * x0; foot.y = y0;
            w.ToWorld = DetailSink.Matrix(foot, x, y, z);

            // columns between all ends of parts, and what is free in each of them
            var cuts = new List<float> { 0f, w.Length };
            foreach (var r in w.Rects) { cuts.Add(r.xMin); cuts.Add(r.xMax); }
            cuts.Sort();
            var free = new List<Rect>();
            for (int i = 0; i + 1 < cuts.Count; i++)
            {
                if (cuts[i + 1] - cuts[i] < 0.02f) continue;
                float m = (cuts[i] + cuts[i + 1]) * 0.5f, at = 0f;
                var col = new List<Vector2>();
                foreach (var r in w.Rects) if (r.xMin <= m && r.xMax >= m) col.Add(new Vector2(r.yMin, r.yMax));
                col.Sort((p, q) => p.x.CompareTo(q.x));
                col.Add(new Vector2(w.Height, w.Height));
                foreach (var c in col)
                {
                    if (c.x - at > 0.5f)
                    {
                        int last = free.Count - 1;
                        bool join = last >= 0 && Mathf.Abs(free[last].xMax - cuts[i]) < 0.03f && Mathf.Abs(free[last].yMin - at) < 0.03f && Mathf.Abs(free[last].yMax - c.x) < 0.03f;
                        if (join) free[last] = Rect.MinMaxRect(free[last].xMin, at, cuts[i + 1], c.x); else free.Add(Rect.MinMaxRect(cuts[i], at, cuts[i + 1], c.x));
                    }
                    at = Mathf.Max(at, c.y);
                }
            }
            foreach (var r in free)
            {
                if (r.width < 0.4f) continue;
                Vector2 m = r.center;
                var n = new DetailOpening
                {
                    Id = Openings.Count, Wall = w, Rect = r, Left = w.At(r.xMin - 0.05f, m.y), Right = w.At(r.xMax + 0.05f, m.y), Over = w.At(m.x, r.yMax + 0.05f), Under = r.yMin > 0.05f ? w.At(m.x, r.yMin - 0.05f) : null,
                    ToWorld = DetailSink.Matrix(w.World(m.x, r.yMin, 0f), x, y, z)
                };
                n.Kind = n.Under != null ? OpeningKind.Window : n.Over == null ? OpeningKind.Gap : r.width >= 2.6f ? OpeningKind.Gate : OpeningKind.Door;
                n.Owner = n.Over ?? n.Left ?? n.Right ?? n.Under;
                if (n.Owner == null) continue;
                n.Seed = DetailRng.Hash(n.Owner.Seed, Mathf.RoundToInt(r.xMin * 10f));
                Vector3 mid = w.World(m.x, m.y, 0f);
                foreach (var h in Near(mid, 0.3f)) if (h.Kind == HostKind.Window && h.Has("Glass")) { n.Glass = h; break; }
                Openings.Add(n); w.Openings.Add(n);
                if (!_openingsOf.TryGetValue(n.Owner.Id, out var l)) _openingsOf[n.Owner.Id] = l = new List<DetailOpening>();
                l.Add(n);
            }
        }
    }
}
