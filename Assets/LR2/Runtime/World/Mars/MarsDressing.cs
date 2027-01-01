using System.Collections.Generic;
using LR2.AI;
using LR2.Combat;
using LR2.Core;
using LR2.Game;
using LR2.UI;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.Mars
{
    /// <summary>
    /// B433: industrial piping along the 70 m East Haul Road, small stores, decals,
    /// all &lt;= 16 real local lights paired with visible fixture meshes &amp; emissive lenses,
    /// plus gameplay setup (<see cref="MarsGameplay"/>) and minimap painting (<see cref="MarsMinimap"/>).
    /// </summary>
    public static class MarsDressing
    {
        public static void Build(MarsContext c)
        {
            var props = MarsContext.Child(c.Props, "Dressing");
            var lightsHome = MarsContext.Child(props, "Lamps");
            var s = new MarsShape();

            BuildHaulRoadPipes(c, props, s);
            BuildFloodlightMasts(c, lightsHome, s);
            BuildInteriorAndBeaconLights(c, lightsHome);
            BuildStores(s);
            BuildScorchDecals(c, props);

            s.FlushTo(c, 0);
        }

        private static void BuildHaulRoadPipes(MarsContext c, Transform home, MarsShape s)
        {
            // Tiered rust-pipe manifolds framing the 70 m East Canyon Haul Road (x = +16..+20)
            for (int run = 0; run < 2; run++)
            {
                float x = run == 0 ? 15.6f : 20.6f;
                float z0 = run == 0 ? -34f : -30f;
                float z1 = run == 0 ? 34f : 30f;
                for (int i = 0; i < 6; i++)
                {
                    float za = Mathf.Lerp(z0, z1, i / 6f);
                    float zb = Mathf.Lerp(z0, z1, (i + 1) / 6f);
                    // the east run stops short of the laboratory terrace (it ran through the walls, and a bot perched on it)
                    if (run == 1)
                    {
                        if (i == 2 || i == 3) continue;
                        if (i == 1) zb = -12.6f;
                        if (i == 4) za = 12.6f;
                    }
                    float ya = MarsPlan.GroundY(x, za) + 1.05f;
                    float yb = MarsPlan.GroundY(x, zb) + 1.05f;
                    if (i == 2 || i == 3) MarsMachines.Wheel(s, new Vector3(x, ya + 0.55f, za), Quaternion.identity, 0.2f, MarsMat.SafetyYellow);
                    // two gaps a run (1.9 m): the pipe turns down into the ground on both sides, the road can be crossed there
                    var pipe = run == 0 ? MarsMat.PipeOrange : MarsMat.RustMetal;
                    Vector3 pa = new Vector3(x, ya, za), pb = new Vector3(x, yb, zb);
                    bool gap = i == 1 || i == 3;
                    if (gap && run == 0) pb = Vector3.Lerp(pa, pb, 1f - 1.9f / Vector3.Distance(pa, pb));
                    s.FlangedPipe(pipe, MarsMat.DarkSteel, pa, pb, 0.28f, 14);
                    Elbow(c, home, s, pipe, gap || run == 1 && i == 1, pb, run, i * 2);
                    Elbow(c, home, s, pipe, i == 2 || i == 4, pa, run, i * 2 + 1);
                    var along = pb - pa;
                    NoFooting(c.Solid(home, "Pipe_" + run + "_" + i, (pa + pb) * 0.5f, new Vector3(0.56f, 0.56f, along.magnitude), Quaternion.LookRotation(along), SurfaceType.Metal, null, false));
                    // Pipe saddle buried into ground
                    s.Bevel(MarsMat.Concrete, new Vector3(x, ya - 0.85f, za), new Vector3(0.75f, 1.2f, 0.34f), Quaternion.identity, 0.08f);
                    s.Bevel(MarsMat.DarkSteel, new Vector3(x, ya - 0.24f, za), new Vector3(0.62f, 0.12f, 0.22f), Quaternion.identity, 0.03f);
                    MarsScatter.Drift(s, new Vector3(x, MarsPlan.GroundY(x, za), za), 0.8f, 0.6f, 0.18f, 0f);
                    if (i % 2 == 0)
                        c.Solid(home, "PipeSaddle_" + run + "_" + i, new Vector3(x, ya - 0.35f, za), new Vector3(0.8f, 1.2f, 0.5f), Quaternion.identity, SurfaceType.Concrete, null, false);
                }
            }
        }

        /// <summary>Solid, but nothing to walk on for the path finder.</summary>
        private static void NoFooting(Collider on)
        {
            var no = on.gameObject.AddComponent<NavMeshModifier>();
            no.overrideArea = true;
            no.area = 1;
        }

        private static void Elbow(MarsContext c, Transform home, MarsShape s, MarsMat pipe, bool wanted, Vector3 end, int run, int n)
        {
            if (!wanted) return;
            float g = MarsPlan.GroundY(end.x, end.z);
            var foot = new Vector3(end.x, g - 0.3f, end.z);
            s.Lathe(pipe, end + Vector3.down * 0.3f, Quaternion.identity, 16, new(0.28f, 0f), new(0.28f, 0.3f), new(0.2f, 0.52f), new(0f, 0.58f));
            s.Cylinder(pipe, foot, end + Vector3.down * 0.3f, 0.28f, 0.28f, 16, false);
            s.Lathe(MarsMat.DarkSteel, new Vector3(end.x, g, end.z), Quaternion.identity, 16, new(0.42f, -0.05f), new(0.42f, 0.09f), new(0.28f, 0.12f));
            c.Solid(home, "PipeDrop_" + run + "_" + n, new Vector3(end.x, (g + end.y + 0.28f) * 0.5f, end.z), new Vector3(0.56f, end.y + 0.28f - g, 0.56f), Quaternion.identity, SurfaceType.Metal, null, false);
        }

        private static void BuildFloodlightMasts(MarsContext c, Transform lightsHome, MarsShape s)
        {
            for (int i = 0; i < MarsPlan.FloodMasts.Length; i++)
            {
                Vector3 foot = MarsPlan.FloodMasts[i];
                Vector3 top = foot + Vector3.up * 7.8f;
                s.Cylinder(MarsMat.Concrete, foot + Vector3.down * 0.8f, foot + Vector3.up * 0.45f, 0.48f, 0.38f, 8, true);
                s.Cylinder(MarsMat.DarkSteel, foot + Vector3.up * 0.3f, top, 0.14f, 0.09f, 8, true);
                // Aim inward toward drill pit / canopies
                Vector3 target = i < 2 ? new Vector3(-26f, MarsPlan.GreenhouseFloor, i == 0 ? -19f : 19f) : new Vector3(0f, 0f, i == 2 ? -4f : 11f);
                Vector3 dir = (target - top).normalized;
                var q = Quaternion.LookRotation(dir);
                s.Bevel(MarsMat.DarkSteel, top + dir * 0.15f, new Vector3(0.95f, 0.42f, 0.32f), q, 0.08f);
                for (int k = -1; k <= 1; k++) s.Bevel(MarsMat.LampWarm, top + dir * 0.31f + q * new Vector3(k * 0.29f, 0f, 0f), new Vector3(0.22f, 0.26f, 0.03f), q, 0.008f);
                for (int k = 0; k < 3; k++)
                {
                    var leg = Quaternion.Euler(0f, k * 120f + i * 30f, 0f) * new Vector3(0f, 0f, 1.2f);
                    s.Tube(MarsMat.DarkSteel, 0.035f, 6, foot + leg + Vector3.down * 0.15f, foot + Vector3.up * 2.4f);
                }

                var l = AddLight(c, lightsHome, "MarsFlood_" + i, top + dir * 0.42f, q, LightType.Spot,
                    new Color(1f, 0.72f, 0.42f), 240000f, 30f, i >= 2 ? LightShadows.Soft : LightShadows.None);
                l.spotAngle = 86f;
                l.innerSpotAngle = 42f;
            }
        }

        private static void BuildInteriorAndBeaconLights(MarsContext c, Transform lightsHome)
        {
            // 4 Greenhouse grow-lights (paired with physical light bars in MarsStructures)
            float ghY = MarsPlan.GreenhouseFloor + 3.4f;
            foreach (float z in new[] { -7.5f, -2.5f, 2.5f, 7.5f })
                AddLight(c, lightsHome, "GH_GrowLight", new Vector3(-26f, ghY, z), Quaternion.identity,
                    LightType.Point, new Color(0.80f, 1f, 0.76f), 5500f, 14f, LightShadows.None);

            // 2 Assay Lab lights
            float labY = MarsPlan.AssayFloor + 2.7f;
            AddLight(c, lightsHome, "Lab_LightCool", new Vector3(23.4f, labY, 0f), Quaternion.identity,
                LightType.Point, new Color(0.82f, 0.92f, 1f), 22000f, 13f, LightShadows.None);
            AddLight(c, lightsHome, "Lab_LightWarm", new Vector3(28.6f, labY, 0f), Quaternion.identity,
                LightType.Point, new Color(1f, 0.78f, 0.52f), 18000f, 13f, LightShadows.None);

            // 2 Drill deck work lamps
            AddLight(c, lightsHome, "Drill_WorkLampS", MarsPlan.DrillCenter + new Vector3(-3.2f, 4.9f, -2.6f), Quaternion.identity,
                LightType.Point, new Color(1f, 0.68f, 0.34f), 9000f, 16f, LightShadows.None);
            AddLight(c, lightsHome, "Drill_WorkLampN", MarsPlan.DrillCenter + new Vector3(3.2f, 4.9f, 2.6f), Quaternion.identity,
                LightType.Point, new Color(1f, 0.68f, 0.34f), 9000f, 16f, LightShadows.None);

            // 2 Crashed lander emergency lamps inside bay
            AddLight(c, lightsHome, "Lander_BeaconA", MarsPlan.LanderCenter + new Vector3(0f, 2.1f, 0.2f), Quaternion.identity,
                LightType.Point, new Color(1f, 0.26f, 0.12f), 7000f, 14f, LightShadows.None);
            AddLight(c, lightsHome, "Lander_BeaconB", MarsPlan.LanderCenter + new Vector3(-0.8f, 1.5f, -3.4f), Quaternion.identity,
                LightType.Point, new Color(1f, 0.58f, 0.22f), 4500f, 10f, LightShadows.None);

            // 2 Slurry bridge beacons
            AddLight(c, lightsHome, "Bridge_BeaconW", new Vector3(-12f, MarsPlan.SlurryBridgeY + 1.8f, -15f), Quaternion.identity,
                LightType.Point, new Color(1f, 0.52f, 0.16f), 4000f, 11f, LightShadows.None);
            AddLight(c, lightsHome, "Bridge_BeaconE", new Vector3(12f, MarsPlan.SlurryBridgeY + 1.8f, -15f), Quaternion.identity,
                LightType.Point, new Color(1f, 0.52f, 0.16f), 4000f, 11f, LightShadows.None);
        }

        private static Light AddLight(MarsContext c, Transform parent, string name, Vector3 pos, Quaternion rot,
            LightType type, Color col, float intensity, float range, LightShadows shadows)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, rot);
            var l = go.AddComponent<Light>();
            l.type = type;
            l.color = col;
            l.range = range;
            l.shadows = shadows;
            var hd = go.AddComponent<HDAdditionalLightData>();
            hd.fadeDistance = 85f;
            hd.volumetricDimmer = 0.22f;
            hd.volumetricFadeDistance = 65f;
            l.lightUnit = type == LightType.Spot ? UnityEngine.Rendering.LightUnit.Candela : UnityEngine.Rendering.LightUnit.Lumen;
            l.intensity = intensity;
            go.SetActive(true);
            c.StaticLights.Add(l);
            return l;
        }

        /// <summary>Small stores by the camps, shaped here: loading the shared prop set for five things cost 0.7 s of the build.</summary>
        private static void BuildStores(MarsShape s)
        {
            void Bottle(Vector3 at, MarsMat paint)
            {
                s.Lathe(paint, at, Quaternion.identity, 16, new(0.11f, -0.02f), new(0.125f, 0.03f), new(0.125f, 0.52f), new(0.09f, 0.6f), new(0.035f, 0.64f), new(0.035f, 0.68f), new(0f, 0.69f));
                s.Lathe(MarsMat.DarkSteel, at + Vector3.up * 0.68f, Quaternion.identity, 10, new(0.05f, 0f), new(0.05f, 0.06f), new(0f, 0.07f));
            }
            void Can(Vector3 at, float yaw)
            {
                var q = Quaternion.Euler(0f, yaw, 0f);
                s.Bevel(MarsMat.PaintRust, at + Vector3.up * 0.22f, new Vector3(0.34f, 0.44f, 0.16f), q, 0.045f);
                s.Tube(MarsMat.DarkSteel, 0.016f, 6, at + q * new Vector3(-0.11f, 0.43f, 0f), at + q * new Vector3(-0.08f, 0.5f, 0f), at + q * new Vector3(0.05f, 0.5f, 0f), at + q * new Vector3(0.08f, 0.43f, 0f));
                s.Cylinder(MarsMat.Char, at + q * new Vector3(0.12f, 0.43f, 0f), at + q * new Vector3(0.13f, 0.49f, 0f), 0.03f, 0.03f, 10, true);
            }
            void Chest(Vector3 at, float yaw, Vector3 size, MarsMat paint)
            {
                var q = Quaternion.Euler(0f, yaw, 0f);
                s.Bevel(paint, at + Vector3.up * size.y * 0.5f, size, q, 0.03f);
                s.Bevel(MarsMat.DarkSteel, at + Vector3.up * size.y * 0.72f, new Vector3(size.x + 0.012f, 0.025f, size.z + 0.012f), q, 0.006f);
                for (int k = -1; k <= 1; k += 2)
                    s.Bevel(MarsMat.DarkSteel, at + q * new Vector3(k * size.x * 0.28f, size.y * 0.72f, size.z * 0.5f + 0.012f), new Vector3(0.05f, 0.08f, 0.025f), q, 0.008f);
            }
            Chest(new Vector3(-20.4f, MarsPlan.GreenhouseFloor, -11.4f), 90f, new Vector3(0.5f, 0.7f, 0.24f), MarsMat.PaintWhite);
            Bottle(MarsPlan.OnGround(-24.2f, -19.8f), MarsMat.PaintWhite);
            Can(MarsPlan.OnGround(-25.4f, -20.5f), -20f);
            Bottle(MarsPlan.OnGround(-27.2f, 20.6f), MarsMat.SafetyYellow);
            Chest(MarsPlan.OnGround(1.8f, -1.8f), 45f, new Vector3(0.52f, 0.24f, 0.24f), MarsMat.PaintRust);
        }

        private static void BuildScorchDecals(MarsContext c, Transform home)
        {
            var scorch = Resources.Load<Material>("LR2/FX/M_FX_BlastScorch");
            if (scorch == null) return;
            var dHome = MarsContext.Child(home, "Decals");
            // Lander impact scorch marks
            Vector3[] at =
            {
                MarsPlan.OnGround(-1f, 13f, 0.25f),
                MarsPlan.OnGround(-3.5f, 16.5f, 0.25f),
                MarsPlan.OnGround(2.2f, 10.2f, 0.25f),
            };
            float[] size = { 12f, 6.5f, 5.5f };
            for (int i = 0; i < at.Length; i++)
            {
                var go = new GameObject("LanderScorch_" + i);
                go.SetActive(false);
                go.transform.SetParent(dHome, false);
                go.transform.SetPositionAndRotation(at[i], Quaternion.Euler(90f, i * 37f, 0f));
                var dp = go.AddComponent<DecalProjector>();
                dp.material = scorch;
                dp.size = new Vector3(size[i], size[i], 2.5f);
                dp.fadeFactor = 0.82f;
                dp.drawDistance = 90f;
                go.SetActive(true);
            }
        }
    }

    /// <summary>B433: spawns, flags, tactical points, bot posts, cover points and top-down minimap.</summary>
    public static class MarsGameplay
    {
        public static void Build(MarsContext c)
        {
            Physics.SyncTransforms();
            var spHome = MarsContext.Child(c.Gameplay, "Spawns");
            var sets = spHome.gameObject.AddComponent<MarsSpawnSet>();
            sets.team = MakeSet(spHome, "Team", (MarsPlan.TeamA, TeamId.Alpha), (MarsPlan.TeamB, TeamId.Bravo));
            sets.back = MakeSet(spHome, "TeamBack", (MarsPlan.BackA, TeamId.Alpha), (MarsPlan.BackB, TeamId.Bravo));
            sets.flank = MakeSet(spHome, "TeamFlank", (MarsPlan.FlankA, TeamId.Alpha), (MarsPlan.FlankB, TeamId.Bravo));
            sets.duel = MakeSet(spHome, "Duel", (MarsPlan.Duel, TeamId.None));
            sets.ffa = MakeSet(spHome, "FreeForAll", (MarsPlan.Ffa, TeamId.None));

            var flags = MarsContext.Child(c.Gameplay, "Flags");
            for (int i = 0; i < MarsPlan.Flags.Length; i++)
            {
                var go = new GameObject("FlagAnchor_" + MarsPlan.FlagNames[i].Replace(" ", ""));
                go.transform.SetParent(flags, false);
                go.transform.position = MarsPlan.Flags[i];
                go.AddComponent<FlagAnchor>().sectorName = MarsPlan.FlagNames[i];
            }

            var tac = MarsContext.Child(c.Gameplay, "Tactical");
            void Tac(Vector3 p, TacticalPointType type, float w)
            {
                var go = new GameObject("Tac_" + type);
                go.transform.SetParent(tac, false);
                go.transform.position = p;
                var t = go.AddComponent<TacticalPoint>();
                t.type = type;
                t.weight = w;
            }
            Tac(MarsPlan.OnGround(0f, -4f), TacticalPointType.Choke, 1.2f);
            Tac(new Vector3(0f, MarsPlan.DrillDeckY, -4f), TacticalPointType.Overlook, 1.25f);
            Tac(new Vector3(0f, MarsPlan.SlurryBridgeY, -15f), TacticalPointType.Overlook, 1.15f);
            Tac(new Vector3(26f, MarsPlan.AssayCatwalk, 0f), TacticalPointType.Sniper, 0.9f);
            Tac(new Vector3(-26f, MarsPlan.GreenhouseFloor, 0f), TacticalPointType.Patrol, 1.0f);
            Tac(MarsPlan.OnGround(-1f, 13f), TacticalPointType.Patrol, 1.1f);
            Tac(MarsPlan.OnGround(18f, -18f), TacticalPointType.Sniper, 0.7f);
            Tac(MarsPlan.OnGround(18f, 18f), TacticalPointType.Sniper, 0.7f);

            var drops = MarsContext.Child(c.Gameplay, "Drops");
            for (int i = 0; i + 1 < MarsPlan.Drops.Length; i += 2)
            {
                var go = new GameObject("DropLink_" + (i / 2));
                go.transform.SetParent(drops, false);
                var l = go.AddComponent<NavMeshLink>();
                l.startPoint = MarsPlan.Drops[i];
                l.endPoint = MarsPlan.Drops[i + 1];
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
                MarsPlan.OnGround(-8f, -16f), MarsPlan.OnGround(8f, -16f),
                MarsPlan.OnGround(-8f, 16f), MarsPlan.OnGround(8f, 16f),
            };
            BotPosts.Stands.Add(new BotPosts.Stand
            {
                group = "drill deck", at = new Vector3(0f, MarsPlan.DrillDeckY, -4f),
                watch = new[] { MarsPlan.OnGround(0f, 13f), MarsPlan.OnGround(-18f, -2f), MarsPlan.OnGround(18f, -2f) }, weight = 1.2f
            });
            BotPosts.Stands.Add(new BotPosts.Stand
            {
                group = "assay roof", at = new Vector3(23f, MarsPlan.AssayCatwalk, 0f),
                watch = new[] { MarsPlan.OnGround(18f, -26f), MarsPlan.OnGround(18f, 26f), MarsPlan.OnGround(0f, -4f) }, weight = 1.0f
            });
        }

        public static int CoverPoints(MarsContext c)
        {
            var home = MarsContext.Child(c.Gameplay, "Cover");
            Vector3[] dirs = { Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
            int made = 0;
            for (float x = -MarsPlan.HalfX + 3f; x < MarsPlan.HalfX - 2f; x += 2.6f)
                for (float z = -MarsPlan.HalfZ + 3f; z < MarsPlan.HalfZ - 2f; z += 2.6f)
                {
                    float y = MarsPlan.GroundY(x, z);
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
            var t = MarsContext.Child(home, name);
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

    public static class MarsMinimap
    {
        public static MinimapData Place(MarsContext c)
        {
            var go = new GameObject("MinimapData");
            go.transform.SetParent(c.Root, false);
            var d = go.AddComponent<MinimapData>();
            d.worldMin = new Vector2(-MarsPlan.HalfX - 3f, -MarsPlan.HalfZ - 3f);
            d.worldMax = -d.worldMin;
            d.mapTexture = Paint(d.worldMin, d.worldMax);
            c.Minimap = d.mapTexture;
            return d;
        }

        private static Texture2D Paint(Vector2 min, Vector2 max)
        {
            const int w = 512;
            int h = Mathf.RoundToInt(w * (max.y - min.y) / (max.x - min.x));
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "Mars_Minimap", filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color[w * h];
            Color dust = new Color(0.56f, 0.34f, 0.24f), pit = new Color(0.42f, 0.25f, 0.18f), pad = new Color(0.48f, 0.44f, 0.40f),
                  rock = new Color(0.24f, 0.14f, 0.10f), glass = new Color(0.52f, 0.62f, 0.56f);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float wx = Mathf.Lerp(min.x, max.x, x / (float)w);
                    float wz = Mathf.Lerp(min.y, max.y, y / (float)h);
                    float gy = MarsPlan.GroundY(wx, wz);
                    Color col = Color.Lerp(pit, dust, Mathf.InverseLerp(-1.8f, 1.0f, gy));
                    if (wx > -33f && wx < -19f && Mathf.Abs(wz) < 12f) col = glass;
                    else if (wx > 19f && wx < 33f && Mathf.Abs(wz) < 11f) col = pad;
                    else if (Mathf.Abs(wx) > MarsPlan.HalfX || Mathf.Abs(wz) > MarsPlan.HalfZ) col = rock;
                    px[y * w + x] = col;
                }
            tex.SetPixels(px);
            tex.Apply(true, false);
            return tex;
        }
    }
}
