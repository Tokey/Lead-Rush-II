using System.Collections.Generic;
using UnityEngine;

namespace LR2.World.City
{
    /// <summary>Where the things of the dressing stand. The generator draws from these lists, and what lives at run time (lamps, fires, steam) reads the
    /// same ones, so the baked scene needs nothing else.</summary>
    public static partial class CityDressing
    {
        /// <summary>Boxes of the plan that the dressing draws as what they are; the core gives them a collider only.</summary>
        private static readonly HashSet<string> s_owned = new HashSet<string>
        {
            "Bus", "BoxTruck", "TWall_Lot1", "TWall_Lot2", "TWall_Checkpoint", "TWall_Crossing", "Van1", "Van2", "Kiosk", "CraneMast", "Generator1", "Generator2",
            "Skip1", "Skip2", "Barrier1", "Barrier2", "Barrier3", "Barrier4", "Barrier5", "Sandbags1", "Sandbags2", "Planter1", "Planter2", "Taxi1", "Taxi2",
            "Sub_RailW", "Sub_RailE", "Sub_RailS", "Deck_LandingRail", "Edge_S_Ave", "Edge_W_Street", "Edge_E_Street",
            // the turned half has its own compass
            "Edge_N_Ave", "Sub_RailN", "Taxi3", "Deck_Van", "Deck_TWall", "Deck_Barrier"
        };
        public static bool Owns(string name) => name.Length > 2 && (name[0] == 'S' || name[0] == 'N') && name[1] == '_' && (s_owned.Contains(name.Substring(2)) || name.Contains("Rail"));

        /// <summary>One thing of the south half; it stands turned by 180 degrees in the north half as well.</summary>
        private static IEnumerable<Vector3> Both(Vector3[] list) { foreach (var p in list) { yield return p; yield return new Vector3(-p.x, p.y, -p.z); } }

        // x, height of the foot, z
        internal static readonly Vector3[] AvenueLamps = { new Vector3(9.6f, 0.15f, -13.8f), new Vector3(-9.6f, 0.15f, -26.5f), new Vector3(9.6f, 0.15f, -31f), new Vector3(-9.6f, 0.15f, -42f), new Vector3(9.6f, 0.15f, -46.4f) };
        internal static readonly Vector3[] StreetLamps = { new Vector3(-19f, 0.15f, -5.5f), new Vector3(-33.6f, 0.15f, -5.5f), new Vector3(20f, 0.15f, -5.5f), new Vector3(36f, 0.15f, -5.5f) };
        internal static readonly Vector3[] Signals = { new Vector3(-9.6f, 0.15f, -5.7f), new Vector3(9.6f, 0.15f, -5.7f) };
        internal static readonly Vector3[] Hydrants = { new Vector3(-9.9f, 0.15f, -30.4f), new Vector3(16.5f, 0.15f, -5.75f), new Vector3(29.5f, 0.15f, -5.75f) };
        internal static readonly Vector3[] Stacks = { new Vector3(-1.2f, 0f, -9f), new Vector3(-27.5f, 0f, -1.6f) };
        internal static readonly Vector3[] Barrels = { new Vector3(13.8f, 0.15f, -30.5f), new Vector3(-21.3f, 0.15f, -40.4f), new Vector3(22.2f, 0.15f, -8.3f), new Vector3(5.2f, 0f, -42.5f) };
        internal const float LampHigh = 8.6f, LampReach = 2.6f, SignalHigh = 6.1f, SignalReach = 5.4f;

        internal struct LampAt { public Vector3 at, over; public bool lit, torn, fault; public float lean, tilt; }
        /// <summary>The lamps of both streets: which burn, which flicker, which are down.</summary>
        internal static IEnumerable<LampAt> Lanterns()
        {
            int n = 0;
            foreach (var p in Both(AvenueLamps)) { yield return new LampAt { at = p, over = new Vector3(-Mathf.Sign(p.x), 0f, 0f), lit = n != 3 && n != 5 && n != 6, torn = n == 5, fault = n == 2, tilt = n == 2 ? -4f : 0f }; n++; }
            foreach (var p in Both(StreetLamps)) { yield return new LampAt { at = p, over = new Vector3(0f, 0f, -Mathf.Sign(p.z)), lit = n % 5 != 2, fault = n == 14, tilt = n == 12 ? 6f : 0f }; n++; }
        }

