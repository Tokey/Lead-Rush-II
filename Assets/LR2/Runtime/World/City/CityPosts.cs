using LR2.AI;
using LR2.Core;
using UnityEngine;

namespace LR2.World.City
{
    /// <summary>B426: the jobs of the bots away from the street (<see cref="BotPosts"/>): windows, gaps and columns to hold, and ways round through the
    /// station, over the deck and through the frame. South half written, the north half is its 180 degree turn, as in the plan. Made when the map
    /// starts, trial and baked scene alike; not in a duel, where two people must find each other.</summary>
    public static class CityPosts
    {
        public static void Build()
        {
            BotPosts.Clear();
            if (CitySpawnSet.Two) return;
            float g = CityPlan.Kerb, f2 = CityPlan.Floor2, f3 = CityPlan.Floor3, low = CityPlan.Station;
            BotPosts.Listen();
            BotPosts.MiddleRadius = 17f;
            BotPosts.Share = LR2RunFlags.Number("-lr2CityPostShare", BotPosts.Share);

            // from these places on the west side one sees those on the east side past the T-walls: six seconds of sprint from the corner blocks
            BotPosts.Opening = new[] { V(-12f, g, -2f), V(-10f, g, -3.4f), V(-8f, 0f, -4.2f), V(-12f, g, 3f), V(-10f, g, 1.6f), V(-13.5f, g, -5f),
                V(12f, g, 2f), V(10f, g, 3.4f), V(8f, 0f, 4.2f), V(12f, g, -3f), V(10f, g, -1.6f), V(13.5f, g, 5f) };

            // half a metre behind the sill, beside the middle of the window: there one sees three times as much of the crossing as a step further back
            Stand("corner, crossing", 1.4f, -16f, f2, -12.5f);
            Stand("corner, crossing", 1.2f, -17.6f, f2, -9.9f);
            Stand("corner, plank door", 0.9f, -20.3f, f2, -9.6f);
            Stand("corner, avenue", 1.1f, -16f, f2, -16.5f);
            Stand("corner, avenue", 1f, -16f, f2, -22.2f);
            Stand("corner, top", 1f, -16f, f3, -11.5f);
            Stand("corner, top", 0.9f, -16f, f3, -19.6f);
            Stand("corner, street", 0.5f, -27.1f, f2, -9.9f);
            Stand("diner, crossing", 1.4f, 16f, f2, -16.1f);
            Stand("diner, crossing", 1.3f, 18.1f, f2, -13.9f);
            Stand("diner, street", 0.8f, 22.1f, f2, -13.9f);
            Stand("diner, avenue", 0.9f, 16f, f2, -20.6f);
            Stand("diner, avenue", 0.9f, 16f, f2, -24.6f);
            Stand("deck end", 1.2f, -18.3f, f2, -1f);          // behind the barrier
            Stand("deck end", 0.9f, -16.6f, f2, 1.7f);
            Stand("frame", 0.4f, 25f, f2, -33.7f);
            Stand("frame", 0.4f, 25f, f2, -43.2f);
            Stand("depot", 0.4f, -24f, f2, -41.9f);
            Stand("depot", 0.4f, -24f, f2, -45.6f);
            Stand("station", 0.8f, -9.7f, low, -15.2f);          // columns at the feet of the stairs
            Stand("station", 0.8f, -7.4f, low, -3f);

            // ways round. A way begins near the corner block or the depot of one side and ends on the other one's ground
            Way("station to the far shop", 1.2f, V(-15.4f, low, -25.7f), V(-7.2f, low, -10f), V(1f, low, 4f), V(8f, low, 20f), V(15.4f, low, 25.7f), V(22.8f, g, 25.7f));
            Way("station to the avenue", 1.1f, V(-15.4f, low, -25.7f), V(0f, low, -17.4f), V(8.2f, low, -24.4f), V(12f, g, -15.5f));
            Way("station to the far stair", 1.1f, V(-15.4f, low, -25.7f), V(-7.2f, low, -8f), V(-10.4f, low, 12f), V(-10.6f, low, 24.6f), V(-12f, g, 15.5f));
            Way("station from the avenue", 1.1f, V(12f, low, -26f), V(6f, low, -14f), V(0.8f, low, 4f), V(8f, low, 20f), V(15.4f, low, 25.7f), V(22.8f, g, 25.7f));
            Way("station, stair to stair", 1f, V(12f, low, -26f), V(4f, low, -6f), V(-6.6f, low, 10f), V(-11.5f, low, 27f), V(-12f, g, 15.5f));
            Way("over the deck", 1.1f, V(-20f, f2, -7f), V(-22f, f2, -1.4f), V(-31f, f2, 1.4f), V(-31f, 0f, 4.6f));
            Way("deck to the crossing", 0.8f, V(-20f, f2, -7f), V(-18.3f, f2, -1f), V(-13f, g, 0f));
            Way("up the deck stair", 0.8f, V(-43f, f2, -4f), V(-34f, f2, -1.4f), V(-22f, f2, -1.4f), V(-20f, f2, -7f), V(-20f, f2, -13f));
            Way("through the frame", 0.7f, V(41.6f, f2, -37.6f), V(33f, f2, -40f), V(26f, f2, -38f), V(22.6f, g, -38f));
            Way("through the diner", 0.7f, V(28.8f, f2, -17.6f), V(22.5f, f2, -18f), V(17.5f, f2, -25.4f), V(17.5f, g, -28.8f));
        }

