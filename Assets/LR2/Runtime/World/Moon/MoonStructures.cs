using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using Unity.AI.Navigation;
using UnityEngine;

namespace LR2.World.Moon
{
    /// <summary>
    /// B434: Selena Base core architecture — three geodesic pressurized domes (Atrium, Dome A, Dome B)
    /// with crackable glass panels wired to <see cref="MoonDomeBreach"/>, ribbed connecting corridors,
    /// four airlock vestibules, East Hangar Bay with cargo shuttle hard cover &amp; gantry catwalk,
    /// exterior EVA catwalk, air volumes, and PlayerClip boundary.
    /// </summary>
    public static class MoonStructures
    {
        public static readonly List<MoonDomeBreach> Domes = new List<MoonDomeBreach>(3);

        public static void Build(MoonContext c)
        {
            Domes.Clear();
            var bHome = MoonContext.Child(c.Structures, "Colony");
            var shape = new MoonShape();

            var airMap = BuildAirVolumes(c);
            BuildDome(c, bHome, shape, "Dome_Atrium", MoonPlan.AtriumCenter, MoonPlan.AtriumRadius, MoonPlan.AtriumApex, true,
                airMap.TryGetValue("Air_Atrium", out var av0) ? av0 : null);
            BuildDome(c, bHome, shape, "Dome_A_Hab", MoonPlan.DomeACenter, MoonPlan.SmallDomeRadius, MoonPlan.SmallDomeApex, false,
                airMap.TryGetValue("Air_DomeA", out var av1) ? av1 : null);
            BuildDome(c, bHome, shape, "Dome_B_Cmd", MoonPlan.DomeBCenter, MoonPlan.SmallDomeRadius, MoonPlan.SmallDomeApex, false,
                airMap.TryGetValue("Air_DomeB", out var av2) ? av2 : null);

            BuildCorridor(c, bHome, shape, "Corridor_N", new Vector3(-2.6f, 0f, 9.6f), new Vector3(-7.4f, 0f, 14.0f));
            BuildCorridor(c, bHome, shape, "Corridor_S", new Vector3(2.6f, 0f, -9.6f), new Vector3(7.4f, 0f, -14.0f));
            BuildAirlock(c, bHome, shape, "Airlock_W", new Vector3(-13.2f, 0f, 0f), 0f);
            BuildAirlock(c, bHome, shape, "Airlock_E", new Vector3(14.2f, 0f, 0f), 0f);

            BuildHangar(c, bHome, shape);
            BuildPlayerClip(c);

            shape.FlushTo(c, 0);
        }

        private static Dictionary<string, LR2AirVolume> BuildAirVolumes(MoonContext c)
        {
            var dict = new Dictionary<string, LR2AirVolume>(MoonPlan.AirVolumes.Length);
            var home = MoonContext.Child(c.Gameplay, "AirVolumes");
            foreach (var a in MoonPlan.AirVolumes)
            {
                // Inactive & NO BoxCollider so Awake sets _fill cleanly without obstructing players or bullets
                var go = new GameObject(a.name);
                go.SetActive(false);
                go.transform.SetParent(home, false);
                go.transform.position = a.center;
                var av = go.AddComponent<LR2AirVolume>();
                av.center = Vector3.zero;
                av.size = a.size;
                av.transitionMargin = a.margin;
                av.airDensity = 1f;
                av.soundFactor = 1f;
                av.breathable = true;
                av.pressureKpa = a.pressureKpa;
                av.temperatureC = a.tempC;
                av.pressurized = true;
                av.cycleSeconds = a.cycleSeconds;
                go.SetActive(true);
                dict[a.name] = av;
            }
            return dict;
        }