        public readonly struct Post
        {
            public readonly string name; public readonly Vector3 centre, size;
            public Post(string name, Vector3 centre, Vector3 size) { this.name = name; this.centre = centre; this.size = size; }
        }

        /// <summary>Thin things a player can run against that <see cref="CityPlan"/> does not know: the lane of the plan takes them over.</summary>
        public static IEnumerable<Post> Posts()
        {
            Post At(string n, Vector3 p, float w, float h) => new Post(n, p + Vector3.up * (h * 0.5f), new Vector3(w, h, w));
            foreach (var p in Both(AvenueLamps)) yield return At("LampPost", p, 0.22f, 4f);
            foreach (var p in Both(StreetLamps)) yield return At("LampPost", p, 0.22f, 4f);
            foreach (var p in Both(Signals)) yield return At("SignalPost", p, 0.26f, 4f);
            foreach (var p in Both(Hydrants)) yield return At("Hydrant", p, 0.34f, 0.8f);
            foreach (var p in Both(Stacks)) yield return At("SteamStack", p, 0.56f, 2.5f);
            foreach (var p in Both(Barrels)) yield return At("Barrel", p, 0.6f, 0.9f);
            foreach (var p in Both(ShedPosts)) yield return At("ShedPost", p, 0.1f, 2.9f);
            foreach (var p in Both(GatePosts)) yield return At("GatePost", p, 0.22f, 3.3f);
        }
        internal static readonly Vector3[] ShedPosts = { new Vector3(-32f, 0.15f, -6.4f), new Vector3(-29.6f, 0.15f, -6.4f), new Vector3(-27.2f, 0.15f, -6.4f), new Vector3(-24.8f, 0.15f, -6.4f), new Vector3(-22.4f, 0.15f, -6.4f), new Vector3(-20f, 0.15f, -6.4f) };
        internal static readonly Vector3[] GatePosts = { new Vector3(-3.15f, 0f, -43.7f), new Vector3(-9.2f, 0.15f, -43.7f) };

        /// <summary>A fire: foot, height and width of the flames, candela, reach of its light, seen from far.</summary>
        internal readonly struct FireSpot
        {
            public readonly Vector3 at; public readonly float high, wide, candela, range; public readonly bool tall;
            public FireSpot(float x, float y, float z, float high, float wide, float candela, float range, bool tall = false) { at = new Vector3(x, y, z); this.high = high; this.wide = wide; this.candela = candela; this.range = range; this.tall = tall; }
        }
        internal static IEnumerable<FireSpot> Fires()
        {
            foreach (var b in Both(Barrels)) yield return new FireSpot(b.x, b.y + 0.82f, b.z, 0.85f, 0.42f, 5000f, 9f);
            foreach (var f in s_fires) yield return f;
        }
        private static readonly FireSpot[] s_fires =
        {
            // the burnt bus, a car of the ring behind each end wall, the heaps
            new FireSpot(0.6f, 0.9f, -25.7f, 1.7f, 1.0f, 14000f, 14f),
            new FireSpot(3f, 1.5f, -58f, 4.2f, 2.2f, 26000f, 26f, true), new FireSpot(-6f, 2.8f, 63f, 5.0f, 2.6f, 30000f, 28f, true),
            new FireSpot(-6.5f, 0.6f, -72f, 3.4f, 1.8f, 16000f, 22f, true), new FireSpot(5f, 0.6f, 77f, 3.6f, 1.9f, 16000f, 22f, true),
            new FireSpot(-58f, 1.4f, -1.5f, 4.0f, 2.1f, 24000f, 24f, true), new FireSpot(58f, 1.4f, 1.5f, 4.0f, 2.1f, 24000f, 24f, true),
            // storeys that burn: the tower over the lobby, both sides one sees from the crossing, and fronts along the avenue
            new FireSpot(-29f, 24.2f, 30.0f, 4.2f, 2.6f, 26000f, 26f, true), new FireSpot(-23.2f, 43.8f, 37f, 4.6f, 2.8f, 30000f, 30f, true),
            new FireSpot(14.6f, 26.2f, 14.5f, 3.6f, 2.0f, 18000f, 20f), new FireSpot(14.7f, 33f, 66f, 4.4f, 2.6f, 24000f, 26f, true),
            new FireSpot(-14.7f, 22f, -62f, 4.2f, 2.4f, 24000f, 26f, true), new FireSpot(-14.7f, 51f, -84f, 4.6f, 2.8f, 24000f, 28f, true),
            new FireSpot(1.5f, 0.6f, 98f, 5.0f, 2.4f, 26000f, 26f, true), new FireSpot(-2f, 0.6f, -101f, 5.0f, 2.4f, 26000f, 26f, true),
        };

