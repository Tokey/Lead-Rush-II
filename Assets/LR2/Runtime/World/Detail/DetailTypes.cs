using System;
using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.Detail
{
    /// <summary>
    /// 12-23 (user: "All the 3d models in the build, needs much more 3d detail"): what a thing of the map is, for the families that
    /// draw detail on it. Told from its name, place and materials (<see cref="DetailMap"/>), so nothing in the scene files changes.
    /// </summary>
    public enum HostKind
    {
        Other,
        /// <summary>Building wall part (Seg under Wall*), opens cell by cell; add parts only.</summary>
        Wall,
        /// <summary>Ruin at the edge of play (Wall_Edge); add parts only.</summary>
        OuterWall,
        /// <summary>Plank walls of shelters and covers; they open like walls; add parts only.</summary>
        Panel,
        Parapet,
        /// <summary>Spawn baffles and the catwalk screen: long concrete or sheet walls that open; add parts only.</summary>
        Baffle,
        /// <summary>Retaining walls of the Foundry trench; add parts only.</summary>
        Trench,
        Ground, Deck, Roof,
        /// <summary>Steps and the fill under them.</summary>
        Stair,
        /// <summary>Rails, posts and stringers. The bars stay as they are (LR2BentMetal finds them by name); add parts only.</summary>
        Rail,
        Container, Barrier, Block, Column, Crate, Drum, Machine, Furniture, Rack, Shelter, Window, Lamp, Fence, Berm, Station
    }

    /// <summary>What a triangle is drawn with. Host is the first material of the host itself, Host2 and Host3 its next ones. The others
    /// are the shared eight of a map (<see cref="DetailMaterials"/>), all but Wood, Rubber and Glass mapped in world space (Wood: set
    /// <see cref="DetailKit.Grain"/>, boards do it themselves).</summary>
    public enum DetailMat { Host, Host2, Host3, DarkMetal, Rust, Paint, Sheet, Concrete, Wood, Rubber, Glass }

    public static class DetailMaterials
    {
        /// <summary>Name of the shared material, or null for the materials of the host.</summary>
        public static string NameOf(DetailMat m)
        {
            switch (m)
            {
                case DetailMat.DarkMetal: return "M_LR2_DarkMetal";
                case DetailMat.Rust: return "M_LR2_TR_RustPaint";
                case DetailMat.Paint: return "M_LR2_RS_SteelGrey";
                case DetailMat.Sheet: return "M_LR2_WT_Sheet";
                case DetailMat.Concrete: return "M_LR2_TR_WornConcrete";
                case DetailMat.Wood: return "M_LR2_RS_PalletWood";
                case DetailMat.Rubber: return "M_LR2_RS_Rubber";
                case DetailMat.Glass: return "M_LR2_Glass_Dirty";
                default: return null;
            }
        }
    }

    /// <summary>One thing of the map. Numbers only, safe on a worker thread. Host space: metres, origin in the middle of the box, axes
    /// of the thing itself, no scale.</summary>
    public sealed class DetailHost
    {
        public int Id;
        /// <summary>The same on every PC and in every run: from the path and the place.</summary>
        public int Seed;
        public string Name, Path;
        public HostKind Kind;
        /// <summary>The box in metres along the axes of the thing.</summary>
        public Vector3 Size;
        /// <summary>Host space to world, rotation and place only.</summary>
        public Matrix4x4 ToWorld;
        public string[] Materials = Array.Empty<string>();
        /// <summary>Opens cell by cell (CellWall): never replaced, and its pieces need <see cref="DetailSink.Fix(Rect)"/>.</summary>
        public bool Breakable;
        /// <summary>Goes as a whole (DestructibleProp).</summary>
        public bool Destructible;
        /// <summary>Has a collider: rounds and soldiers stop at its box.</summary>
        public bool Solid;
        /// <summary>Under a roof and inside the walls of a building.</summary>
        public bool Indoor;
        /// <summary>The long side runs along z, not x.</summary>
        public bool LengthOnZ;
        /// <summary>Drawn parts without a collider of their own that belong to it (container doors, lamp parts).</summary>
        public DetailPart[] Parts = Array.Empty<DetailPart>();
        /// <summary>For the run time: the thing itself, not used by families.</summary>
        public object Source;

        public float Length => LengthOnZ ? Size.z : Size.x;
        public float Height => Size.y;
        public float Thick => LengthOnZ ? Size.x : Size.z;
        public Vector3 Centre => ToWorld.MultiplyPoint3x4(Vector3.zero);
        public Vector3 World(Vector3 host) => ToWorld.MultiplyPoint3x4(host);
        public Vector3 WorldDir(Vector3 host) => ToWorld.MultiplyVector(host);
        /// <summary>World to host space.</summary>
        public Vector3 Local(Vector3 world) => new Vector3(Dot(0, world), Dot(1, world), Dot(2, world));
        private float Dot(int c, Vector3 w)
        {
            Vector4 a = ToWorld.GetColumn(c), o = ToWorld.GetColumn(3);
            return (w.x - o.x) * a.x + (w.y - o.y) * a.y + (w.z - o.z) * a.z;
        }

        /// <summary>Wall metres to host space: x along the length from the low end, y up from the foot, z out of the face, 0 in the
        /// middle of the thickness (the faces are at +-Thick / 2). The same x and y as CellWall.PlanePoint and as the rects of Fix.</summary>
        public Matrix4x4 WallSpace
        {
            get
            {
                Vector3 x = LengthOnZ ? new Vector3(0f, 0f, 1f) : new Vector3(1f, 0f, 0f), y = new Vector3(0f, 1f, 0f), z = Vector3.Cross(x, y);
                Vector3 o = x * (-Length * 0.5f) + y * (-Height * 0.5f);
                return DetailSink.Matrix(o, x, y, z);
            }
        }

        public bool Has(string materialPart)
        {
            foreach (var m in Materials) if (m.IndexOf(materialPart, StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        public DetailHost Copy() => (DetailHost)MemberwiseClone();
        public override string ToString() => Kind + " " + Path;
    }

    /// <summary>A drawn part of a host, in host space.</summary>
    public sealed class DetailPart
    {
        public string Name;
        public Vector3 Size;
        public Matrix4x4 ToHost;
        public string[] Materials = Array.Empty<string>();
    }

    /// <summary>
    /// Draws one kind of detail. Runs on worker threads, several hosts at the same time: no Unity objects, no static state that changes,
    /// randomness only from <see cref="DetailRng"/> with the seed of the host.
    /// </summary>
    public interface IDetailFamily
    {
        string Id { get; }
        /// <summary>Triangles at level 0 that all of it may have on one map.</summary>
        int Budget { get; }
        bool Takes(DetailHost h, DetailMap map);
        /// <summary>The old look of this host goes to shadows only and the family draws all of it. Refused for things that open or bend.</summary>
        bool Replaces(DetailHost h);
        /// <summary>Its pieces cast the shadow of the hosts it replaces, so the old mesh casts none. For relief that lies inside the old box: it would lie in its shadow.</summary>
        bool OwnShadow { get; }
        /// <summary>0: drawn for itself and merged with its neighbours. Else: all hosts with the same key show one mesh, each with a
        /// renderer of its own; then Draw gets a host with a seed from the key, and no map (null).</summary>
        int Share(DetailHost h);
        void Draw(DetailHost h, DetailMap map, DetailSink s);
    }

    public abstract class DetailFamily : IDetailFamily
    {
        public abstract string Id { get; }
        public abstract int Budget { get; }
        public abstract bool Takes(DetailHost h, DetailMap map);
        public virtual bool Replaces(DetailHost h) => false;
        public virtual bool OwnShadow => false;
        public virtual int Share(DetailHost h) => 0;
        public abstract void Draw(DetailHost h, DetailMap map, DetailSink s);
    }

    /// <summary>Random numbers that are the same on every PC.</summary>
    public struct DetailRng
    {
        private uint _s;
        public DetailRng(int seed) { _s = Mix((uint)seed); if (_s == 0) _s = 0x9E3779B9u; }
        public DetailRng(int seed, int salt) : this(Hash(seed, salt)) { }
        private static uint Mix(uint h) { unchecked { h ^= h >> 16; h *= 0x7FEB352Du; h ^= h >> 15; h *= 0x846CA68Bu; h ^= h >> 16; return h; } }
        public static int Hash(int a, int b) => unchecked((int)Mix((uint)a * 73856093u ^ (uint)b * 19349663u ^ 0x5bd1e995u));
        public static int Hash(string s) { unchecked { uint h = 2166136261u; foreach (char c in s) h = (h ^ c) * 16777619u; return (int)Mix(h); } }
        /// <summary>0 to just under 1.</summary>
        public float Next() { unchecked { _s ^= _s << 13; _s ^= _s >> 17; _s ^= _s << 5; return (_s >> 8) / 16777216f; } }
        public float Range(float a, float b) => a + (b - a) * Next();
        /// <summary>a up to b - 1.</summary>
        public int Int(int a, int b) => b <= a ? a : a + (int)(Next() * (b - a));
        public bool Chance(float p) => Next() < p;
        /// <summary>-1 to 1, mostly small.</summary>
        public float Bell() => (Next() + Next() + Next()) * (2f / 3f) - 1f;
    }

    /// <summary>
    /// Where the levels change. The measure is one pixel of the player's screen (1440 lines, 60 degrees): what is smaller than one pixel
    /// at the nearest place from which a level is seen may go at that level. Unity measures to the middle of the bounds, so the nearest
    /// place is half the size closer.
    /// </summary>
    public sealed class DetailLod
    {
        public const float PixelsPerRadian = 1247f;
        /// <summary>Distance to the middle where level 1, 2, ... begins; entry 0 is 0.</summary>
        public readonly float[] From;
        /// <summary>Metres that are one pixel at the nearest place of the level.</summary>
        public readonly float[] Error;
        public readonly float[] Near;
        /// <summary>Half the size of what the levels are made for.</summary>
        public readonly float Radius;
        public int Levels => From.Length;

        public DetailLod(float radius, params float[] from)
        {
            Radius = radius;
            From = new float[from.Length + 1];
            Error = new float[from.Length + 1];
            Near = new float[from.Length + 1];
            Near[0] = 1.25f;
            Error[0] = Near[0] / PixelsPerRadian;
            for (int i = 0; i < from.Length; i++)
            {
                From[i + 1] = from[i];
                Near[i + 1] = Mathf.Max(Near[i] * 1.5f, from[i] - radius);
                Error[i + 1] = Near[i + 1] / PixelsPerRadian;
            }
        }

        /// <summary>Edge of the cells that merged detail is put in, and their levels.</summary>
        public const float CellSize = 5.5f;
        public static readonly DetailLod Cell = new DetailLod(3.9f, 9f, 18f, 36f, 72f);
        /// <summary>Levels of a thing that is one mesh of its own (a wreck): they begin sooner, it is seen whole and mostly from far.</summary>
        public static readonly DetailLod Whole = new DetailLod(3.9f, 6f, 10f, 19f, 45f);
        private static readonly DetailLod s_large = new DetailLod(3.6f, 9f, 18f, 36f, 72f), s_mid = new DetailLod(1.8f, 7f, 14f, 28f, 56f),
            s_small = new DetailLod(0.8f, 5f, 10f, 20f, 40f), s_tiny = new DetailLod(0.3f, 4f, 8f, 16f);

        /// <summary>Levels of a thing with a renderer of its own, by half the diagonal of its box.</summary>
        public static DetailLod For(float radius) => radius > 2.5f ? s_large : radius > 1f ? s_mid : radius > 0.4f ? s_small : s_tiny;

        public int LevelAt(float distanceToMiddle)
        {
            int l = 0;
            while (l + 1 < From.Length && distanceToMiddle >= From[l + 1]) l++;
            return l;
        }
    }
}
