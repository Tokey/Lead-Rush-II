using LR2.Combat;
using UnityEngine;

namespace LR2.World.City
{
    /// <summary>
    /// The plan of the map as data: rectangles, floors, openings, stairs, spawns, flags, event footprints, cameras. All lists are in
    /// CityPlan.Data.cs, which <c>Tools/city/plan_draw.py</c> writes after it has drawn and checked the plan: change the script, not the lists.
    /// Metres, x east, z north, origin at the crossing; names begin with S_ (the written half) or N_ (its 180 degree turn).
    /// </summary>
    public static partial class CityPlan
    {
        public const string SceneName = "LR2_Manhattan";

        /// <summary>What a box is. Wall and Edge: upright, up to 0.65 m thick, takes holes. Slab: a floor. Low: cover one shoots over. Lid: the piece
        /// of road the breach takes away.</summary>
        public enum Kind { Wall, Slab, Low, Hard, Edge, Rail, Post, Pier, Column, Beam, Ground, Lid, Sheet }

        public readonly struct Box
        {
            public readonly string name; public readonly Vector3 min, max; public readonly CityMat mat; public readonly SurfaceType surface; public readonly Kind kind;
            public Box(string name, float x0, float y0, float z0, float x1, float y1, float z1, CityMat mat, SurfaceType surface, Kind kind)
            { this.name = name; min = new Vector3(x0, y0, z0); max = new Vector3(x1, y1, z1); this.mat = mat; this.surface = surface; this.kind = kind; }
            public Vector3 Centre => (min + max) * 0.5f;
            public Vector3 Size => max - min;
        }

        public readonly struct Stair
        {
            public readonly string name; public readonly Vector3 foot, head; public readonly float width;
            public Stair(string name, Vector3 foot, Vector3 head, float width) { this.name = name; this.foot = foot; this.head = head; this.width = width; }
        }

        /// <summary>A door (sill 0) or a window. <see cref="at"/>: middle of the opening on the floor, in the middle of the wall's thickness.</summary>
        public readonly struct Opening
        {
            public readonly string block; public readonly int floor; public readonly char side; public readonly Vector3 at; public readonly float width, sill, head;
            public Opening(string block, int floor, char side, Vector3 at, float width, float sill, float head)
            { this.block = block; this.floor = floor; this.side = side; this.at = at; this.width = width; this.sill = sill; this.head = head; }
            public bool IsDoor => sill < 0.05f;
            /// <summary>Out of the building.</summary>
            public Vector3 Out => side == 'N' ? Vector3.forward : side == 'S' ? Vector3.back : side == 'E' ? Vector3.right : Vector3.left;
        }

        public readonly struct Footprint
        {
            public readonly string name; public readonly float x0, z0, x1, z1;
            public Footprint(string name, float x0, float z0, float x1, float z1) { this.name = name; this.x0 = x0; this.z0 = z0; this.x1 = x1; this.z1 = z1; }
            public Vector3 Centre => new Vector3((x0 + x1) * 0.5f, 0f, (z0 + z1) * 0.5f);
            public Vector2 Size => new Vector2(x1 - x0, z1 - z0);
            public bool Holds(Vector3 p, float margin = 0f) => p.x > x0 - margin && p.x < x1 + margin && p.z > z0 - margin && p.z < z1 + margin;
        }

        public readonly struct Cam
        {
            public readonly string name; public readonly Vector3 at; public readonly float yaw, pitch, fov;
            public Cam(string name, Vector3 at, float yaw, float pitch, float fov) { this.name = name; this.at = at; this.yaw = yaw; this.pitch = pitch; this.fov = fov; }
        }

        /// <summary>Height of the street there: 0 on the road, a kerb higher everywhere else, rooms included. Holes are not asked.</summary>
        public static float GroundY(float x, float z) => Mathf.Abs(x) < AvenueKerb || Mathf.Abs(z) < StreetKerb ? 0f : Kerb;

        public static Footprint Block(string name) { foreach (var b in Blocks) if (b.name == name) return b; return default; }
        public static Footprint Event(string name) { foreach (var b in Events) if (b.name == name) return b; return default; }
    }
}