        /// <summary>Feet of the tall smoke in the ring: place, height, seed.</summary>
        internal static readonly Vector3[] Smokes = { new Vector3(3f, 2f, -60f), new Vector3(-6f, 3f, 64f), new Vector3(-62f, 1.5f, -2f), new Vector3(66f, 24f, 40f), new Vector3(-70f, 30f, -48f), new Vector3(1.5f, 1f, 99f) };

        internal readonly struct Jet
        {
            public readonly Vector3 at, way; public readonly float strength;
            public Jet(float x, float y, float z, Vector3 way, float strength) { at = new Vector3(x, y, z); this.way = way; this.strength = strength; }
        }
        internal static IEnumerable<Jet> Jets()
        {
            foreach (var s in Both(Stacks)) yield return new Jet(s.x, s.y + 2.45f, s.z, Vector3.up, 1f);
            yield return new Jet(-9.9f, 0.5f, -30.4f, new Vector3(1f, 0.25f, 0.1f), 0.7f);
            yield return new Jet(6.2f, 0.02f, 21f, Vector3.up, 0.55f);
        }

        /// <summary>Ends of cut cables that spit.</summary>
        internal static readonly Vector3[] CutEnds = { new Vector3(7.4f, 3.6f, -31.5f), new Vector3(-7.1f, 3.1f, 14.6f), new Vector3(-22.5f, 3.5f, 3.7f), new Vector3(24f, 3.8f, -4.4f) };

        /// <summary>The two display walls that event D tears off: middle of the face and where it looks. The objects are called Screen_D1 and Screen_D2.</summary>
        internal static readonly Vector3[] DropScreens = { new Vector3(-14.1f, 17.4f, -17.6f), new Vector3(14.1f, 17.4f, 17.6f) };

        internal readonly struct Wall
        {
            public readonly Vector3 at; public readonly float yaw, wide, high; public readonly int picture;
            public Wall(float x, float y, float z, float yaw, float wide, float high, int picture) { at = new Vector3(x, y, z); this.yaw = yaw; this.wide = wide; this.high = high; this.picture = picture; }
        }
        /// <summary>The other display walls. Picture: 0 quiet, 1 care, 2 warning, 3 tall, 4 dead.</summary>
        internal static readonly Wall[] Screens =
        {
            new Wall(14.1f, 26f, -36f, -90f, 8f, 14.4f, 3), new Wall(-14.1f, 27f, 38f, 90f, 8f, 14.4f, 3),
            new Wall(-14.1f, 30f, -58f, 90f, 18f, 11.5f, 1), new Wall(14.1f, 32f, 60f, -90f, 18f, 11.5f, 0),
            new Wall(14.1f, 24f, -84f, -90f, 13f, 23.4f, 3), new Wall(-14.1f, 44f, 92f, 90f, 24f, 15.4f, 1),
            new Wall(-56f, 21f, -8.2f, 0f, 14f, 5.9f, 2), new Wall(57f, 21f, 8.2f, 180f, 14f, 5.9f, 2),
            new Wall(-6.2f, 3.9f, -43.7f, 0f, 3.4f, 1.43f, 2), new Wall(6.2f, 3.9f, 43.7f, 180f, 3.4f, 1.43f, 2),
        };

        /// <summary>Drones of the patrol: middle of the round, half length and width of it, height.</summary>
        internal static readonly Vector4[] Patrols = { new Vector4(0f, -6f, 9f, 46f), new Vector4(4f, 8f, 52f, 6f), new Vector4(-2f, 20f, 7f, 78f) };
    }
}
