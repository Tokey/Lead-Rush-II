using LR2.AI;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.Moon
{
    /// <summary>The lamps of the base (the sun does the outside): domes, corridors, locks, hangar, with the red lamps of a
    /// breached dome. Gameplay setup (<see cref="MoonGameplay"/>) and minimap (<see cref="MoonMinimap"/>) follow.</summary>
    public static class MoonDressing
    {
        private static readonly Color Cool = new Color(1f, 0.95f, 0.9f), Warm = new Color(1f, 0.82f, 0.62f), Red = new Color(1f, 0.14f, 0.06f);

        public static void Build(MoonContext c)
        {
            var home = MoonContext.Child(MoonContext.Child(c.Props, "Dressing"), "Lamps");
            foreach (var d in MoonStructures.Domes)
            {
                float apex = d.isAtrium ? MoonPlan.AtriumApex : MoonPlan.SmallDomeApex;
                var normal = Add(c, home, d.domeName + "_Lamp", d.center + Vector3.up * (apex - 1.0f), d.isAtrium ? Cool : Warm,
                    d.isAtrium ? 80000f : 50000f, d.isAtrium ? 12.5f : 9f);
                var emerg = Add(c, home, d.domeName + "_Red", d.center + Vector3.up * (apex - 1.2f), Red, 0f, 18f);
                emerg.enabled = false;
                d.normalLights = new[] { normal };
                d.emergencyLights = new[] { emerg };
            }
            Vector3 a = MoonPlan.AtriumCenter;
            Add(c, home, "Atrium_UnderW", a + new Vector3(-5.8f, 2.9f, 0f), Warm, 16000f, 7f);
            Add(c, home, "Atrium_UnderE", a + new Vector3(5.8f, 2.9f, 0f), Warm, 16000f, 7f);
            Vector3 h = MoonPlan.DomeACenter;
            Add(c, home, "Grow_A", h + new Vector3(-3f, 1.9f, 0f), new Color(1f, 0.45f, 0.8f), 5000f, 4.5f);
            Add(c, home, "Grow_B", h + new Vector3(3f, 1.9f, 0f), new Color(1f, 0.45f, 0.8f), 5000f, 4.5f);
            foreach (float z in new[] { -9f, 0f, 9f })
                Add(c, home, "Hangar_HighBay", new Vector3(MoonPlan.HangarCenterX + 1f, MoonPlan.HangarHeight - 1.6f, z), Cool, 100000f, 11.5f);
            Add(c, home, "Gantry_Under", new Vector3(20.2f, 2.9f, 0f), Warm, 14000f, 8f);
            Add(c, home, "Airlock_W", new Vector3(-13.2f, 2.8f, 0f), new Color(0.75f, 0.92f, 1f), 14000f, 6f);
            Add(c, home, "Airlock_E", new Vector3(14.2f, 2.8f, 0f), new Color(0.75f, 0.92f, 1f), 14000f, 6f);
            Add(c, home, "Corridor_N", new Vector3(-5.65f, 2.8f, 11.88f), Cool, 14000f, 6f);
            Add(c, home, "Corridor_S", new Vector3(5.65f, 2.8f, -11.88f), Cool, 14000f, 6f);
        }

        private static Light Add(MoonContext c, Transform parent, string name, Vector3 pos, Color col, float lumen, float range)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = col;
            l.range = range;
            l.shadows = LightShadows.None;
            var hd = go.AddComponent<HDAdditionalLightData>();
            hd.fadeDistance = 90f;
            hd.volumetricDimmer = 0f;
            l.lightUnit = UnityEngine.Rendering.LightUnit.Lumen;
            l.intensity = lumen;
            go.SetActive(true);
            c.StaticLights.Add(l);
            return l;
        }
    }

    public static class MoonGameplay
    {
        public static void Build(MoonContext c)
        {
            Physics.SyncTransforms();
            var spHome = MoonContext.Child(c.Gameplay, "Spawns");
            var sets = spHome.gameObject.AddComponent<MoonSpawnSet>();
            sets.team = MakeSet(spHome, "Team", (MoonPlan.TeamA, TeamId.Alpha), (MoonPlan.TeamB, TeamId.Bravo));
            sets.back = MakeSet(spHome, "TeamBack", (MoonPlan.BackA, TeamId.Alpha), (MoonPlan.BackB, TeamId.Bravo));
            sets.flank = MakeSet(spHome, "TeamFlank", (MoonPlan.FlankA, TeamId.Alpha), (MoonPlan.FlankB, TeamId.Bravo));
            sets.duel = MakeSet(spHome, "Duel", (MoonPlan.Duel, TeamId.None));
            sets.ffa = MakeSet(spHome, "FreeForAll", (MoonPlan.Ffa, TeamId.None));

            var flags = MoonContext.Child(c.Gameplay, "Flags");
            for (int i = 0; i < MoonPlan.Flags.Length; i++)
            {
                var go = new GameObject("FlagAnchor_" + MoonPlan.FlagNames[i].Replace(" ", ""));
                go.transform.SetParent(flags, false);
                go.transform.position = MoonPlan.Flags[i];
                go.AddComponent<FlagAnchor>().sectorName = MoonPlan.FlagNames[i];
            }

            var tac = MoonContext.Child(c.Gameplay, "Tactical");
            void Tac(Vector3 p, TacticalPointType type, float w)
            {
                var go = new GameObject("Tac_" + type);
                go.transform.SetParent(tac, false);
                go.transform.position = p;
                var t = go.AddComponent<TacticalPoint>();
                t.type = type;
                t.weight = w;
            }
            Tac(Vector3.zero, TacticalPointType.Choke, 1.3f);
            Tac(new Vector3(0f, MoonPlan.AtriumMezzY, 5.2f), TacticalPointType.Overlook, 1.15f);
            Tac(new Vector3(20.1f, MoonPlan.HangarGantryY, 0f), TacticalPointType.Overlook, 1.1f);
            Tac(new Vector3(27.5f, 0f, 0f), TacticalPointType.Patrol, 1.0f);
            Tac(MoonPlan.OnGround(-27f, -6f), TacticalPointType.Sniper, 0.85f);
            Tac(MoonPlan.OnGround(-33f, -20f), TacticalPointType.Sniper, 0.8f);
            Tac(new Vector3(-10f, 0f, 21f), TacticalPointType.Patrol, 0.9f);
            Tac(new Vector3(10f, 0f, -21f), TacticalPointType.Patrol, 0.9f);

            var drops = MoonContext.Child(c.Gameplay, "Drops");
            for (int i = 0; i + 1 < MoonPlan.Drops.Length; i += 2)
            {
                var go = new GameObject("DropLink_" + (i / 2));
                go.transform.SetParent(drops, false);
                var l = go.AddComponent<NavMeshLink>();
                l.startPoint = MoonPlan.Drops[i];
                l.endPoint = MoonPlan.Drops[i + 1];
                l.bidirectional = false;
                l.width = 1.2f;
            }
        }

        public static void BuildBotPosts()
        {
            BotPosts.Clear();
            BotPosts.Listen();
            BotPosts.MiddleRadius = 18f;
            BotPosts.Opening = new[]
            {
                new Vector3(-6f, 0f, -12f), new Vector3(16f, 0f, -12f),
                new Vector3(6f, 0f, 12f), new Vector3(-16f, 0f, 12f),
            };
            BotPosts.Stands.Add(new BotPosts.Stand
            {
                group = "atrium mezzanine", at = new Vector3(-5.8f, MoonPlan.AtriumMezzY, 0f),
                watch = new[] { new Vector3(-14f, 0f, 0f), new Vector3(0f, 0f, 8f), new Vector3(0f, 0f, -8f) }, weight = 1.2f
            });
            BotPosts.Stands.Add(new BotPosts.Stand
            {
                group = "hangar gantry", at = new Vector3(20.1f, MoonPlan.HangarGantryY, 0f),
                watch = new[] { new Vector3(27.5f, 0f, -10f), new Vector3(27.5f, 0f, 10f) }, weight = 1.1f
            });
        }

        public static int CoverPoints(MoonContext c)
        {
            var home = MoonContext.Child(c.Gameplay, "Cover");
            Vector3[] dirs = { Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
            int made = 0;
            for (float x = -MoonPlan.HalfX + 3f; x < MoonPlan.HalfX - 2f; x += 2.6f)
                for (float z = -MoonPlan.HalfZ + 3f; z < MoonPlan.HalfZ - 2f; z += 2.6f)
                {
                    float y = MoonPlan.GroundY(x, z);
                    if (!NavMesh.SamplePosition(new Vector3(x, y, z), out var hit, 1.4f, NavMesh.AllAreas)) continue;
                    foreach (var d in dirs)
                    {
                        if (!Physics.Raycast(hit.position + Vector3.up * 0.9f, d, out var w, 1.3f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                        bool high = Physics.Raycast(hit.position + Vector3.up * 1.6f, d, 1.4f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
                        Vector3 away = Vector3.ProjectOnPlane(-w.normal, Vector3.up);
                        if (away.sqrMagnitude < 0.2f) continue;
                        var go = new GameObject("Cover");
                        go.transform.SetParent(home, false);
                        go.transform.SetPositionAndRotation(hit.position, Quaternion.LookRotation(away));
                        go.AddComponent<CoverPoint>().crouchCover = !high;
                        made++;
                        break;
                    }
                }
            return made;
        }

        private static GameObject MakeSet(Transform home, string name, params (Vector3[] at, TeamId team)[] lists)
        {
            var t = MoonContext.Child(home, name);
            foreach (var (at, team) in lists)
                foreach (var p in at)
                {
                    var go = new GameObject("Spawn_" + name + "_" + team);
                    go.transform.SetParent(t, false);
                    Vector3 toCenter = new Vector3(-p.x, 0f, -p.z);
                    float yaw = toCenter.sqrMagnitude > 0.1f ? Mathf.Atan2(toCenter.x, toCenter.z) * Mathf.Rad2Deg : 0f;
                    go.transform.SetPositionAndRotation(p + Vector3.up * 0.05f, Quaternion.Euler(0f, yaw, 0f));
                    var s = go.AddComponent<SpawnPoint>();
                    s.team = team;
                    s.allowFreeForAll = true;
                    s.allowDrones = true;
                }
            return t.gameObject;
        }
    }

    public static class MoonMinimap
    {
        public static MinimapData Place(MoonContext c)
        {
            var go = new GameObject("MinimapData");
            go.transform.SetParent(c.Root, false);
            var d = go.AddComponent<MinimapData>();
            d.worldMin = new Vector2(-MoonPlan.HalfX - 3f, -MoonPlan.HalfZ - 3f);
            d.worldMax = -d.worldMin;
            d.mapTexture = Paint(d.worldMin, d.worldMax);
            c.Minimap = d.mapTexture;
            return d;
        }

        private static Texture2D Paint(Vector2 min, Vector2 max)
        {
            const int w = 512;
            int h = Mathf.RoundToInt(w * (max.y - min.y) / (max.x - min.x));
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "Moon_Minimap", filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[w * h];
            Color reg = new Color(0.45f, 0.46f, 0.48f), crat = new Color(0.32f, 0.33f, 0.36f),
                  dome = new Color(0.68f, 0.78f, 0.86f), hangar = new Color(0.58f, 0.60f, 0.64f), dark = new Color(0.10f, 0.11f, 0.13f);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float wx = Mathf.Lerp(min.x, max.x, x / (float)w);
                    float wz = Mathf.Lerp(min.y, max.y, y / (float)h);
                    Color col = Color.Lerp(crat, reg, Mathf.InverseLerp(-0.9f, 0.4f, MoonPlan.GroundY(wx, wz)));
                    Vector2 p = new Vector2(wx, wz);
                    if (p.magnitude < MoonPlan.AtriumRadius || (p - new Vector2(-10f, 21f)).magnitude < MoonPlan.SmallDomeRadius || (p - new Vector2(10f, -21f)).magnitude < MoonPlan.SmallDomeRadius) col = dome;
                    else if (wx >= MoonPlan.HangarX0 && wx <= MoonPlan.HangarX1 && wz >= MoonPlan.HangarZ0 && wz <= MoonPlan.HangarZ1) col = hangar;
                    else if (Mathf.Abs(wx) > MoonPlan.HalfX || Mathf.Abs(wz) > MoonPlan.HalfZ) col = dark;
                    px[y * w + x] = col;
                }
            tex.SetPixels(px);
            tex.Apply(true, false);
            return tex;
        }
    }
}
