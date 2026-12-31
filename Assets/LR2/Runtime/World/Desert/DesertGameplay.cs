using System.Collections.Generic;
using LR2.AI;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace LR2.World.Desert
{
    public static class DesertGameplay
    {
        public static void Build(DesertContext c)
        {
            Physics.SyncTransforms();
            var home = DesertContext.Child(c.Gameplay, "Spawns");
            var sets = home.gameObject.AddComponent<DesertSpawnSet>();
            sets.team = Set(home, "Team", (DesertPlan.TeamA, TeamId.Alpha), (DesertPlan.TeamB, TeamId.Bravo));
            sets.back = Set(home, "TeamBack", (DesertPlan.BackA, TeamId.Alpha), (DesertPlan.BackB, TeamId.Bravo));
            sets.duel = Set(home, "Duel", (DesertPlan.Duel, TeamId.None));
            sets.ffa = Set(home, "FreeForAll", (DesertPlan.Ffa, TeamId.None));

            var flags = DesertContext.Child(c.Gameplay, "Flags");
            for (int i = 0; i < DesertPlan.Flags.Length; i++)
            {
                var go = new GameObject("FlagAnchor_" + DesertPlan.FlagNames[i].Replace(" ", ""));
                go.transform.SetParent(flags, false);
                go.transform.position = DesertPlan.Flags[i];
                go.AddComponent<FlagAnchor>().sectorName = DesertPlan.FlagNames[i];
            }

            var tac = DesertContext.Child(c.Gameplay, "Tactical");
            void Tac(float x, float y, float z, TacticalPointType type, float weight)
            {
                var go = new GameObject("Tac_" + type);
                go.transform.SetParent(tac, false);
                go.transform.position = new Vector3(x, y, z);
                var t = go.AddComponent<TacticalPoint>();
                t.type = type; t.weight = weight;
            }
            Tac(-20f, DesertPlan.WaterTowerDeckY, 18f, TacticalPointType.Sniper, 1.25f);
            Tac(-36f, DesertPlan.RoofY, -11f, TacticalPointType.Overlook, 1.0f);
            Tac(-15f, DesertPlan.RoofY, 8f, TacticalPointType.Overlook, 1.0f);
            Tac(0f, DesertPlan.CulvertTopY, 1f, TacticalPointType.Choke, 1.2f);
            Tac(-2f, DesertPlan.WadiY, 1f, TacticalPointType.Choke, 0.9f);
            Tac(-24f, 0.2f, 0f, TacticalPointType.Patrol, 1.15f);
            Tac(26f, 0.2f, -6f, TacticalPointType.Patrol, 1.05f);
            Tac(26f, 0.2f, 18f, TacticalPointType.Patrol, 0.75f);

            var links = DesertContext.Child(c.Gameplay, "Drops");
            for (int i = 0; i + 1 < DesertPlan.Drops.Length; i += 2)
            {
                var go = new GameObject("DropLink");
                go.transform.SetParent(links, false);
                var l = go.AddComponent<NavMeshLink>();
                l.startPoint = DesertPlan.Drops[i];
                l.endPoint = DesertPlan.Drops[i + 1];
                l.bidirectional = false;
                l.width = 1.2f;
            }
        }

        private static GameObject Set(Transform home, string name, params (Vector3[] at, TeamId team)[] lists)
        {
            var t = DesertContext.Child(home, name);
            foreach (var (at, team) in lists)
                foreach (var p in at)
                {
                    float y = p.y > 0.1f || p.y < -0.5f ? p.y : DesertPlan.GroundY(p.x, p.z);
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

        public static int CoverPoints(DesertContext c)
        {
            var home = DesertContext.Child(c.Gameplay, "Cover");
            var done = new Dictionary<(int, int, int), List<Vector3>>();
            Vector3[] dirs = { Vector3.forward, Vector3.back, Vector3.left, Vector3.right, new Vector3(1, 0, 1).normalized, new Vector3(-1, 0, 1).normalized, new Vector3(1, 0, -1).normalized, new Vector3(-1, 0, -1).normalized };
            int made = 0;
            for (float x = -DesertPlan.HalfX + 2f; x < DesertPlan.HalfX - 1f; x += 2.6f)
                for (float z = -DesertPlan.HalfZ + 2f; z < DesertPlan.HalfZ - 1f; z += 2.6f)
                {
                    float gy = DesertPlan.GroundY(x, z);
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

    public static class DesertPosts
    {
        public static void Build()
        {
            BotPosts.Clear();
            if (DesertSpawnSet.Two) return;
            BotPosts.Listen();
            BotPosts.MiddleRadius = 16f;
            BotPosts.Opening = new[]
            {
                new Vector3(-24f, 0.2f, -6f), new Vector3(0f, DesertPlan.CulvertTopY, 1f), new Vector3(26f, 0.2f, -10f),
            };
            BotPosts.Ways.Add(new BotPosts.Way
            {
                name = "wadi underpass", weight = 1.1f,
                at = new[] { new Vector3(-2f, DesertPlan.WadiY, -20f), new Vector3(-2f, DesertPlan.WadiY, 1f), new Vector3(-2f, DesertPlan.WadiY, 20f) }
            });
        }
    }

    public static class DesertMinimap
    {
        private const int Width = 512;
        private const float Margin = 3f;

        public static MinimapData Place(DesertContext c)
        {
            var go = new GameObject("MinimapData");
            go.transform.SetParent(c.Root, false);
            var d = go.AddComponent<MinimapData>();
            d.worldMin = new Vector2(-DesertPlan.HalfX - Margin, -DesertPlan.HalfZ - Margin);
            d.worldMax = new Vector2(DesertPlan.HalfX + Margin, DesertPlan.HalfZ + Margin);
            d.mapTexture = Paint(d.worldMin, d.worldMax);
            return d;
        }

        public static Texture2D Paint(Vector2 min, Vector2 max)
        {
            int w = Width, h = Mathf.RoundToInt(w * (max.y - min.y) / (max.x - min.x));
            var px = new Color[w * h];
            Color sand = new Color(0.68f, 0.58f, 0.43f), wadi = new Color(0.45f, 0.38f, 0.29f), road = new Color(0.38f, 0.35f, 0.31f), town = new Color(0.54f, 0.44f, 0.32f), bridge = new Color(0.76f, 0.72f, 0.64f);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float wx = Mathf.Lerp(min.x, max.x, x / (float)(w - 1));
                    float wz = Mathf.Lerp(min.y, max.y, y / (float)(h - 1));
                    Color col = sand;
                    if (Mathf.Abs(wx - DesertPlan.WadiX(wz)) < DesertPlan.WadiHalfWidth(wz)) col = wadi;
                    if (wx > -42f && wx < -12f && wz > -20f && wz < 22f) col = town;
                    if (wx > 22.3f && wx < 29.7f) col = road;
                    if (wz > -2.5f && wz < 4.5f && wx > -9f && wx < 7f) col = bridge;
                    px[y * w + x] = col;
                }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "Desert_Minimap", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tex.SetPixels(px);
            tex.Apply(true, false);
            return tex;
        }
    }
}