        private static void BuildDome(MoonContext c, Transform home, MoonShape s, string name,
            Vector3 ctr, float radius, float apex, bool isAtrium, LR2AirVolume airVolume)
        {
            var dHome = MoonContext.Child(home, name);
            dHome.position = ctr;

            // Sintered-regolith circular floor foundation sunk -0.9 m below grade
            s.Cylinder(MoonMat.SinteredPad, ctr + Vector3.down * 0.9f, ctr + Vector3.up * 0.04f, radius + 0.8f, radius + 0.4f, 16, true);
            c.Solid(dHome, name + "_Floor", ctr + Vector3.down * 0.25f, new Vector3(radius * 1.95f, 0.5f, radius * 1.95f), Quaternion.identity, SurfaceType.Concrete, null, false);

            // Low perimeter knee-wall segments leaving wide doorway openings (2.4 m wide x 2.8 m high) on cardinal faces
            const int segs = 12;
            float kneeH = 1.25f;
            for (int i = 0; i < segs; i++)
            {
                float a0 = (i / (float)segs) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)segs) * Mathf.PI * 2f;
                float am = (a0 + a1) * 0.5f;
                float deg = Mathf.Repeat(am * Mathf.Rad2Deg, 360f);
                // Keep cardinal doorway arcs clear (0, 90, 180, 270 deg)
                bool door = Mathf.Abs(Mathf.DeltaAngle(deg, 0f)) < 16f || Mathf.Abs(Mathf.DeltaAngle(deg, 90f)) < 16f
                         || Mathf.Abs(Mathf.DeltaAngle(deg, 180f)) < 16f || Mathf.Abs(Mathf.DeltaAngle(deg, 270f)) < 16f;
                Vector3 p0 = ctr + new Vector3(Mathf.Cos(a0) * radius, 0f, Mathf.Sin(a0) * radius);
                Vector3 p1 = ctr + new Vector3(Mathf.Cos(a1) * radius, 0f, Mathf.Sin(a1) * radius);

                // Heavy geodesic arch ribs from floor ring up to apex collar
                for (int r = 0; r < 4; r++)
                {
                    float e0 = (r / 4f) * (Mathf.PI * 0.48f);
                    float e1 = ((r + 1) / 4f) * (Mathf.PI * 0.48f);
                    Vector3 b0 = ctr + new Vector3(Mathf.Cos(a0) * radius * Mathf.Cos(e0), kneeH + Mathf.Sin(e0) * (apex - kneeH), Mathf.Sin(a0) * radius * Mathf.Cos(e0));
                    Vector3 b1 = ctr + new Vector3(Mathf.Cos(a0) * radius * Mathf.Cos(e1), kneeH + Mathf.Sin(e1) * (apex - kneeH), Mathf.Sin(a0) * radius * Mathf.Cos(e1));
                    s.Strut(MoonMat.HullWhite, b0, b1, 0.24f, 0.28f);
                    // Horizontal ring chord
                    Vector3 c1 = ctr + new Vector3(Mathf.Cos(a1) * radius * Mathf.Cos(e1), kneeH + Mathf.Sin(e1) * (apex - kneeH), Mathf.Sin(a1) * radius * Mathf.Cos(e1));
                    s.Strut(MoonMat.HullGrey, b1, c1, 0.16f, 0.18f);
                }

                if (!door)
                {
                    Vector3 mid = (p0 + p1) * 0.5f + Vector3.up * (kneeH * 0.5f);
                    float len = Vector3.Distance(p0, p1);
                    Quaternion q = Quaternion.LookRotation((p1 - p0).normalized);
                    c.Solid(dHome, name + "_Knee_" + i, mid, new Vector3(0.45f, kneeH, len + 0.15f), q, SurfaceType.Metal, MoonMat.HullWhite, false);
                }
                else
                {
                    // Doorway bulkhead frame (2.4 m wide x 2.8 m high)
                    Vector3 dm = (p0 + p1) * 0.5f;
                    Quaternion dq = Quaternion.LookRotation((p1 - p0).normalized);
                    s.Box(MoonMat.SafetyAmber, dm + Vector3.up * 2.88f, new Vector3(0.62f, 0.18f, 2.75f), dq);
                }
            }

            // Crown collar ring + overhead emissive fixture disc
            s.Cylinder(MoonMat.HullDark, ctr + Vector3.up * (apex - 0.35f), ctr + Vector3.up * (apex + 0.25f), 2.2f, 1.8f, 12, true);
            s.Cylinder(MoonMat.LampCool, ctr + Vector3.up * (apex - 0.44f), ctr + Vector3.up * (apex - 0.34f), 1.5f, 1.5f, 12, true);
            s.Cylinder(MoonMat.LampRed, ctr + Vector3.up * (apex - 0.42f), ctr + Vector3.up * (apex - 0.36f), 0.45f, 0.45f, 8, true);

            // Crackable dome breach controller & two targetable glass panels on opposite shoulders
            var breach = dHome.gameObject.AddComponent<MoonDomeBreach>();
            breach.domeName = name;
            breach.airVolume = airVolume;
            breach.center = ctr;
            breach.radius = radius;
            breach.isAtrium = isAtrium;
            var panels = new List<MoonDomePanel>(2);

