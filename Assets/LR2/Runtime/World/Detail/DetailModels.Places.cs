using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>One side of a wall with what is already on it. x along, y up from the foot, z out of the face.</summary>
    public sealed class DetailSide
    {
        public DetailWall Wall;
        /// <summary>A wall that belongs to no building (ruins at the edge of play), instead of Wall.</summary>
        public DetailHost Alone;
        public bool Inside;
        public float Length, Height;
        private Matrix4x4 _face, _back;
        private readonly List<Rect> _taken = new List<Rect>();

        public DetailSide(DetailWall w, bool inside)
        {
            Wall = w; Inside = inside; Length = w.Length; Height = w.Height;
            Make(w.ToWorld, w.Thick, inside ? -1f : 1f);
        }
        public DetailSide(DetailHost h, Vector3 to)
        {
            Alone = h; Length = h.Length; Height = h.Height;
            Matrix4x4 m = h.ToWorld * h.WallSpace;
            Vector3 z = m.GetColumn(2);
            Make(m, h.Thick, Vector3.Dot(z, to - h.Centre) > 0f ? 1f : -1f);
        }
        private void Make(Matrix4x4 m, float thick, float dir)
        {
            Vector3 o = m.GetColumn(3), x = m.GetColumn(0), y = m.GetColumn(1), z = m.GetColumn(2);
            _face = DetailSink.Matrix(o + z * (thick * 0.5f * dir), x, y, z * dir);
            _back = DetailSink.Inverse(_face);
        }

        public Vector3 World(float x, float y, float z) => _face.MultiplyPoint3x4(new Vector3(x, y, z));
        public Vector3 Outward => _face.GetColumn(2);
        public Vector3 Local(Vector3 world) => _back.MultiplyPoint3x4(world);
        /// <summary>To the world for something with its back on the face: y up, z out, x so that nothing is mirrored.</summary>
        public Matrix4x4 Space(float x, float y, float z)
        {
            Vector3 up = _face.GetColumn(1), to = _face.GetColumn(2);
            return DetailSink.Matrix(World(x, y, z), Vector3.Cross(up, to), up, to);
        }
        /// <summary>+1 when x of <see cref="Space"/> runs the way of the wall line.</summary>
        public float Way => Vector3.Dot(Vector3.Cross(_face.GetColumn(1), _face.GetColumn(2)), _face.GetColumn(0)) > 0f ? 1f : -1f;

        public bool Free(Rect r, float margin)
        {
            if (Alone != null) { if (r.xMin < margin || r.xMax > Length - margin || r.yMax > Height - 0.3f) return false; }
            else if (!Wall.Free(r, margin)) return false;
            foreach (var t in _taken) if (r.xMin < t.xMax + 0.12f && r.xMax > t.xMin - 0.12f && r.yMin < t.yMax + 0.12f && r.yMax > t.yMin - 0.12f) return false;
            return true;
        }
        public void Take(Rect r) => _taken.Add(r);
        public void Fix(DetailSink s, Rect r) { if (Alone != null) s.Fix(Alone, r); else Wall.Fix(s, r); }
        /// <summary>The parts of the wall that hold this area.</summary>
        public void Fixes(Rect r, List<(DetailHost, Rect)> to)
        {
            if (Alone != null) { to.Add((Alone, r)); return; }
            for (int i = 0; i < Wall.Rects.Count; i++)
            {
                var p = Wall.Rects[i];
                float x0 = Mathf.Max(p.xMin, r.xMin), x1 = Mathf.Min(p.xMax, r.xMax), y0 = Mathf.Max(p.yMin, r.yMin), y1 = Mathf.Min(p.yMax, r.yMax);
                if (x1 - x0 > 0.005f && y1 - y0 > 0.005f) to.Add((Wall.Parts[i], Wall.OnPart(Wall.Parts[i], Rect.MinMaxRect(x0, y0, x1, y1))));
            }
        }
    }

    /// <summary>One model at one place.</summary>
    public sealed class DetailPlace
    {
        public DetailModel Model;
        /// <summary>Origin of the model to the world, without its scale.</summary>
        public Matrix4x4 ToWorld;
        public float Scale = 1f;
        public bool Indoor, Shadow;
        /// <summary>What it stands or hangs on when it has no fixes.</summary>
        public DetailHost Host;
        /// <summary>Areas of walls that hold it; less than half of them left and it falls.</summary>
        public readonly List<(DetailHost wall, Rect area)> Fixes = new List<(DetailHost, Rect)>();
        // for the brackets
        internal DetailSide Side, Other;
        internal Vector2 At;
        internal float Out, Reach;
        // what is drawn with it: the floor in y of the wall, conduits up and down, beside its middle by FeedX in x of the model
        internal float Floor, FeedUp, FeedDown, FeedX;
        internal bool Elbow;

        public Vector3 Middle => ToWorld.MultiplyPoint3x4((Model.Min + Model.Max) * (0.5f * Scale));
    }

    /// <summary>What openings, services and roofs draw on the walls of a map, so that no model stands in it. They must not ask for
    /// <see cref="DetailModelPlan"/> in turn.</summary>
    internal sealed class DetailWallParts
    {
        private struct One { public DetailHost Host; public DetailSink.Piece Piece; public Vector3 Middle; public float Radius; }
        private readonly List<One> _l = new List<One>();
        private readonly Vector3[] _a = new Vector3[8], _b = new Vector3[8];

        public DetailWallParts(DetailMap map)
        {
            foreach (var f in new IDetailFamily[] { new DetailOpenings(), new DetailServices(), new DetailRoofs() })
            {
                // a family that fails is not seen on the map either
                try
                {
                    foreach (var d in DetailRegistry.Plan(map, new[] { f }))
                    {
                        if (d.Key != 0) continue;
                        DetailRegistry.Draw(d, map);
                        foreach (var p in d.Pieces) if (p.Parts.Count > 0) _l.Add(new One { Host = d.Host, Piece = p, Middle = d.Host.World((p.Min + p.Max) * 0.5f), Radius = (p.Max - p.Min).magnitude * 0.5f });
                    }
                }
                catch (System.Exception) { }
            }
        }

        /// <summary>How far they stand out of the face within this area, in metres; less than 0 when nothing does.</summary>
        public float Reach(DetailSide side, Rect r)
        {
            float most = -1f, radius = new Vector2(r.width, r.height).magnitude * 0.5f + 0.4f;
            Vector3 middle = side.World(r.center.x, r.center.y, 0f);
            foreach (var o in _l)
            {
                if ((o.Middle - middle).magnitude > radius + o.Radius) continue;
                foreach (var part in o.Piece.Parts)
                {
                    var ix = part.Index[0];
                    for (int t = 0; t + 2 < ix.Count; t += 3)
                    {
                        for (int k = 0; k < 3; k++) _a[k] = side.Local(o.Host.World(part.P[ix[t + k]]));
                        if (Mathf.Max(_a[0].z, Mathf.Max(_a[1].z, _a[2].z)) <= most || Mathf.Min(_a[0].z, Mathf.Min(_a[1].z, _a[2].z)) > 0.6f) continue;
                        // the triangle cut to the area
                        int n = Cut(_a, _b, 3, 0, r.xMin, 1f); n = Cut(_b, _a, n, 0, r.xMax, -1f); n = Cut(_a, _b, n, 1, r.yMin, 1f); n = Cut(_b, _a, n, 1, r.yMax, -1f);
                        for (int k = 0; k < n; k++) most = Mathf.Max(most, _a[k].z);
                    }
                }
            }
            return most;
        }

        private static int Cut(Vector3[] from, Vector3[] to, int count, int axis, float at, float sign)
        {
            int n = 0;
            for (int i = 0; i < count; i++)
            {
                Vector3 a = from[i], b = from[(i + 1) % count];
                float da = (a[axis] - at) * sign, db = (b[axis] - at) * sign;
                if (da >= 0f) to[n++] = a;
                if (da >= 0f != db >= 0f) to[n++] = a + (b - a) * (da / (da - db));
            }
            return n;
        }
    }

    /// <summary>
    /// Where the CC0 models go, by rule from the map: on walls over 2.2 m or flat on them, under roofs, on top of racks, in corners when they
    /// are lower than a hand. None has a collider, so none may stand where a soldier could take it for cover or walk through it. The same on
    /// every PC. The more a map would like, the more is left out at the end of the list: 34 places and 50,500 triangles are the limit.
    /// </summary>
    public sealed class DetailModelPlan
    {
        public const int MostPlaces = 34, MostTriangles = 50500;
        /// <summary>From the top of the crane model to the middle of the rail between its wheels.</summary>
        internal const float CraneRail = 1.623f;
        private const float High = 2.2f, Flat = 0.055f, ShutterOut = 0.0145f, DoorOut = 0.017f;

        private static readonly ConditionalWeakTable<DetailMap, List<DetailPlace>> s_known = new ConditionalWeakTable<DetailMap, List<DetailPlace>>();
        /// <summary>Worked out once per map; the drawings and the game ask for the same list.</summary>
        public static List<DetailPlace> Of(DetailMap map) => s_known.GetValue(map, m => new DetailModelPlan(m).Make());

        private readonly DetailMap _map;
        private readonly DetailWallParts _others;
        private readonly List<DetailPlace> _l = new List<DetailPlace>();
        private readonly List<House> _houses = new List<House>();
        private int _triangles;
        // the second things on the shelves come when everything else has its place, so that the limits drop only them
        private readonly List<System.Action> _seconds = new List<System.Action>();
        private readonly Dictionary<string, int> _count = new Dictionary<string, int>();

        /// <summary>At most so many of one model on a map, so that no wall looks like the next.</summary>
        private static int Most(string id)
        {
            switch (id)
            {
                case "alarm": case "walllamp": case "camera": case "aircon": case "tube": case "ladder": case "crowbar": return 2;
                case "flood": case "powerbox": case "halllamp": case "shutdoor": return 3;
                case "seclight": case "shutwin": case "cement": case "jerrycan": case "ammobox": return 4;
                case "tyre": return 3;
                case "toolbox": case "gasbottle": case "toolchest": case "sledge": case "crane": case "duct": case "valverun": return 1;
                default: return 2;
            }
        }
        private bool Full(DetailModel m) => _l.Count >= MostPlaces || _triangles + m.Triangles > MostTriangles || _count.TryGetValue(m.Id, out int n) && n >= Most(m.Id);

        private sealed class House
        {
            public DetailBuilding B;
            public DetailSide[] In, Out;
            public DetailRng Rng;
            public bool Hall, Upper, Crane, Columns;
            public float Under;
            public int No;
        }

        private DetailModelPlan(DetailMap map) { _map = map; _others = new DetailWallParts(map); }

        private List<DetailPlace> Make()
        {
            foreach (var b in _map.Buildings)
            {
                if (b.Walls.Count < 4 || b.Roofs.Count == 0) continue;
                var h = new House { B = b, No = _houses.Count, Rng = new DetailRng(b.Seed, 4100), In = new DetailSide[b.Walls.Count], Out = new DetailSide[b.Walls.Count], Under = b.TopY };
                for (int i = 0; i < b.Walls.Count; i++) { h.In[i] = new DetailSide(b.Walls[i], true); h.Out[i] = new DetailSide(b.Walls[i], false); }
                h.Hall = b.TopY - b.FloorY > 5f;
                h.Upper = _map.FloorAt(new Vector3(b.Centre.x, b.TopY - 0.8f, b.Centre.z)) > b.FloorY + 1.5f;
                foreach (var c in _map.Hosts) if (c.Kind == HostKind.Column && Mathf.Abs(c.Centre.x - b.Centre.x) < 12f && Mathf.Abs(c.Centre.z - b.Centre.z) < 2f && c.Centre.y < b.TopY) h.Columns = true;
                _houses.Add(h);
            }
            foreach (var h in _houses) if (h.Hall && !h.Upper && !h.Columns && !Broken(h) && Crane(h)) break;
            foreach (var h in _houses) if (h.Hall && !h.Upper && !h.Crane) { Duct(h); Run(h); }
            foreach (var h in _houses) Doors(h);
            foreach (var h in _houses) Shutters(h);
            foreach (var h in _houses) if (h.No % 2 == 0) Any(h.Out, "aircon", h.Hall ? 3.3f : 2.78f, h.Rng.Next(), 0.25f, true);
            foreach (var h in _houses) { if (h.Hall) Any(h.Out, "ladder", h.B.TopY - h.B.FloorY - 4.045f, h.Rng.Next(), 0.3f); }
            foreach (var h in _houses) if (h.Hall && !h.Upper) Lamps(h);
            Racks();
            // cameras before the floor corners, so that the things on the floor do not use up their share
            foreach (var h in _houses) Any(h.Out, "camera", h.Hall ? 3.6f : 3.15f, h.Rng.Next(), 0.2f, false, true);
            foreach (var h in _houses) Corner(h);
            foreach (var h in _houses) if (!h.Hall) Any(h.In, "tube", 2.92f, h.Rng.Next(), 0.3f);
            Edge();
            foreach (var second in _seconds) second();
            Feeds();
            return _l;
        }

        /// <summary>The chimney or the crane of the map comes down through this roof one day (LR2Levolution, LR2BigFall).</summary>
        private bool Broken(House h) => _map.Name.IndexOf("Foundry", System.StringComparison.OrdinalIgnoreCase) >= 0 && h.B.Centre.z > 0f;

        // ------------------------------------------------------------------------------------------------ putting it there

        private DetailPlace Add(string id, Matrix4x4 at, float scale, bool indoor, DetailHost host)
        {
            var m = DetailModel.Of(id);
            if (Full(m)) return null;
            _count[id] = _count.TryGetValue(id, out int n) ? n + 1 : 1;
            var p = new DetailPlace { Model = m, ToWorld = at, Scale = scale, Indoor = indoor, Host = host };
            _l.Add(p);
            _triangles += m.Triangles;
            return p;
        }

        /// <summary>Something with its back on the wall, its origin at (x, y) of the side. Sunk so far that no more than <paramref name="most"/>
        /// stands out; 0: all of it. Tries places along the wall up to <paramref name="search"/> away.</summary>
        private DetailPlace On(DetailSide side, string id, float x, float y, float scale = 1f, float most = 0f, float standOff = 0f, float search = 1.5f, bool lie = false)
        {
            var m = DetailModel.Of(id);
            if (Full(m)) return null;
            float hw = Mathf.Max(m.Max.x, -m.Min.x) * scale, lo = (lie ? m.Min.z : m.Min.y) * scale, hi = (lie ? m.Max.z : m.Max.y) * scale, deep = (lie ? -m.Min.y : m.Max.z) * scale;
            float sink = most > 0f ? Mathf.Max(0f, deep - most) : 0f;
            for (int i = 0; i <= Mathf.CeilToInt(search / 0.25f) * 2; i++)
            {
                float at = x + ((i & 1) == 0 ? 1f : -1f) * ((i + 1) / 2) * 0.25f;
                var r = Rect.MinMaxRect(at - hw, y + lo, at + hw, y + hi);
                var all = r;
                bool shutter = id == "shutwin" || id == "shutdoor";
                if (shutter)
                {
                    // sill and flashing, and the key switch on the side of model -x
                    float way = Way(side);
                    float wide = hw + (id == "shutwin" ? 0.08f : 0.14f), key = hw + 0.2f;
                    all = Rect.MinMaxRect(at - (way > 0f ? key : wide), y + lo - (id == "shutwin" ? 0.085f : 0f), at + (way > 0f ? wide : key), y + hi + 0.09f);
                }
                bool aircon = id == "aircon";
                Rect lines = default, hose = default;
                if (aircon)
                {
                    // lines and sleeve reach to model x -0.57 and y -0.65, the drain hose hangs under the unit
                    float way = Way(side);
                    lines = Rect.MinMaxRect(at - (way > 0f ? 0.57f : -0.24f) * scale, y - 0.65f * scale, at + (way > 0f ? -0.24f : 0.57f) * scale, y);
                    hose = Rect.MinMaxRect(at - (way > 0f ? 0.11f : 0.03f) * scale, y - 0.66f * scale, at + (way > 0f ? 0.03f : 0.11f) * scale, y + lo);
                    all = Rect.MinMaxRect(Mathf.Min(r.xMin, lines.xMin), y - 0.66f * scale, Mathf.Max(r.xMax, lines.xMax), r.yMax);
                    if (!side.Free(all, 0.02f) || _others.Reach(side, lines) >= 0.005f || _others.Reach(side, hose) >= 0.005f) continue;
                }
                if (!side.Free(r, hw > 0.35f ? 0.3f : 0.1f) || shutter && !side.Free(all, 0.02f) || !Clear(side, r, m, deep - sink + standOff, scale) || Through(side, r, m, scale, standOff)) continue;
                var s = side.Space(at, y, standOff - sink);
                if (lie) { Vector3 X = s.GetColumn(0), Y = s.GetColumn(1), Z = s.GetColumn(2); s = DetailSink.Matrix(s.GetColumn(3), X, -Z, Y); }
                var p = Add(id, s, scale, side.Inside, null);
                if (p == null) return null;
                side.Fixes(r, p.Fixes);
                p.Side = side; p.At = new Vector2(at, y); p.Out = standOff;
                p.Floor = _map.FloorAt(side.World(at, y + hi * 0.3f, 0.3f)) - side.World(at, 0f, 0f).y;
                side.Take(all);
                return p;
            }
            return null;
        }

        /// <summary>+1 when x of a model on this side runs the way of the wall line.</summary>
        private static float Way(DetailSide side) => Vector3.Dot(side.Space(0f, 0f, 0f).GetColumn(0), side.World(1f, 0f, 0f) - side.World(0f, 0f, 0f)) > 0f ? 1f : -1f;

        /// <summary>Last of all, so that no conduit takes the place of a model: up from each device that wants power, and from the fuse
        /// box down into the floor, where the wall is bare.</summary>
        private void Feeds()
        {
            foreach (var p in _l)
            {
                string id = p.Model.Id;
                bool camera = id == "camera", tube = id == "tube";
                if (p.Side == null || !(camera || tube || id == "powerbox" || id == "alarm" || id == "walllamp" || id == "seclight" || id == "flood")) continue;
                var side = p.Side;
                float way = Way(side);
                float top = camera ? -0.155f : DetailModels.FeedTop(id) * p.Scale;
                p.FeedX = camera ? 0.07f : tube ? 0.52f : 0f;
                for (int k = 0; k < 3; k++)
                {
                    float dx = k == 0 ? 0f : k == 1 ? -0.07f : 0.07f;
                    float x = p.At.x + way * (p.FeedX + dx), y = p.At.y + top;
                    float len = Mathf.Min(0.9f, side.Height - 0.42f - y);
                    if (len < 0.25f) break;
                    // above the device itself, which has taken its own place
                    float from = camera ? p.At.y + 0.28f : tube ? y + 0.1f : y + 0.13f;
                    var r = Rect.MinMaxRect(x - 0.05f, from, x + 0.05f, y + len + 0.1f);
                    if (from >= r.yMax || !Bare(side, r)) continue;
                    p.FeedX += dx; p.FeedUp = len; side.Take(r);
                    break;
                }
                if (id != "powerbox") continue;
                float low = p.At.y - DetailModels.FeedTop(id) * p.Scale, floor = p.Floor;
                var down = Rect.MinMaxRect(p.At.x + way * p.FeedX - 0.05f, floor + 0.03f, p.At.x + way * p.FeedX + 0.05f, low - 0.13f);
                if (low - floor > 0.3f && low - floor < 2f && Bare(side, down)) { p.FeedDown = low - floor; side.Take(down); }
            }
        }

        private bool Bare(DetailSide side, Rect r) => side.Free(r, 0.02f) && _others.Reach(side, r) < 0.005f && !Hit(side, r, 0.01f, 0.1f);

        /// <summary>Would a brick, a conduit or the housing of a gate that another family draws on this wall come out through the model? What
        /// stays behind its face does no harm: conduits run into boxes.</summary>
        private bool Through(DetailSide side, Rect r, DetailModel m, float scale, float standOff)
        {
            float hides;
            switch (m.Id)
            {
                case "shutwin": case "shutdoor":
                    float box = r.yMin + (m.Id == "shutwin" ? 1.5f : 2f) * scale;
                    return _others.Reach(side, Rect.MinMaxRect(r.xMin, r.yMin, r.xMax, box)) > standOff + 0.0145f || _others.Reach(side, Rect.MinMaxRect(r.xMin, box, r.xMax, r.yMax)) > 0.15f;
                case "aircon": hides = 0.07f; break;
                case "ladder": hides = standOff - 0.01f; r.height -= 0.35f; break;        // its head stands at the gutter
                case "valverun": hides = 0.25f; break;
                case "powerbox": hides = 0.005f; r = Rect.MinMaxRect(r.xMin - 0.06f, r.yMin - 0.06f, r.xMax + 0.06f, r.yMax + 0.06f); break;
                case "alarm": hides = 0.022f; break;
                case "tube": hides = 0.012f; break;
                default: hides = 0.035f; break;
            }
            return _others.Reach(side, r) > hides;
        }

        /// <summary>Nothing solid in the way, no lamp beside it, and high enough over whatever a soldier may stand on.</summary>
        private bool Clear(DetailSide side, Rect r, DetailModel m, float deep, float scale)
        {
            if (Hit(side, Rect.MinMaxRect(r.xMin, Mathf.Max(r.yMin, 0.25f), r.xMax, r.yMax), 0.02f, Mathf.Max(0.12f, deep + 0.05f))) return false;
            Vector3 mid = side.World(r.center.x, r.center.y, 0.15f);
            foreach (var l in _map.Near(mid, Mathf.Max(r.width, r.height) * 0.5f + 0.35f)) if (l.Kind == HostKind.Lamp || l.Kind == HostKind.Window) return false;
            if (deep <= 0.06f) return true;
            // shutters stand out only at their box
            float from = m.Id == "shutwin" ? r.yMin + 1.49f * scale : m.Id == "shutdoor" ? r.yMin + 1.98f * scale : r.yMin;
            float reach = Mathf.Min(0.6f, deep + 0.2f);
            for (int i = 0; i < 3; i++)
            {
                Vector3 p = side.World(Mathf.Lerp(r.xMin, r.xMax, i * 0.5f), from, reach);
                if (p.y - _map.FloorAt(p) < High) return false;
            }
            // no crate or wreck under it from which it would be at the height of a head
            return !Hit(side, Rect.MinMaxRect(r.xMin - 0.3f, Mathf.Max(from - 1.7f, 0.45f), r.xMax + 0.3f, from - 0.02f), 0.03f, 1.1f);
        }

        private bool Hit(DetailSide side, Rect r, float z0, float z1)
        {
            if (r.height <= 0f) return false;
            // in narrow strips, because the question is asked for boxes along the axes of the world and the ruins stand aslant
            int n = side.Alone != null ? Mathf.CeilToInt(r.width / 0.35f) : 1;
            for (int k = 0; k < n; k++)
            {
                float a = Mathf.Lerp(r.xMin, r.xMax, k / (float)n), b = Mathf.Lerp(r.xMin, r.xMax, (k + 1f) / n);
                Vector3 lo = new Vector3(1e9f, 1e9f, 1e9f), hi = -lo;
                for (int i = 0; i < 8; i++) { Vector3 p = side.World((i & 1) == 0 ? a : b, (i & 2) == 0 ? r.yMin : r.yMax, (i & 4) == 0 ? z0 : z1); lo = Vector3.Min(lo, p); hi = Vector3.Max(hi, p); }
                if (_map.Blocked(new Bounds((lo + hi) * 0.5f, hi - lo), side.Alone)) return true;
            }
            return false;
        }

        /// <summary>On whichever of these sides has room, beginning with a random one. <paramref name="part"/>: how far from the ends.</summary>
        private DetailPlace Any(DetailSide[] sides, string id, float y, float random, float part, bool shadow = false, bool atEnd = false)
        {
            int first = (int)(random * sides.Length) % sides.Length;
            for (int i = 0; i < sides.Length; i++)
            {
                var s = sides[(first + i) % sides.Length];
                float x = atEnd ? 0.9f : s.Length * Mathf.Lerp(part, 1f - part, random * 7.31f % 1f);
                var p = On(s, id, x, y, 1f, 0f, id == "ladder" ? 0.12f : id == "tube" ? 0.028f : 0f, s.Length * 0.6f, id == "tube");
                if (p == null) continue;
                p.Shadow = shadow;
                return p;
            }
            return null;
        }

        // ------------------------------------------------------------------------------------------------ halls

        /// <summary>Bridge crane across a hall, under the rafters, its hook over the heads. The runway is drawn by <see cref="DetailModels"/>.</summary>
        private bool Crane(House h)
        {
            var m = DetailModel.Of("crane");
            for (int i = 0; i < h.In.Length; i++)
                for (int j = i + 1; j < h.In.Length; j++)
                {
                    var a = h.In[i]; var b = h.In[j];
                    if (a.Length < 15f || Vector3.Dot(a.Outward, b.Outward) > -0.9f) continue;
                    float across = Mathf.Abs(Vector3.Dot(b.World(0f, 0f, 0f) - a.World(0f, 0f, 0f), a.Outward)), top = h.Under - 0.75f;
                    float scale = Mathf.Min((top - h.B.FloorY - High - 0.03f) / -m.Min.y, (across - 0.9f) / m.Size.x);
                    if (scale < 0.55f) continue;
                    // between the lamps of the hall
                    float x = a.Length * 0.5f + (h.Rng.Chance(0.5f) ? 4f : -4f);
                    Vector3 mid = a.World(x, top - h.B.FloorY, across * 0.5f);
                    var p = Add("crane", DetailSink.Matrix(mid, a.Outward, new Vector3(0f, 1f, 0f), Vector3.Cross(a.Outward, new Vector3(0f, 1f, 0f))), scale, true, null);
                    if (p == null) return false;
                    p.Shadow = true;
                    p.Side = a; p.Other = b; p.At = new Vector2(x, mid.y - a.World(0f, 0f, 0f).y); p.Reach = across * 0.5f - m.Max.x * scale;
                    float rail = p.At.y - CraneRail * scale, hw = 1.4f;
                    foreach (var s in new[] { a, b })
                    {
                        float sx = s == a ? x : Vector3.Dot(mid - s.World(0f, 0f, 0f), (s.World(1f, 0f, 0f) - s.World(0f, 0f, 0f)).normalized);
                        s.Fixes(Rect.MinMaxRect(sx - hw, rail - 0.6f, sx + hw, rail + 0.1f), p.Fixes);
                        s.Take(Rect.MinMaxRect(0f, rail - 0.75f, s.Length, rail + 0.2f));
                    }
                    h.Crane = true;
                    return true;
                }
            return false;
        }

        private DetailHost RoofOver(House h, Vector3 at)
        {
            foreach (var r in h.B.Roofs)
            {
                if (r.WorldDir(new Vector3(0f, 1f, 0f)).y < 0.999f) continue;
                Vector3 p = r.Local(at);
                if (Mathf.Abs(p.x) < r.Size.x * 0.5f - 0.2f && Mathf.Abs(p.z) < r.Size.z * 0.5f - 0.2f) return r;
            }
            return null;
        }

        private bool Hangs(House h, Vector3 lo, Vector3 hi) => RoofOver(h, lo) != null && RoofOver(h, hi) == RoofOver(h, lo) && !_map.Blocked(new Bounds((lo + hi) * 0.5f, hi - lo));

        /// <summary>Round air duct with its fan along a long wall, on rods from the purlins.</summary>
        private void Duct(House h)
        {
            var m = DetailModel.Of("duct");
            // first only where the open end can turn up through the roof
            for (int pass = 0; pass < 2; pass++)
            foreach (var s in h.In)
            {
                if (s.Length < 15f) continue;
                Vector3 along = (s.World(1f, 0f, 0f) - s.World(0f, 0f, 0f)).normalized;
                for (int i = 0; i < 12; i++)
                {
                    float x = s.Length * (0.72f - i * 0.04f), y = h.Under - 0.22f - h.B.FloorY;
                    Vector3 c = s.World(x, y, 0.78f), half = new Vector3(Mathf.Abs(along.x) * 3.63f + Mathf.Abs(s.Outward.x) * 0.27f, 0f, Mathf.Abs(along.z) * 3.63f + Mathf.Abs(s.Outward.z) * 0.27f);
                    if (!Hangs(h, c - half + new Vector3(0f, m.Min.y, 0f), c + half - new Vector3(0f, 0.05f, 0f))) continue;
                    // cantilevers on the wall all along
                    float way = s.Way, from = x - way * 2.2f, to = x + way * 2.3f;
                    var run = Rect.MinMaxRect(Mathf.Min(from, to), y - 0.6f, Mathf.Max(from, to), y + 0.08f);
                    if (!s.Free(run, 0.05f)) continue;
                    // the open end turns up and leaves through the roof, where the roof goes that far
                    Vector3 end = s.World(x + way * 4.0f, y - 1.05f, 0.78f);
                    bool elbow = RoofOver(h, end) == RoofOver(h, c) && !_map.Blocked(new Bounds(end + new Vector3(0f, 0.6f, 0f), new Vector3(0.5f, 0.6f, 0.5f)));
                    if (!elbow && pass == 0) continue;
                    var p = Add("duct", s.Space(x, y, 0.78f), 1f, true, RoofOver(h, c));
                    if (p == null) return;
                    p.Shadow = true;
                    p.Side = s; p.At = new Vector2(x, y); p.Out = 0.78f; p.Elbow = elbow;
                    s.Fixes(run, p.Fixes);
                    s.Take(run);
                    return;
                }
            }
        }

        /// <summary>Pipe with a valve that comes out of the wall and goes back into it.</summary>
        private void Run(House h)
        {
            foreach (var s in h.In) if (s.Length > 15f && On(s, "valverun", s.Length * h.Rng.Range(0.4f, 0.6f), 2.95f, 1f, 0f, -0.02f, s.Length * 0.4f) != null) return;
        }

        /// <summary>Dead lamps between those that burn.</summary>
        private void Lamps(House h)
        {
            var m = DetailModel.Of("halllamp");
            var s = h.In[0]; foreach (var w in h.In) if (w.Length > s.Length) s = w;
            Vector3 along = (s.World(1f, 0f, 0f) - s.World(0f, 0f, 0f)).normalized, c = h.B.Centre;
            int n = 0;
            for (int i = 0; i < 6 && n < 2; i++)
            {
                float a = (i % 3 == 0 ? 4f : i % 3 == 1 ? 11.6f : 7.8f) * (i < 3 ? 1f : -1f) * (h.No % 2 == 0 ? 1f : -1f);
                Vector3 at = c + along * a + s.Outward * 0.725f; at.y = h.Under - 0.2f;
                bool near = false;
                foreach (var l in _map.Near(at + new Vector3(0f, -0.9f, 0f), 1.4f)) if (l.Kind == HostKind.Lamp) near = true;
                if (near) continue;
                foreach (var o in _l) if (o.Model.Id == "crane" && Mathf.Abs(Vector3.Dot(o.Middle - at, along)) < 1.6f) near = true;
                if (near || !Hangs(h, at + new Vector3(-0.3f, m.Min.y, -0.3f), at + new Vector3(0.3f, -0.05f, 0.3f))) continue;
                var p = Add("halllamp", DetailSink.Matrix(at, along, new Vector3(0f, 1f, 0f), s.Outward), 1f, true, RoofOver(h, at));
                if (p != null) { n++; p.Side = s; p.At = new Vector2(s.Local(at).x, at.y - s.World(0f, 0f, 0f).y); }
                i = Mathf.Max(i, 2);       // the second one in the other half
            }
        }

        // ------------------------------------------------------------------------------------------------ doors and walls

        private void Doors(House h)
        {
            int no = 0;
            bool lit = false;
            for (int i = 0; i < h.Out.Length; i++)
                foreach (var o in h.B.Walls[i].Openings)
                {
                    if (o.Kind == OpeningKind.Window || o.Kind == OpeningKind.Gap) continue;
                    int k = no++;
                    var u = h.Out[i]; var n = h.In[i];
                    // outside: a light over the door, a flood lamp over the gate; not at each of them
                    if ((k + h.No) % 2 == 0 && !lit)
                    {
                        if (o.Height > 3f) lit = On(u, "flood", o.Rect.center.x, o.Rect.yMax + 0.85f, 1f, 0f, 0f, 0.8f) != null && k > 0;
                        else
                            // higher where a housing of a gate is in the way
                            for (int up = 0; up < 3 && !lit; up++) lit = null != On(u, "seclight", o.Rect.center.x, Mathf.Max(o.Rect.yMax + 0.6f, 2.62f) + up * 0.18f, 1f, 0f, 0f, 0.6f);
                    }
                    // inside beside the frame: fuse box, call point, bulkhead lamp
                    if (k == 0) On(n, "powerbox", o.Rect.xMax + 0.62f, 1.5f, 1f, Flat, 0f, 0.75f);
                    if (k == 1) On(n, "alarm", o.Rect.xMin - 0.42f, 1.42f, 1f, 0f, 0f, 0.5f);
                    if (k == (h.Hall ? 1 : 2)) On(n, "walllamp", o.Rect.center.x + 0.7f, Mathf.Max(o.Rect.yMax + 0.56f, 2.55f), 1f, 0f, 0f, 1f);
                }
        }

        /// <summary>Closed roller shutters on closed walls. The curtain stands 4.5 cm out, the box with the roll is over the heads.</summary>
        private void Shutters(House h)
        {
            int first = h.Rng.Int(0, 4);
            for (int k = 0, n = 0; k < h.Out.Length && n < 2; k++)
            {
                var s = h.Out[(first + k) % h.Out.Length];
                bool door = n == 1;
                float x = s.Length * h.Rng.Range(0.3f, 0.7f);
                if (door) { Vector3 p = s.World(x, 0.6f, 0.4f); if (On(s, "shutdoor", x, _map.FloorAt(p) - s.World(0f, 0f, 0f).y, 1.12f, 0f, DoorOut, s.Length * 0.4f) != null) n++; }
                else if (On(s, "shutwin", x, 0.85f, 1f, 0f, ShutterOut, s.Length * 0.4f) != null) n++;
            }
        }

        /// <summary>Lies in one corner of the floor, lower than a hand is wide over the 15 cm that nobody hides behind.</summary>
        private void Corner(House h)
        {
            string[] what = { "tyre", "sledge", "cement", "crowbar" };
            string id = what[h.No & 3];
            var m = DetailModel.Of(id);
            var s = h.In[h.Rng.Int(0, h.In.Length)];
            float sink = Mathf.Max(0.004f, m.Max.y - 0.146f), r = Mathf.Max(m.Max.x, m.Max.z);
            for (int k = 0; k < h.In.Length * 2; k++)
            {
                var w = h.In[(k / 2 + h.No) % h.In.Length];
                float x = (k & 1) == 0 ? 0.2f + r : w.Length - 0.2f - r;
                if (!w.Free(Rect.MinMaxRect(x - r - 0.05f, 0.1f, x + r + 0.05f, 0.6f), 0.05f)) continue;
                Vector3 c = w.World(x, 0.3f, r + 0.14f);
                c.y = _map.FloorAt(c);
                if (Mathf.Abs(c.y - h.B.FloorY) > 0.12f || _map.Blocked(new Bounds(c + new Vector3(0f, 0.3f, 0f), new Vector3(r * 2f, 0.4f, r * 2f)))) continue;
                DetailHost on = null;
                foreach (var g in _map.Near(c, 0.05f)) if (g.Kind == HostKind.Ground || g.Kind == HostKind.Deck) on = g;
                if (on == null) continue;
                float turn = h.Rng.Range(-0.35f, 0.35f);
                Vector3 X = new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn)), up = new Vector3(0f, 1f, 0f);
                Add(id, DetailSink.Matrix(c - up * sink, X, up, Vector3.Cross(X, up)), 1f, true, on);
                // something beside it, along the wall towards the middle
                string next = id == "tyre" ? (h.Rng.Chance(0.5f) ? "crowbar" : "tyre") : id == "cement" ? "sledge" : "tyre";
                var m2 = DetailModel.Of(next);
                Vector3 along = (w.World(1f, 0f, 0f) - w.World(0f, 0f, 0f)).normalized * ((k & 1) == 0 ? 1f : -1f);
                // tools lie along the wall, tyres side by side
                bool tool = next != "tyre";
                // far enough that the two do not cross, however the first one is turned
                float step = next == "crowbar" ? 0.62f : next == "sledge" ? 0.92f : id == "sledge" ? 0.85f : 0.66f;
                Vector3 c2 = c + along * step;
                c2.y = _map.FloorAt(c2);
                float half = next == "sledge" ? 0.52f : 0.31f;
                if (Mathf.Abs(c2.y - c.y) > 0.05f || _map.Blocked(new Bounds(c2 + new Vector3(0f, 0.3f, 0f), new Vector3(half * 1.6f, 0.4f, half * 1.6f)))) return;
                Vector3 X2 = next == "sledge" ? Vector3.Cross(along, up) : along;
                float t2 = h.Rng.Range(-0.2f, 0.2f);
                X2 = (X2 * Mathf.Cos(t2) + Vector3.Cross(up, X2) * Mathf.Sin(t2)).normalized;
                Add(next, DetailSink.Matrix(c2 - up * Mathf.Max(0.004f, m2.Max.y - 0.146f), X2, up, Vector3.Cross(X2, up)), 1f, true, on);
                return;
            }
        }

        // ------------------------------------------------------------------------------------------------ racks, benches, ruins

        private void Racks()
        {
            int n = 0;
            // a bag, a can or a box by itself looks put there by a machine: cans and ammunition in twos, bags stacked
            string[] what = { "toolbox", "jerrycan", "cement", "ammobox", "jerrycan", "cement", "ammobox" };
            var up = new Vector3(0f, 1f, 0f);
            foreach (var h in _map.Hosts)
            {
                bool shelf = h.Kind == HostKind.Rack && h.Name == "Shelf" && h.Centre.y + h.Size.y * 0.5f - _map.FloorAt(h.Centre + new Vector3(0f, -2.2f, h.Size.z * 0.5f + 0.4f)) > High;
                bool bench = h.Name == "Workbench" && h.Size.y > 0.8f && h.Size.z > 0.7f && h.Indoor;
                if (!shelf && !bench) continue;
                var rng = new DetailRng(h.Seed, 4200);
                Vector3 X = h.ToWorld.GetColumn(0), Z = h.ToWorld.GetColumn(2);
                if (shelf)
                    for (int k = 0; k < 2 && n < 7; k++, n++)
                    {
                        string id = what[n % what.Length];
                        float x = h.Size.x * (k == 0 ? rng.Range(-0.38f, -0.12f) : rng.Range(0.12f, 0.38f)), a = rng.Range(-0.5f, 0.5f) + (id == "cement" ? 1.5f : 0f);
                        Vector3 at = h.World(new Vector3(x, h.Size.y * 0.5f, rng.Range(-0.15f, 0.15f))), q = X * Mathf.Cos(a) + Z * Mathf.Sin(a);
                        Vector3 f = Vector3.Cross(q, up);
                        var first = Add(id, DetailSink.Matrix(at, q, up, f), 1f, h.Indoor, h);
                        if (first == null) continue;
                        var shelfHost = h;
                        if (id == "cement")
                        {
                            float b = a + 0.12f;
                            Vector3 q2 = X * Mathf.Cos(b) + Z * Mathf.Sin(b);
                            var on = DetailSink.Matrix(at + up * 0.165f + q * 0.04f, q2, up, Vector3.Cross(q2, up));
                            _seconds.Add(() => Add(id, on, 1f, shelfHost.Indoor, shelfHost));
                        }
                        else if (id == "jerrycan" || id == "ammobox")
                        {
                            float b = a + rng.Range(-0.1f, 0.1f);
                            Vector3 q2 = X * Mathf.Cos(b) + Z * Mathf.Sin(b);
                            // side by side; towards the middle of the shelf, so that it stays on it
                            Vector3 step = (id == "jerrycan" ? f : q) * (id == "jerrycan" ? 0.2f : 0.11f);
                            if (Vector3.Dot(step, h.Centre - at) < 0f) step = -step;
                            var beside = DetailSink.Matrix(at + step, q2, up, Vector3.Cross(q2, up));
                            _seconds.Add(() => Add(id, beside, 1f, shelfHost.Indoor, shelfHost));
                        }
                    }
                else
                {
                    // the side of the bench that looks into the room
                    float room = _map.Blocked(new Bounds(h.World(new Vector3(0f, 0.6f, h.Size.z * 0.5f + 0.3f)), new Vector3(0.3f, 0.3f, 0.3f))) ? -1f : 1f;
                    float top = h.Size.y * 0.5f;
                    Vector3 z = Z * room, x = Vector3.Cross(up, z);
                    // the chest against the wall, so nobody can stand behind it
                    Add("toolchest", DetailSink.Matrix(h.World(new Vector3(h.Size.x * 0.27f, top, -room * (h.Size.z * 0.5f - 0.22f))), x, up, z), 1f, h.Indoor, h);
                    Add("vice", DetailSink.Matrix(h.World(new Vector3(-h.Size.x * 0.28f, top, room * (h.Size.z * 0.5f - 0.17f))), x, up, z), 1f, h.Indoor, h);
                    // a gas bottle in the middle, against the wall like the chest, where the bench is long enough to leave 45 cm
                    float chest = h.Size.x * 0.27f - DetailModel.Of("toolchest").Max.x, vice = -h.Size.x * 0.28f + DetailModel.Of("vice").Max.x;
                    if (chest - vice >= 0.45f)
                        Add("gasbottle", DetailSink.Matrix(h.World(new Vector3((chest + vice) * 0.5f, top, -room * (h.Size.z * 0.5f - 0.2f))), x, up, z), 1f, h.Indoor, h);
                }
            }
        }

        /// <summary>The ruins round the map, on the side that looks at the play: what a street or a yard has on its walls.</summary>
        private void Edge()
        {
            bool bare = _houses.Count == 0;
            var walls = new List<DetailHost>();
            foreach (var h in _map.Hosts) if (h.Kind == HostKind.OuterWall && h.Height > 3.1f && h.Length > 3.5f) walls.Add(h);
            walls.Sort((a, b) => a.Seed != b.Seed ? a.Seed.CompareTo(b.Seed) : a.Id.CompareTo(b.Id));
            var used = new List<Vector3>();
            int n = 0, most = bare ? 18 : 7;
            string[] what = { "shutdoor", "aircon", "seclight", "shutwin", "flood", "camera", "shutdoor", "powerbox" };
            foreach (var h in walls)
            {
                if (n >= most) break;
                bool close = false;
                foreach (var u in used) if ((u - h.Centre).magnitude < 5.5f) close = true;
                if (close) continue;
                var s = new DetailSide(h, new Vector3(0f, 0f, 0f));
                var rng = new DetailRng(h.Seed, 4300);
                Vector3 foot = s.World(h.Length * 0.5f, 1f, 0.7f);
                float x = h.Length * rng.Range(0.35f, 0.65f), ground = _map.FloorAt(foot) - s.World(h.Length * 0.5f, 0f, 0f).y;
                DetailPlace p = null;
                for (int k = 0; k < what.Length && p == null; k++)
                {
                    string id = what[(n + k) % what.Length];
                    float y = ground + (id == "shutdoor" ? 0f : id == "shutwin" ? 0.85f : id == "aircon" ? 2.72f : id == "powerbox" ? 1.5f : id == "camera" ? 2.5f : id == "seclight" ? 2.58f : 2.5f);
                    p = On(s, id, x, y, id == "shutdoor" ? 1.12f : 1f, id == "powerbox" ? Flat : 0f, id == "shutdoor" ? DoorOut : id == "shutwin" ? ShutterOut : 0f, 1.2f);
                }
                if (p == null) continue;
                p.Shadow = p.Model.Id == "aircon";
                used.Add(h.Centre);
                n++;
            }
        }
    }
}