        private static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
        private static Vector3 Turn(Vector3 p) => new Vector3(-p.x, p.y, -p.z);

        private static void Stand(string group, float weight, float x, float y, float z)
        {
            foreach (int k in new[] { 1, -1 })
            {
                var at = new Vector3(x * k, y, z * k);
                var watch = Views(at);
                if (watch.Length == 0) { Debug.LogWarning($"[LR2] CITY post {group} {at} sees nothing"); continue; }
                BotPosts.Stands.Add(new BotPosts.Stand { group = (k > 0 ? "south " : "north ") + group, at = at, watch = watch, weight = weight });
            }
        }

        /// <summary>What one sees from there: of every sixth of a quarter turn the open place nearest to 24 m, on the ground, on the decks or in the hall.</summary>
        private static Vector3[] Views(Vector3 at)
        {
            var best = new System.Collections.Generic.Dictionary<int, (float cost, Vector3 p)>();
            Vector3 eye = at + Vector3.up * 1.55f;
            bool below = at.y < -1f;
            for (float x = -42f; x <= 42f; x += 3f)
                for (float z = -45f; z <= 45f; z += 3f)
                {
                    if (below && (Mathf.Abs(x) > 13f || Mathf.Abs(z) > 29f)) continue;
                    var p = new Vector3(x, below ? CityPlan.Station : CityPlan.GroundY(x, z), z);
                    float d = Vector3.Distance(p, at);
                    if (d < 9f || d > 48f || Physics.Linecast(eye, p + Vector3.up * 1.3f, LR2Layers.VisionMask, QueryTriggerInteraction.Ignore)) continue;
                    int sector = Mathf.FloorToInt(Mathf.Atan2(x - at.x, z - at.z) * Mathf.Rad2Deg / 15f);
                    float cost = Mathf.Abs(d - 24f);
                    if (!best.TryGetValue(sector, out var b) || cost < b.cost) best[sector] = (cost, p);
                }
            var l = new System.Collections.Generic.List<Vector3>();
            foreach (var b in best.Values) l.Add(b.p);
            return l.ToArray();
        }

        private static void Way(string name, float weight, params Vector3[] at)
        {
            BotPosts.Ways.Add(new BotPosts.Way { name = "south " + name, at = at, weight = weight });
            BotPosts.Ways.Add(new BotPosts.Way { name = "north " + name, at = System.Array.ConvertAll(at, Turn), weight = weight });
        }
    }
}