            for (int side = 0; side < 2; side++)
            {
                float yaw = side == 0 ? 42f : 222f;
                Vector3 outward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                Vector3 pAt = ctr + outward * (radius * 0.80f) + Vector3.up * (apex * 0.48f);
                Quaternion pRot = Quaternion.LookRotation(outward) * Quaternion.Euler(-28f, 0f, 0f);

                var pGo = new GameObject(name + "_GlassPanel_" + side);
                pGo.transform.SetParent(dHome, false);
                pGo.transform.SetPositionAndRotation(pAt, pRot);
                pGo.transform.localScale = new Vector3(4.2f, 2.8f, 0.16f);
                pGo.layer = LR2Layers.Default;
                pGo.AddComponent<BoxCollider>();
                pGo.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Glass;
                pGo.AddComponent<MeshFilter>().sharedMesh = MoonShape.UnitCube;
                var mr = pGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = c.Mat(MoonMat.GlassClean);
                var panel = pGo.AddComponent<MoonDomePanel>();
                panel.breach = breach;
                panel.panelRenderer = mr;
                panels.Add(panel);
            }
            breach.panels = panels.ToArray();
            Domes.Add(breach);

            if (isAtrium) BuildAtriumInterior(c, dHome, s, ctr);
            else BuildSmallDomeInterior(c, dHome, s, ctr, name == "Dome_A_Hab");
        }

        private static void BuildAtriumInterior(MoonContext c, Transform home, MoonShape s, Vector3 ctr)
        {
            // Mezzanine ring gallery (y = 3.6 m) + 2 stairs + central life-support pillar
            s.Cylinder(MoonMat.HullWhite, ctr + Vector3.down * 0.2f, ctr + Vector3.up * 4.4f, 1.8f, 1.45f, 10, true);
            c.Solid(home, "Atrium_CorePillar", ctr + Vector3.up * 2.2f, new Vector3(2.9f, 4.4f, 2.9f), Quaternion.identity, SurfaceType.Metal, null, false);
            c.Solid(home, "Atrium_MezzW", ctr + new Vector3(-5.8f, MoonPlan.AtriumMezzY - 0.15f, 0f), new Vector3(4.4f, 0.3f, 8.2f), SurfaceType.Metal, MoonMat.HullGrey);
            c.Solid(home, "Atrium_MezzE", ctr + new Vector3(5.8f, MoonPlan.AtriumMezzY - 0.15f, 0f), new Vector3(4.4f, 0.3f, 8.2f), SurfaceType.Metal, MoonMat.HullGrey);
            c.Solid(home, "Atrium_MezzN", ctr + new Vector3(0f, MoonPlan.AtriumMezzY - 0.15f, 5.2f), new Vector3(7.4f, 0.3f, 2.6f), SurfaceType.Metal, MoonMat.HullGrey);
            c.Solid(home, "Atrium_MezzS", ctr + new Vector3(0f, MoonPlan.AtriumMezzY - 0.15f, -5.2f), new Vector3(7.4f, 0.3f, 2.6f), SurfaceType.Metal, MoonMat.HullGrey);

            // Waist-high console cover on ground ring
            c.Solid(home, "Atrium_CoverSW", ctr + new Vector3(-4.2f, 0.55f, -4.2f), new Vector3(2.4f, 1.1f, 0.8f), Quaternion.Euler(0f, 45f, 0f), SurfaceType.Metal, MoonMat.HullWhite, false);
            c.Solid(home, "Atrium_CoverNE", ctr + new Vector3(4.2f, 0.55f, 4.2f), new Vector3(2.4f, 1.1f, 0.8f), Quaternion.Euler(0f, 45f, 0f), SurfaceType.Metal, MoonMat.HullWhite, false);

            BuildStair(c, home, s, ctr + new Vector3(-5.8f, 0f, -8.8f), ctr + new Vector3(-5.8f, MoonPlan.AtriumMezzY, -4.1f), 1.8f);
            BuildStair(c, home, s, ctr + new Vector3(5.8f, 0f, 8.8f), ctr + new Vector3(5.8f, MoonPlan.AtriumMezzY, 4.1f), 1.8f);

            // Exterior EVA catwalk linking Atrium mezzanine toward Hangar
            c.Solid(home, "EVA_Catwalk", new Vector3(13.8f, 3.85f, 2.2f), new Vector3(9.4f, 0.3f, 2.2f), SurfaceType.Metal, MoonMat.HullGrey);
        }

        private static void BuildSmallDomeInterior(MoonContext c, Transform home, MoonShape s, Vector3 ctr, bool bioHab)
        {
            if (bioHab)
            {
                c.Solid(home, "Hab_PlanterL", ctr + new Vector3(-3.0f, 0.55f, 0f), new Vector3(1.5f, 1.1f, 4.2f), SurfaceType.Concrete, MoonMat.SinteredPad);
                c.Solid(home, "Hab_PlanterR", ctr + new Vector3(3.0f, 0.55f, 0f), new Vector3(1.5f, 1.1f, 4.2f), SurfaceType.Concrete, MoonMat.SinteredPad);
                s.Box(MoonMat.HydroPlant, ctr + new Vector3(-3.0f, 1.15f, 0f), new Vector3(1.2f, 0.34f, 3.8f), Quaternion.identity);
                s.Box(MoonMat.HydroPlant, ctr + new Vector3(3.0f, 1.15f, 0f), new Vector3(1.2f, 0.34f, 3.8f), Quaternion.identity);
            }
            else
            {
                c.Solid(home, "Cmd_ConsoleA", ctr + new Vector3(-2.8f, 0.55f, -1.6f), new Vector3(2.8f, 1.1f, 1.0f), SurfaceType.Metal, MoonMat.HullDark);
                c.Solid(home, "Cmd_ConsoleB", ctr + new Vector3(2.8f, 0.55f, 1.6f), new Vector3(2.8f, 1.1f, 1.0f), SurfaceType.Metal, MoonMat.HullDark);
                s.Box(MoonMat.AirlockCyan, ctr + new Vector3(-2.8f, 1.18f, -1.6f), new Vector3(2.2f, 0.14f, 0.12f), Quaternion.identity);
            }
        }

        private static void BuildCorridor(MoonContext c, Transform home, MoonShape s, string name, Vector3 a, Vector3 b)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            Quaternion q = Quaternion.LookRotation(d.normalized);
            Vector3 mid = (a + b) * 0.5f;
            c.Solid(home, name + "_Floor", mid + Vector3.down * 0.25f, new Vector3(3.8f, 0.5f, len + 1.4f), q, SurfaceType.Metal, MoonMat.SinteredPad, false);
            c.Solid(home, name + "_WallL", mid + q * new Vector3(-1.85f, 1.8f, 0f), new Vector3(0.32f, 3.6f, len), q, SurfaceType.Metal, MoonMat.HullWhite, false);
            c.Solid(home, name + "_WallR", mid + q * new Vector3(1.85f, 1.8f, 0f), new Vector3(0.32f, 3.6f, len), q, SurfaceType.Metal, MoonMat.HullWhite, false);
            c.Solid(home, name + "_Roof", mid + Vector3.up * 3.6f, new Vector3(4.0f, 0.34f, len + 0.6f), q, SurfaceType.Metal, MoonMat.HullGrey, false);
            // Exterior structural ribs every ~2.2 m
            int ribs = Mathf.Max(2, Mathf.FloorToInt(len / 2.2f));
            for (int i = 0; i <= ribs; i++)
            {
                Vector3 rp = Vector3.Lerp(a, b, i / (float)ribs);
                s.Box(MoonMat.HullDark, rp + Vector3.up * 1.8f, new Vector3(4.35f, 3.95f, 0.24f), q);
            }
        }

        private static void BuildAirlock(MoonContext c, Transform home, MoonShape s, string name, Vector3 ctr, float yaw)
        {
            Quaternion q = Quaternion.Euler(0f, yaw, 0f);
            c.Solid(home, name + "_Floor", ctr + Vector3.down * 0.25f, new Vector3(5.6f, 0.5f, 4.2f), q, SurfaceType.Metal, MoonMat.SinteredPad, false);
            c.Solid(home, name + "_WallN", ctr + q * new Vector3(0f, 1.75f, 1.9f), new Vector3(5.4f, 3.5f, 0.36f), q, SurfaceType.Metal, MoonMat.HullWhite, false);
            c.Solid(home, name + "_WallS", ctr + q * new Vector3(0f, 1.75f, -1.9f), new Vector3(5.4f, 3.5f, 0.36f), q, SurfaceType.Metal, MoonMat.HullWhite, false);
            c.Solid(home, name + "_Roof", ctr + Vector3.up * 3.5f, new Vector3(5.6f, 0.36f, 4.2f), q, SurfaceType.Metal, MoonMat.HullGrey, false);
            // Bolted amber frame + cyan status strip
            s.Box(MoonMat.SafetyAmber, ctr + q * new Vector3(-2.6f, 2.88f, 0f), new Vector3(0.28f, 0.22f, 3.8f), q);
            s.Box(MoonMat.SafetyAmber, ctr + q * new Vector3(2.6f, 2.88f, 0f), new Vector3(0.28f, 0.22f, 3.8f), q);
            s.Box(MoonMat.AirlockCyan, ctr + Vector3.up * 3.22f, new Vector3(2.8f, 0.12f, 0.24f), q);
        }

        private static void BuildHangar(MoonContext c, Transform home, MoonShape s)
        {
            float cx = MoonPlan.HangarCenterX, w = MoonPlan.HangarX1 - MoonPlan.HangarX0, l = MoonPlan.HangarZ1 - MoonPlan.HangarZ0;
            float h = MoonPlan.HangarHeight;
            var hg = MoonContext.Child(home, "HangarBay");

            c.Solid(hg, "Hangar_Floor", new Vector3(cx, -0.45f, 0f), new Vector3(w + 0.8f, 0.9f, l + 0.8f), SurfaceType.Concrete, MoonMat.SinteredPad);
            // Side walls leaving wide west airlock door & north/south aprons open
            c.Solid(hg, "Hangar_WallE", new Vector3(MoonPlan.HangarX1, h * 0.5f, 0f), new Vector3(0.45f, h, l), SurfaceType.Metal, MoonMat.HullWhite);
            c.Solid(hg, "Hangar_WallW_S", new Vector3(MoonPlan.HangarX0, h * 0.5f, -8.8f), new Vector3(0.45f, h, 12.4f), SurfaceType.Metal, MoonMat.HullWhite);
            c.Solid(hg, "Hangar_WallW_N", new Vector3(MoonPlan.HangarX0, h * 0.5f, 8.8f), new Vector3(0.45f, h, 12.4f), SurfaceType.Metal, MoonMat.HullWhite);
            c.Solid(hg, "Hangar_WallW_L", new Vector3(MoonPlan.HangarX0, 5.7f, 0f), new Vector3(0.45f, 5.4f, 5.2f), SurfaceType.Metal, MoonMat.HullGrey);
            for (int end = -1; end <= 1; end += 2)
            {
                float z = end * 14.8f;
                c.Solid(hg, "Hangar_EndL_" + end, new Vector3(cx - 5.8f, h * 0.5f, z), new Vector3(7.4f, h, 0.45f), SurfaceType.Metal, MoonMat.HullWhite);
                c.Solid(hg, "Hangar_EndR_" + end, new Vector3(cx + 5.8f, h * 0.5f, z), new Vector3(7.4f, h, 0.45f), SurfaceType.Metal, MoonMat.HullWhite);
                c.Solid(hg, "Hangar_EndLin_" + end, new Vector3(cx, 5.7f, z), new Vector3(4.2f, 5.4f, 0.45f), SurfaceType.Metal, MoonMat.SafetyAmber);
            }
            c.Solid(hg, "Hangar_Roof", new Vector3(cx, h, 0f), new Vector3(w + 1.0f, 0.45f, l + 1.0f), SurfaceType.Metal, MoonMat.HullGrey);

            // Overhead ribbed trusses & high-bay emissive light strips (4 paired lights)
            foreach (float z in new[] { -10f, -3.3f, 3.3f, 10f })
            {
                s.Box(MoonMat.HullDark, new Vector3(cx, h - 0.55f, z), new Vector3(w - 0.6f, 0.45f, 0.35f), Quaternion.identity);
                s.Box(MoonMat.LampCool, new Vector3(cx, h - 0.85f, z), new Vector3(5.6f, 0.12f, 0.30f), Quaternion.identity);
            }

            // Parked lunar cargo shuttle (major center hard cover)
            Vector3 sh = new Vector3(cx + 0.8f, 1.35f, 0f);
            c.Solid(hg, "Shuttle_Hull", sh, new Vector3(4.6f, 2.5f, 10.6f), SurfaceType.Metal, MoonMat.HullWhite);
            s.Cylinder(MoonMat.HullDark, sh + new Vector3(0f, 0f, -5.3f), sh + new Vector3(0f, 0.2f, -7.8f), 2.1f, 0.65f, 8, true);
            s.Cylinder(MoonMat.FoilGold, sh + new Vector3(0f, -0.3f, 5.3f), sh + new Vector3(0f, -0.3f, 6.4f), 1.9f, 1.6f, 8, true);
            foreach (float sx in new[] { -2.4f, 2.4f })
                foreach (float sz in new[] { -3.8f, 3.8f })
                    s.Strut(MoonMat.SafetyAmber, new Vector3(sh.x + sx, 0f, sh.z + sz), new Vector3(sh.x + sx * 0.7f, 0.9f, sh.z + sz), 0.32f, 0.32f);

            // Overhead gantry catwalk along West Hangar wall + 2 stairs
            c.Solid(hg, "Hangar_Gantry", new Vector3(20.1f, MoonPlan.HangarGantryY - 0.15f, 0f), new Vector3(3.2f, 0.3f, 18.0f), SurfaceType.Metal, MoonMat.HullGrey);
            BuildStair(c, hg, s, new Vector3(20.1f, 0f, -13.6f), new Vector3(20.1f, MoonPlan.HangarGantryY, -9.0f), 1.8f);
            BuildStair(c, hg, s, new Vector3(20.1f, 0f, 13.6f), new Vector3(20.1f, MoonPlan.HangarGantryY, 9.0f), 1.8f);
        }

        private static void BuildStair(MoonContext c, Transform parent, MoonShape s, Vector3 foot, Vector3 head, float width)
        {
            const float Thick = 0.26f;
            Vector3 run = head - foot;
            float len = run.magnitude;
            var turn = Quaternion.LookRotation(run.normalized, Vector3.Cross(run, Vector3.Cross(Vector3.up, run)).normalized);
            Vector3 mid = (foot + head) * 0.5f - turn * Vector3.up * (Thick * 0.5f);
            c.Solid(parent, "StairRamp", mid, new Vector3(width, Thick, len), turn, SurfaceType.Metal, null, false);

            int steps = Mathf.Max(4, Mathf.RoundToInt(Mathf.Abs(run.y) / 0.22f));
            Vector3 flat = new Vector3(run.x, 0f, run.z);
            var level = Quaternion.LookRotation(flat.normalized);
            float going = flat.magnitude / steps, rise = run.y / steps;
            for (int i = 0; i < steps; i++)
                s.Box(MoonMat.HullGrey, foot + flat.normalized * (going * (i + 0.5f)) + Vector3.up * (rise * (i + 0.5f)),
                    new Vector3(width - 0.08f, 0.06f, going + 0.04f), level);

            Vector3 side = Vector3.Cross(Vector3.up, flat.normalized);
            foreach (float sg in new[] { -1f, 1f })
            {
                Vector3 off = side * (sg * (width * 0.5f));
                s.Strut(MoonMat.HullDark, foot + off, head + off, 0.1f, 0.22f);
                s.Strut(MoonMat.SafetyAmber, foot + off + Vector3.up * 0.98f, head + off + Vector3.up * 0.98f, 0.05f, 0.05f);
                var rail = new GameObject("Clip_StairRail");
                rail.transform.SetParent(parent, false);
                rail.transform.SetPositionAndRotation(mid + off + Vector3.up * 0.65f, turn);
                rail.layer = LR2Layers.PlayerClip;
                rail.AddComponent<BoxCollider>().size = new Vector3(0.08f, 1.3f, len);
            }
        }

        private static void BuildPlayerClip(MoonContext c)
        {
            var home = MoonContext.Child(c.Structures, "PlayerClip");
            void Wall(Vector3 at, Vector3 size, bool noNav)
            {
                var go = new GameObject("Clip");
                go.transform.SetParent(home, false);
                go.transform.localPosition = at;
                go.layer = LR2Layers.PlayerClip;
                go.AddComponent<BoxCollider>().size = size;
                if (noNav) go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
            }
            float x = MoonPlan.HalfX, z = MoonPlan.HalfZ, h = MoonPlan.ClipHigh - MoonPlan.ClipLow, y = (MoonPlan.ClipHigh + MoonPlan.ClipLow) * 0.5f;
            Wall(new Vector3(-x - 0.25f, y, 0f), new Vector3(0.5f, h, z * 2f + 2f), false);
            Wall(new Vector3(x + 0.25f, y, 0f), new Vector3(0.5f, h, z * 2f + 2f), false);
            Wall(new Vector3(0f, y, -z - 0.25f), new Vector3(x * 2f + 2f, h, 0.5f), false);
            Wall(new Vector3(0f, y, z + 0.25f), new Vector3(x * 2f + 2f, h, 0.5f), false);
            Wall(new Vector3(0f, MoonPlan.ClipHigh + 0.25f, 0f), new Vector3(x * 2f + 2f, 0.5f, z * 2f + 2f), true);
        }
    }
}
