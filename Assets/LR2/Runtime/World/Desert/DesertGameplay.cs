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
                at = new[] { new Vector3(-4.5f, DesertPlan.WadiY, -16f), new Vector3(-2f, DesertPlan.WadiY, 1f), new Vector3(-2f, DesertPlan.WadiY, 20f) }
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
            d.mapTexture = Paint(c, d.worldMin, d.worldMax);
            return d;
        }

        /// <summary>The ground by kind, then every collider that stands on it, drawn from above: the picture follows what was built.</summary>
        public static Texture2D Paint(DesertContext c, Vector2 min, Vector2 max)
        {
            int w = Width, h = Mathf.RoundToInt(w * (max.y - min.y) / (max.x - min.x));
            var px = new Color[w * h];
            Color sand = new Color(0.68f, 0.58f, 0.43f), wadi = new Color(0.45f, 0.38f, 0.29f), road = new Color(0.45f, 0.42f, 0.37f), pad = new Color(0.61f, 0.51f, 0.37f),
                bridge = new Color(0.62f, 0.59f, 0.52f), low = new Color(0.36f, 0.29f, 0.21f), tall = new Color(0.19f, 0.15f, 0.11f);
            float sx = (max.x - min.x) / (w - 1), sz = (max.y - min.y) / (h - 1);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float wx = min.x + x * sx, wz = min.y + y * sz;
                    Color col = DesertPlan.PadAt(wx, wz) > 0.5f ? pad : sand;
                    if (wx > 22.3f && wx < 29.7f) col = road;
                    if (Mathf.Abs(wx - DesertPlan.WadiX(wz)) < DesertPlan.WadiHalfWidth(wz)) col = wadi;
                    if (wz > -2.4f && wz < 4.4f && wx > -8f && wx < 5.2f) col = bridge;
                    px[y * w + x] = col;
                }

            Physics.SyncTransforms();
            foreach (var col in c.Root.GetComponentsInChildren<Collider>())
            {
                if (col.isTrigger) continue;
                var b = col.bounds;
                // the ground itself and the walls of the field edge are no objects
                if (b.size.x > 40f && b.size.z > 40f || b.max.x < min.x || b.min.x > max.x || b.max.z < min.y || b.min.z > max.y) continue;
                float g = DesertPlan.GroundY(b.center.x, b.center.z);
                // flat things are walked over, things overhead are walked under
                if (b.max.y - g < 0.6f || b.min.y - g > 1.7f) continue;
                Color ink = b.max.y - g > 1.9f ? tall : low;
                var box = col as BoxCollider;
                int x0 = Mathf.Max(0, Mathf.FloorToInt((b.min.x - min.x) / sx)), x1 = Mathf.Min(w - 1, Mathf.CeilToInt((b.max.x - min.x) / sx));
                int y0 = Mathf.Max(0, Mathf.FloorToInt((b.min.z - min.y) / sz)), y1 = Mathf.Min(h - 1, Mathf.CeilToInt((b.max.z - min.y) / sz));
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        var at = new Vector3(min.x + x * sx, b.center.y, min.y + y * sz);
                        if (box != null)
                        {
                            Vector3 l = col.transform.InverseTransformPoint(at) - box.center;
                            // a tilted box can lean out of this level, so only its footprint counts
                            if (Mathf.Abs(l.x) > box.size.x * 0.5f || Mathf.Abs(l.z) > box.size.z * 0.5f) continue;
                        }
                        else
                        {
                            float dx = (at.x - b.center.x) / Mathf.Max(0.1f, b.extents.x), dz = (at.z - b.center.z) / Mathf.Max(0.1f, b.extents.z);
                            if (dx * dx + dz * dz > 1f) continue;
                        }
                        if (ink == tall || px[y * w + x] != tall) px[y * w + x] = ink;
                    }
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "Desert_Minimap", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tex.SetPixels(px);
            tex.Apply(true, false);
            // -lr2DesertCheck: the picture beside the log, to look at
            if (LR2RunFlags.HasFlag("-lr2DesertCheck"))
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(LR2RunFlags.Text("-lr2OutDir", Application.persistentDataPath), "minimap.png"), ImageConversion.EncodeToPNG(tex));
            return tex;
        }
    }
}
