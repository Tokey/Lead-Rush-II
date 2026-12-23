using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>A building in its own metres, for what hangs under its roof and runs along its walls: x along the longer side, z across,
    /// y the height of the world, origin in the middle. Used by the roofs and the services.</summary>
    internal sealed class DetailHouse
    {
        public DetailBuilding B;
        public Matrix4x4 ToWorld;
        private Matrix4x4 _toHouse;
        /// <summary>Half the room (inner faces) and half the outside (outer faces).</summary>
        public float Hx, Hz, Ox, Oz;
        /// <summary>Underside and top of the roof, top of the floor.</summary>
        public float Under, Top, Floor;
        /// <summary>Half the size of the roof from edge to edge.</summary>
        public float Ex, Ez;
        /// <summary>A hall with a steel roof; else a house with a concrete slab.</summary>
        public bool Steel;
        /// <summary>The parts of the roof, x and z of the house.</summary>
        public readonly List<Rect> Roofs = new List<Rect>();
        public readonly List<DetailHost> RoofHosts = new List<DetailHost>();
        /// <summary>Never breaks, so what belongs to no wall is held by it.</summary>
        public DetailHost Anchor;
        public int Seed => B.Seed;

        public Vector3 World(Vector3 p) => ToWorld.MultiplyPoint3x4(p);
        public Vector3 Local(Vector3 world) => _toHouse.MultiplyPoint3x4(world);
        public Vector3 LocalDir(Vector3 world) => _toHouse.MultiplyVector(world);
        public bool Roofed(float x, float z) { foreach (var r in Roofs) if (x > r.xMin && x < r.xMax && z > r.yMin && z < r.yMax) return true; return false; }

        /// <summary>The floor slab or ground under the middle of a building; it draws for the whole building.</summary>
        public static DetailHost AnchorOf(DetailMap map, DetailBuilding b)
        {
            DetailHost best = null;
            foreach (var h in map.Hosts)
            {
                if (h.Kind != HostKind.Ground) continue;
                Vector3 p = h.Local(b.Centre);
                if (Mathf.Abs(p.x) > h.Size.x * 0.5f || Mathf.Abs(p.z) > h.Size.z * 0.5f || Mathf.Abs(p.y) > 1.5f) continue;
                if (best == null || h.Size.x * h.Size.z < best.Size.x * best.Size.z) best = h;
            }
            return best ?? b.First;
        }

        public static DetailHouse Of(DetailMap map, DetailBuilding b)
        {
            if (b.Walls.Count < 4 || b.Roofs.Count == 0) return null;
            var c = new DetailHouse { B = b, Anchor = AnchorOf(map, b) };
            Vector3 x = b.Walls[0].ToWorld.GetColumn(0), up = new Vector3(0f, 1f, 0f);
            if (x.x + x.z < 0f) x = -x;
            float lx = 0f, lz = 0f;
            Vector3 z = Vector3.Cross(x, up);
            foreach (var w in b.Walls) if (Mathf.Abs(Vector3.Dot(w.ToWorld.GetColumn(0), x)) > 0.7f) lx = Mathf.Max(lx, w.Length); else lz = Mathf.Max(lz, w.Length);
            if (lz > lx) { x = z.x + z.z < 0f ? -z : z; z = Vector3.Cross(x, up); }
            Vector3 mid = b.Centre; mid.y = 0f;
            c.ToWorld = DetailSink.Matrix(mid, x, up, z);
            c._toHouse = DetailSink.Inverse(c.ToWorld);
            c.Hx = c.Hz = 1e9f;
            foreach (var w in b.Walls)
            {
                Vector3 n = c.LocalDir(w.Outward), p = c.Local(w.World(w.Length * 0.5f, 0f, 0f));
                if (Mathf.Abs(n.x) > 0.7f) { c.Hx = Mathf.Min(c.Hx, Mathf.Abs(p.x) - w.Thick * 0.5f); c.Ox = Mathf.Max(c.Ox, Mathf.Abs(p.x) + w.Thick * 0.5f); }
                else { c.Hz = Mathf.Min(c.Hz, Mathf.Abs(p.z) - w.Thick * 0.5f); c.Oz = Mathf.Max(c.Oz, Mathf.Abs(p.z) + w.Thick * 0.5f); }
            }
            if (c.Hx > 1e8f || c.Hz > 1e8f) return null;
            float top = -1e9f;
            foreach (var r in b.Roofs) top = Mathf.Max(top, r.Centre.y + r.Size.y * 0.5f);
            foreach (var r in b.Roofs)
            {
                // a panel that fell in lies lower or aslant and is no roof
                if (r.WorldDir(up).y < 0.999f || r.Centre.y + r.Size.y * 0.5f < top - 0.3f) continue;
                Vector3 p = c.Local(r.Centre), q = c.LocalDir(r.WorldDir(new Vector3(1f, 0f, 0f)));
                float hx = (Mathf.Abs(q.x) > 0.7f ? r.Size.x : r.Size.z) * 0.5f, hz = (Mathf.Abs(q.x) > 0.7f ? r.Size.z : r.Size.x) * 0.5f;
                c.Roofs.Add(Rect.MinMaxRect(p.x - hx, p.z - hz, p.x + hx, p.z + hz));
                c.RoofHosts.Add(r);
                c.Ex = Mathf.Max(c.Ex, Mathf.Max(p.x + hx, hx - p.x)); c.Ez = Mathf.Max(c.Ez, Mathf.Max(p.z + hz, hz - p.z));
                c.Top = r.Centre.y + r.Size.y * 0.5f; c.Under = r.Centre.y - r.Size.y * 0.5f;
                c.Steel |= r.Has("LR2_Roof");
            }
            if (c.Roofs.Count == 0) return null;
            c.Floor = map.FloorAt(c.World(new Vector3(0f, b.FloorY + 0.1f, 0f)));
            return c;
        }

        /// <summary>The wall whose outside looks along (x, z) of the house, and the point of the house in its metres.</summary>
        public DetailWall Wall(float x, float z)
        {
            foreach (var w in B.Walls) { Vector3 n = LocalDir(w.Outward); if (n.x * x + n.z * z > 0.7f) return w; }
            return null;
        }
        public Vector2 On(DetailWall w, Vector3 house) { Vector3 p = DetailSink.Inverse(w.ToWorld).MultiplyPoint3x4(World(house)); return new Vector2(p.x, p.y); }

        /// <summary>Place for something upright on the outside (or inside) of a wall, near x or z = <paramref name="want"/>: no opening, nothing in
        /// front. Returns the coordinate along the wall, or NaN.</summary>
        public float Free(DetailMap map, float nx, float nz, float want, float step, int tries, float half, float y0, float y1, bool outside, float deep = 0.12f)
        {
            var w = Wall(nx, nz);
            if (w == null) return float.NaN;
            for (int i = 0; i < tries; i++)
            {
                float v = want + step * i, side = outside ? 1f : -1f, wall = Mathf.Abs(nx) > 0.5f ? (outside ? Ox : Hx) : (outside ? Oz : Hz);
                Vector3 p = Mathf.Abs(nx) > 0.5f ? new Vector3(nx * wall, 0f, v) : new Vector3(v, 0f, nz * wall);
                Vector2 q = On(w, p);
                if (!w.Free(Rect.MinMaxRect(q.x - half, 0.01f, q.x + half, w.Height), 0.04f)) continue;
                Vector3 mid = p + new Vector3(nx, 0f, nz) * (side * (deep * 0.5f + 0.03f)); mid.y = (y0 + y1) * 0.5f;
                Vector3 e = Mathf.Abs(nx) > 0.5f ? new Vector3(deep, y1 - y0, half * 2f) : new Vector3(half * 2f, y1 - y0, deep);
                Vector3 d = ToWorld.MultiplyVector(e);
                if (map.Blocked(new Bounds(World(mid), new Vector3(Mathf.Abs(d.x), Mathf.Abs(d.y), Mathf.Abs(d.z))))) continue;
                return v;
            }
            return float.NaN;
        }
    }

    /// <summary>One building while it is drawn. Points are in metres of the house.</summary>
    internal sealed class DetailWork
    {
        public readonly DetailHouse C; public readonly DetailMap Map; public readonly DetailSink S;
        /// <summary>Drawn for the roof that will break, and only what goes with it.</summary>
        public readonly bool Falls;
        public DetailWork(DetailHouse c, DetailMap map, DetailSink s, bool falls) { C = c; Map = map; S = s; Falls = falls; s.AtWorld(c.ToWorld); }
        /// <summary>Begins a piece that a wall holds, not the roof. Call Hold for it.</summary>
        public bool OnWall(DetailMat mat, float endsAt = 0f, bool shadow = false, bool indoor = false)
        {
            if (Falls) return false;
            S.Begin(mat, shadow, endsAt, indoor);
            return true;
        }
        public DetailRng Rng(int salt) => new DetailRng(C.Seed, salt);

        /// <summary>Begins a piece round this point, if it is of the part (falls or stays) that is drawn now.</summary>
        public bool Piece(DetailMat mat, Vector3 at, float radius, float endsAt = 0f, bool shadow = false, bool indoor = true)
        {
            if (DetailFalls.Hits(Map, C.World(at), radius) != Falls) return false;
            S.Begin(mat, shadow, endsAt, indoor);
            return true;
        }

        /// <summary>Holds the piece on the wall that looks along (nx, nz), over an area in metres round a point of the house.</summary>
        public bool Hold(float nx, float nz, Vector3 at, float wide, float high)
        {
            // what goes with the roof must not be kept by the wall
            if (Falls) return true;
            var w = C.Wall(nx, nz);
            if (w == null) return false;
            Vector2 p = C.On(w, at);
            w.Fix(S, Rect.MinMaxRect(p.x - wide * 0.5f, p.y - high * 0.5f, p.x + wide * 0.5f, p.y + high * 0.5f));
            return true;
        }
    }

    /// <summary>
    /// Where a falling structure goes through a roof (LR2Levolution: chimney of the Foundry, LR2BigFall: crane of Deadsector; the numbers
    /// are those of their sites). What is drawn there belongs to the roof itself and goes when the roof is broken; the rest stays.
    /// </summary>
    internal static class DetailFalls
    {
        private readonly struct Hole
        {
            public readonly string Map; public readonly float X, Z, Azimuth, Long, Wide;
            public Hole(string map, float x, float z, float azimuth, float l, float w) { Map = map; X = x; Z = z; Azimuth = azimuth; Long = l; Wide = w; }
        }
        private static readonly Hole[] s_holes =
        {
            new Hole("Foundry", -8.2f, 17.1f, 63f, 3.9f, 1.7f),
            new Hole("Deadsector", -22.2f, 20.98f, 138.1f, 2.3f, 1.7f)
        };

        /// <summary>Does something of this radius reach into a place where a roof may break? The edge of the hole is ragged, so a fifth more.</summary>
        public static bool Hits(DetailMap map, Vector3 world, float radius)
        {
            foreach (var h in s_holes)
            {
                if (map.Name.IndexOf(h.Map, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                float a = h.Azimuth * Mathf.Deg2Rad, dx = world.x - h.X, dz = world.z - h.Z, sin = Mathf.Sin(a), cos = Mathf.Cos(a);
                float l = Mathf.Max(0f, Mathf.Abs(dx * sin + dz * cos) - radius) / (h.Long * 1.2f), w = Mathf.Max(0f, Mathf.Abs(dx * cos - dz * sin) - radius) / (h.Wide * 1.2f);
                if (l * l * l * l + w * w < 1f) return true;
            }
            return false;
        }

        /// <summary>The roof of this building that will break, or null.</summary>
        public static DetailHost RoofOf(DetailMap map, DetailBuilding b)
        {
            foreach (var h in s_holes)
            {
                if (map.Name.IndexOf(h.Map, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                foreach (var r in b.Roofs) { Vector3 p = r.Local(new Vector3(h.X, r.Centre.y, h.Z)); if (Mathf.Abs(p.x) < r.Size.x * 0.5f && Mathf.Abs(p.z) < r.Size.z * 0.5f && Mathf.Abs(p.y) < 1f) return r; }
            }
            return null;
        }
    }
}
