using System.Collections.Generic;
using LR2.AI;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World.Jungle
{
    public static class JungleGameplay
    {
        public static void Build(JungleContext c)
        {
            Physics.SyncTransforms();
            var home = JungleContext.Child(c.Gameplay, "Spawns");
            var sets = home.gameObject.AddComponent<JungleSpawnSet>();
            sets.team = Set(home, "Team", (JunglePlan.TeamA, TeamId.Alpha), (JunglePlan.TeamB, TeamId.Bravo));
            sets.back = Set(home, "TeamBack", (JunglePlan.BackA, TeamId.Alpha), (JunglePlan.BackB, TeamId.Bravo));
            sets.duel = Set(home, "Duel", (JunglePlan.Duel, TeamId.None));
            sets.ffa = Set(home, "FreeForAll", (JunglePlan.Ffa, TeamId.None));

            var flags = JungleContext.Child(c.Gameplay, "Flags");
            for (int i = 0; i < JunglePlan.Flags.Length; i++)
            {
                var go = new GameObject("FlagAnchor_" + JunglePlan.FlagNames[i].Replace(" ", ""));
                go.transform.SetParent(flags, false);
                go.transform.position = JunglePlan.Flags[i];
                go.AddComponent<FlagAnchor>().sectorName = JunglePlan.FlagNames[i];
            }

            var tac = JungleContext.Child(c.Gameplay, "Tactical");
            void Tac(float x, float y, float z, TacticalPointType type, float weight)
            {
                var go = new GameObject("Tac_" + type);
                go.transform.SetParent(tac, false);
                go.transform.position = new Vector3(x, y, z);
                var t = go.AddComponent<TacticalPoint>();
                t.type = type; t.weight = weight;
            }
            Tac(-26.5f, JunglePlan.TempleSanctumY, 10f, TacticalPointType.Overlook, 1.3f);
            Tac(-20.5f, JunglePlan.TempleSanctumY, 10f, TacticalPointType.Overlook, 1.1f);
            Tac(-4.5f, JunglePlan.BridgeY, 0f, TacticalPointType.Choke, 1.25f);
            Tac(6.5f, JunglePlan.BridgeY, 0f, TacticalPointType.Choke, 1.1f);
            Tac(24f, JunglePlan.AirstripY + 0.7f, 2f, TacticalPointType.Patrol, 1.0f);
            Tac(38f, JunglePlan.CommsDeckY, -16f, TacticalPointType.Sniper, 0.9f);
            Tac(-1.5f, JunglePlan.GroundY(-1.5f, -22f), -22f, TacticalPointType.Choke, 0.8f);
            Tac(-1.5f, JunglePlan.GroundY(-1.5f, 20f), 20f, TacticalPointType.Choke, 0.8f);
            Tac(26f, JunglePlan.AirstripY, -18f, TacticalPointType.Patrol, 0.7f);
            Tac(26f, JunglePlan.AirstripY, 18f, TacticalPointType.Patrol, 0.7f);

            var links = JungleContext.Child(c.Gameplay, "Drops");
            for (int i = 0; i + 1 < JunglePlan.Drops.Length; i += 2)
            {
                var go = new GameObject("DropLink");
                go.transform.SetParent(links, false);
                var l = go.AddComponent<NavMeshLink>();
                l.startPoint = JunglePlan.Drops[i];
                l.endPoint = JunglePlan.Drops[i + 1];
                l.bidirectional = false;
                l.width = 1.2f;
            }
        }

        private static GameObject Set(Transform home, string name, params (Vector3[] at, TeamId team)[] lists)
        {
            var t = JungleContext.Child(home, name);
            foreach (var (at, team) in lists)
                foreach (var p in at)
                {
                    float y = p.y > 0.1f ? p.y : JunglePlan.GroundY(p.x, p.z);
                    var pos = new Vector3(p.x, y + 0.04f, p.z);
                    var go = new GameObject("Spawn_" + name + "_" + team);
                    go.transform.SetParent(t, false);
                    go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, OpenYaw(pos), 0f));
                    var s = go.AddComponent<SpawnPoint>();
                    s.team = team; s.allowFreeForAll = true; s.allowDrones = true;
                }
            return t.gameObject;
        }

        private static float OpenYaw(Vector3 p)
        {
            Vector3 mid = -new Vector3(p.x, 0f, p.z).normalized;
            float best = float.MinValue, yaw = 0f;
            for (int i = 0; i < 24; i++)
            {
                Vector3 d = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
                float open = Physics.Raycast(p + Vector3.up * 1.4f, d, out var hit, 14f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? hit.distance : 14f;
                float score = open + 5f * Vector3.Dot(d, mid);
                if (score > best) { best = score; yaw = i * 15f; }
            }
            return yaw;
        }

        public static int CoverPoints(JungleContext c)
        {
            var home = JungleContext.Child(c.Gameplay, "Cover");
            var done = new Dictionary<(int, int, int), List<Vector3>>();
            Vector3[] dirs = { Vector3.forward, Vector3.back, Vector3.left, Vector3.right, new Vector3(1, 0, 1).normalized, new Vector3(-1, 0, 1).normalized, new Vector3(1, 0, -1).normalized, new Vector3(-1, 0, -1).normalized };
            int made = 0;
            for (float x = -JunglePlan.HalfX + 2f; x < JunglePlan.HalfX - 1f; x += 2.6f)
                for (float z = -JunglePlan.HalfZ + 2f; z < JunglePlan.HalfZ - 1f; z += 2.6f)
                {
                    float gy = JunglePlan.GroundY(x, z);
                    if (!NavMesh.SamplePosition(new Vector3(x, gy, z), out var hit, 1.5f, NavMesh.AllAreas)) continue;
                    Vector3 p = hit.position;
                    if (Near(done, p)) continue;
                    foreach (var d in dirs)
                    {
                        if (!Physics.Raycast(p + Vector3.up * 0.9f, d, out var wall, 1.4f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                        bool high = Physics.Raycast(p + Vector3.up * 1.6f, d, 1.5f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                        Vector3 away = Vector3.ProjectOnPlane(-wall.normal, Vector3.up);
                        if (away.sqrMagnitude < 0.2f) continue;
                        var go = new GameObject("Cover");
                        go.transform.SetParent(home, false);
                        go.transform.SetPositionAndRotation(p, Quaternion.LookRotation(away));
                        go.AddComponent<CoverPoint>().crouchCover = !high;
                        var key = Key(p);
                        if (!done.TryGetValue(key, out var l)) done[key] = l = new List<Vector3>();
                        l.Add(p);
                        made++;
                        break;
                    }
                }
            return made;
        }

        private static (int, int, int) Key(Vector3 p) => (Mathf.FloorToInt(p.x / 2.5f), Mathf.FloorToInt(p.y / 2.5f), Mathf.FloorToInt(p.z / 2.5f));
        private static bool Near(Dictionary<(int, int, int), List<Vector3>> all, Vector3 p)
        {
            var (a, b, c) = Key(p);
            for (int x = a - 1; x <= a + 1; x++) for (int y = b - 1; y <= b + 1; y++) for (int z = c - 1; z <= c + 1; z++)
                if (all.TryGetValue((x, y, z), out var l)) foreach (var q in l) if ((q - p).sqrMagnitude < 6.2f) return true;
            return false;
        }
    }

    public static class JunglePosts
    {
        public static void Build()
        {
            BotPosts.Clear();
            if (JungleSpawnSet.Two) return;
            BotPosts.Listen();
            BotPosts.MiddleRadius = 15f;
            BotPosts.Opening = new[]
            {
                new Vector3(-11f, JunglePlan.BridgeY, 0f), new Vector3(11f, JunglePlan.BridgeY, 0f),
                new Vector3(-20f, JunglePlan.TempleCourtyardY, 10f), new Vector3(26f, JunglePlan.AirstripY, -10f),
            };
            BotPosts.Ways.Add(new BotPosts.Way
            {
                name = "river south ford", weight = 1.1f,
                at = new[] { new Vector3(-15f, JunglePlan.GroundY(-15f, -22f), -22f), new Vector3(-1.5f, -0.6f, -22f), new Vector3(14f, JunglePlan.GroundY(14f, -22f), -22f) }
            });
            BotPosts.Ways.Add(new BotPosts.Way
            {
                name = "river north ford", weight = 1.1f,
                at = new[] { new Vector3(-15f, JunglePlan.GroundY(-15f, 20f), 20f), new Vector3(-1.5f, -0.6f, 20f), new Vector3(14f, JunglePlan.GroundY(14f, 20f), 20f) }
            });
        }
    }

    public static class JungleMinimap
    {
        private const int Width = 512;
        private const float Margin = 3f;

        public static MinimapData Place(JungleContext c)
        {
            var go = new GameObject("MinimapData");
            go.transform.SetParent(c.Root, false);
            var d = go.AddComponent<MinimapData>();
            d.worldMin = new Vector2(-JunglePlan.HalfX - Margin, -JunglePlan.HalfZ - Margin);
            d.worldMax = new Vector2(JunglePlan.HalfX + Margin, JunglePlan.HalfZ + Margin);
            d.mapTexture = Paint(d.worldMin, d.worldMax);
            return d;
        }

        public static Texture2D Paint(Vector2 min, Vector2 max)
        {
            int w = Width, h = Mathf.RoundToInt(w * (max.y - min.y) / (max.x - min.x));
            var px = new Color[w * h];
            Color forest = new Color(0.20f, 0.27f, 0.15f), thick = new Color(0.14f, 0.21f, 0.11f), trail = new Color(0.40f, 0.33f, 0.22f),
                water = new Color(0.20f, 0.31f, 0.29f), strip = new Color(0.42f, 0.36f, 0.29f), stone = new Color(0.62f, 0.60f, 0.50f), wood = new Color(0.55f, 0.46f, 0.32f);
            int mask = LR2Layers.ToMask(LR2Layers.Default, LR2Layers.Obstacle);
            Physics.SyncTransforms();
            for (int y = 0; y < h; y += 2)
                for (int x = 0; x < w; x += 2)
                {
                    float wx = Mathf.Lerp(min.x, max.x, (x + 1f) / w);
                    float wz = Mathf.Lerp(min.y, max.y, (y + 1f) / h);
                    float gy = JunglePlan.GroundY(wx, wz);
                    bool inside = Mathf.Abs(wx) < JunglePlan.HalfX && Mathf.Abs(wz) < JunglePlan.HalfZ;
                    Color col = Mathf.PerlinNoise(wx * 0.12f + 31f, wz * 0.12f + 77f) > 0.5f ? thick : forest;
                    if (wx > 19.5f && wx < 33.5f && wz > -35f && wz < 33f) col = strip;
                    if (JungleLandHeight.NearestTrail(wx, wz) < 0.3f) col = trail;
                    if (gy < JunglePlan.WaterY) col = water;
                    // what people built and the fallen trunks, as seen from above
                    if (inside && Physics.Raycast(new Vector3(wx, 14f, wz), Vector3.down, out var hit, 20f, mask, QueryTriggerInteraction.Ignore))
                    {
                        float above = hit.point.y - gy;
                        if (above > 0.35f) col = Color.Lerp(hit.collider.name.Contains("Trunk") || hit.collider.name == "Bamboo" || hit.collider.name == "Stump" ? wood : stone,
                            Color.white, Mathf.Clamp01((above - 1f) * 0.09f));
                    }
                    for (int j = y; j < Mathf.Min(h, y + 2); j++)
                        for (int i = x; i < Mathf.Min(w, x + 2); i++) px[j * w + i] = col;
                }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "Jungle_Minimap", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tex.SetPixels(px);
            tex.Apply(true, false);
            return tex;
        }
    }
}
