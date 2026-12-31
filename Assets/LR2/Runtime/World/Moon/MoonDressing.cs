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
    /// <summary>
    /// B434: Selena Base exterior equipment (West Mare solar arrays, wrecked lunar rover, comms dish),
    /// CC0 interior props, wear decals, all &lt;= 21 real local lights (1 sun + 21 locals = 22 total),
    /// plus gameplay setup (<see cref="MoonGameplay"/>) and minimap painting (<see cref="MoonMinimap"/>).
    /// </summary>
    public static class MoonDressing
    {
        public static void Build(MoonContext c)
        {
            var props = MoonContext.Child(c.Props, "Dressing");
            var lights = MoonContext.Child(props, "Lamps");
            var s = new MoonShape();

            BuildSolarField(c, props, s);
            BuildLunarRover(c, props, s);
            BuildFloodMasts(c, lights, s);
            BuildDomeAndHangarLights(c, lights);
            BuildCc0Props(c, props);
            BuildScorchDecals(c, props);

            s.FlushTo(c, 0);
        }

        private static void BuildSolarField(MoonContext c, Transform home, MoonShape s)
        {
            Vector2[] panels =
            {
                new(-36f, -24f), new(-36f, -10f), new(-36f, 6f), new(-36f, 22f),
                new(-23f, -26f), new(-23f, 28f),
            };
            for (int i = 0; i < panels.Length; i++)
            {
                float x = panels[i].x, z = panels[i].y;
                float gy = MoonPlan.GroundY(x, z);
                Vector3 pivot = new Vector3(x, gy + 1.85f, z);
                Quaternion tilt = Quaternion.Euler(26f, i % 2 == 0 ? 18f : -12f, 0f);
                s.Cylinder(MoonMat.HullDark, new Vector3(x, gy - 0.6f, z), pivot, 0.22f, 0.16f, 8, true);
                s.Box(MoonMat.HullWhite, pivot, new Vector3(4.6f, 0.14f, 2.2f), tilt);
                s.Box(MoonMat.SolarCell, pivot + tilt * Vector3.up * 0.08f, new Vector3(4.3f, 0.04f, 1.95f), tilt);
                c.Solid(home, "SolarPedestal_" + i, new Vector3(x, gy + 0.9f, z), new Vector3(0.6f, 1.8f, 0.6f), Quaternion.identity, SurfaceType.Metal, null, false);
            }

            // High-gain comms dish near NW solar flank
            Vector3 dish = MoonPlan.OnGround(-39f, 26f);
            s.Cylinder(MoonMat.SinteredPad, dish + Vector3.down * 0.6f, dish + Vector3.up * 0.45f, 1.4f, 1.2f, 8, true);
            s.Cylinder(MoonMat.HullWhite, dish + Vector3.up * 0.4f, dish + Vector3.up * 4.2f, 0.36f, 0.22f, 8, true);
            s.Cylinder(MoonMat.HullWhite, dish + Vector3.up * 4.2f, dish + new Vector3(1.8f, 5.4f, -1.2f), 0.3f, 2.4f, 12, false);
        }

        private static void BuildLunarRover(MoonContext c, Transform home, MoonShape s)
        {
            Vector3 at = MoonPlan.OnGround(-27f, -6f, 0.68f);
            Quaternion q = Quaternion.Euler(5f, 34f, -7f);
            c.Solid(home, "LunarRover_Deck", at, new Vector3(2.2f, 0.55f, 4.2f), q, SurfaceType.Metal, MoonMat.HullWhite, false);
            s.Box(MoonMat.FoilGold, at + q * new Vector3(0f, 0.52f, -1.2f), new Vector3(1.8f, 0.62f, 1.2f), q);
            s.Box(MoonMat.SafetyAmber, at + q * new Vector3(0f, 0.35f, 1.7f), new Vector3(2.25f, 0.14f, 0.24f), q);
            foreach (float sx in new[] { -1.15f, 1.15f })
                foreach (float sz in new[] { -1.4f, 1.4f })
                {
                    Vector3 w = at + q * new Vector3(sx, -0.32f, sz);
                    s.Cylinder(MoonMat.HullDark, w + q * Vector3.left * 0.2f, w + q * Vector3.right * 0.2f, 0.42f, 0.42f, 8, true);
                }
        }

        private static void BuildFloodMasts(MoonContext c, Transform lights, MoonShape s)
        {
            for (int i = 0; i < MoonPlan.FloodMasts.Length; i++)
            {
                Vector3 foot = MoonPlan.FloodMasts[i];
                Vector3 top = foot + Vector3.up * 8.4f;
                s.Cylinder(MoonMat.SinteredPad, foot + Vector3.down * 0.8f, foot + Vector3.up * 0.4f, 0.46f, 0.36f, 8, true);
                s.Cylinder(MoonMat.HullGrey, foot + Vector3.up * 0.3f, top, 0.14f, 0.09f, 8, true);

                Vector3 lookAt = i < 2 ? MoonPlan.OnGround(-27f, i == 0 ? -6f : 17f) : (i < 4 ? new Vector3(-12f, 0f, i == 2 ? -10f : 10f) : new Vector3(27f, 0f, i == 4 ? -15f : 15f));
                Vector3 dir = (lookAt - top).normalized;
                Quaternion q = Quaternion.LookRotation(dir);
                s.Box(MoonMat.HullDark, top + dir * 0.15f, new Vector3(1.1f, 0.46f, 0.34f), q);
                s.Box(MoonMat.LampCool, top + dir * 0.34f, new Vector3(0.96f, 0.30f, 0.06f), q);

                var l = AddLight(c, lights, "MoonFlood_" + i, top + dir * 0.44f, q, LightType.Spot,
                    new Color(0.88f, 0.94f, 1f), 1150000f, 38f, i < 2 ? LightShadows.Soft : LightShadows.None);
                l.spotAngle = 92f;
                l.innerSpotAngle = 48f;
            }
        }

        private static void BuildDomeAndHangarLights(MoonContext c, Transform lights)
        {
            // Wire per-dome normal & red emergency lights directly into MoonDomeBreach
            foreach (var d in MoonStructures.Domes)
            {
                float apex = d.isAtrium ? MoonPlan.AtriumApex : MoonPlan.SmallDomeApex;
                var normal = AddLight(c, lights, d.domeName + "_RingLight", d.center + Vector3.up * (apex - 0.65f),
                    Quaternion.identity, LightType.Point,
                    d.domeName == "Dome_A_Hab" ? new Color(0.82f, 1f, 0.84f) : new Color(0.90f, 0.95f, 1f),
                    d.isAtrium ? 18000f : 12000f, d.isAtrium ? 22f : 16f, LightShadows.None);
                var emerg = AddLight(c, lights, d.domeName + "_EmergencyRed", d.center + Vector3.up * (apex - 0.72f),
                    Quaternion.identity, LightType.Point, new Color(1f, 0.14f, 0.06f), 0f, 18f, LightShadows.None);
                emerg.enabled = false;
                d.normalLights = new[] { normal };
                d.emergencyLights = new[] { emerg };

                if (d.isAtrium)
                {
                    var emerg2 = AddLight(c, lights, d.domeName + "_EmergencyRed2", d.center + Vector3.up * 2.8f,
                        Quaternion.identity, LightType.Point, new Color(1f, 0.16f, 0.06f), 0f, 14f, LightShadows.None);
                    emerg2.enabled = false;
                    d.emergencyLights = new[] { emerg, emerg2 };
                }
            }

            // 4 Hangar high-bay floods (paired with ceiling light strips in MoonStructures)
            foreach (float z in new[] { -10f, -3.3f, 3.3f, 10f })
                AddLight(c, lights, "Hangar_HighBay", new Vector3(MoonPlan.HangarCenterX, MoonPlan.HangarHeight - 1.05f, z),
                    Quaternion.identity, LightType.Point, new Color(0.90f, 0.95f, 1f), 16500f, 20f, LightShadows.None);

            // 4 Airlock status indicator lights (cyan = pressurized)
            Vector3[] locks = { new(-13.2f, 3.0f, 0f), new(14.2f, 3.0f, 0f), new(-5f, 3.2f, 11.2f), new(5f, 3.2f, -11.2f) };
            for (int i = 0; i < locks.Length; i++)
                AddLight(c, lights, "Airlock_Status_" + i, locks[i], Quaternion.identity,
                    LightType.Point, new Color(0.32f, 0.88f, 1f), 4200f, 10f, LightShadows.None);
        }

        private static Light AddLight(MoonContext c, Transform parent, string name, Vector3 pos, Quaternion rot,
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
            hd.fadeDistance = 90f;
            hd.volumetricDimmer = 0f; // Vacuum has zero volumetric dust scatter
            l.lightUnit = type == LightType.Spot ? UnityEngine.Rendering.LightUnit.Candela : UnityEngine.Rendering.LightUnit.Lumen;
            l.intensity = intensity;
            go.SetActive(true);
            c.StaticLights.Add(l);
            return l;
        }

        private static void BuildCc0Props(MoonContext c, Transform home)
        {
            var p = MoonContext.Child(home, "PropsCC0");
            c.PlaceDetailModel(p, "powerbox", new Vector3(-7.6f, 0f, 2.2f), Quaternion.Euler(0f, 90f, 0f));
            c.PlaceDetailModel(p, "valverun", new Vector3(11.4f, 0f, -17.6f), Quaternion.Euler(0f, 0f, 0f));
            c.PlaceDetailModel(p, "toolchest", new Vector3(24.0f, 0f, -8.2f), Quaternion.Euler(0f, 90f, 0f));
            c.PlaceDetailModel(p, "gasbottle", new Vector3(33.2f, 0f, 6.2f), Quaternion.Euler(0f, 40f, 0f));
            c.PlaceDetailModel(p, "toolbox", new Vector3(22.4f, 0f, 4.5f), Quaternion.Euler(0f, -20f, 0f));
            c.PlaceDetailModel(p, "aircon", new Vector3(-11.2f, 0f, 26.8f), Quaternion.Euler(0f, 180f, 0f));
            c.PlaceDetailModel(p, "tube", new Vector3(19.2f, MoonPlan.HangarGantryY + 0.2f, 0f), Quaternion.Euler(0f, 90f, 0f));
        }

        private static void BuildScorchDecals(MoonContext c, Transform home)
        {
            var scorch = Resources.Load<Material>("LR2/FX/M_FX_FuelScorch");
            if (scorch == null) return;
            var d = MoonContext.Child(home, "Decals");
            Vector3[] pts = { new(27.5f, 0.2f, -6.5f), MoonPlan.OnGround(-27f, -6f, 0.2f) };
            for (int i = 0; i < pts.Length; i++)
            {
                var go = new GameObject("MoonScorch_" + i);
                go.SetActive(false);
                go.transform.SetParent(d, false);
                go.transform.SetPositionAndRotation(pts[i], Quaternion.Euler(90f, i * 65f, 0f));
                var dp = go.AddComponent<DecalProjector>();
                dp.material = scorch;
                dp.size = new Vector3(7f, 7f, 1.8f);
                dp.fadeFactor = 0.72f;
                dp.drawDistance = 90f;
                go.SetActive(true);
            }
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
