using LR2.Combat;
using LR2.Core;
using Unity.AI.Navigation;
using UnityEngine;

namespace LR2.World.Mars
{
    /// <summary>
    /// B433: handcrafted structures for Redrock Pit — arched pressurized Greenhouse, central Rotary Drill Rig,
    /// pitched hexagonal Crashed Cargo Lander, Overhead Slurry Pipe Bridge, East Ore Crusher & Assay Lab,
    /// South/North white tarpaulin supply canopies, air volume boxes, and PlayerClip boundary.
    /// Every structural footing sinks below GroundY so nothing floats.
    /// </summary>
    public static class MarsStructures
    {
        public static Transform DrillHead { get; private set; }

        public static void Build(MarsContext c)
        {
            DrillHead = null;
            var sHome = MarsContext.Child(c.Structures, "Buildings");
            var shape = new MarsShape();

            BuildGreenhouse(c, sHome, shape);
            BuildDrillRig(c, sHome, shape);
            BuildCrashedLander(c, sHome, shape);
            BuildSlurryBridge(c, sHome, shape);
            BuildAssayAndCrusher(c, sHome, shape);
            BuildTarpCanopies(c, sHome, shape);
            BuildAirVolumes(c);
            BuildPlayerClip(c);

            shape.FlushTo(c, 0);
        }

        private static void BuildGreenhouse(MarsContext c, Transform home, MarsShape s)
        {
            float cx = -26f, fy = MarsPlan.GreenhouseFloor;
            float w = 14f, l = 24f;
            var gh = MarsContext.Child(home, "Greenhouse");

            // Concrete plinth skirt sunk 1.2 m deep into the terrace
            c.Solid(gh, "GH_Foundation", new Vector3(cx, fy - 0.6f, 0f), new Vector3(w + 0.6f, 1.2f, l + 0.6f), SurfaceType.Concrete, MarsMat.Concrete);

            // End bulkheads with 2.4 m wide x 2.6 m high airlock doors (S & N)
            for (int end = -1; end <= 1; end += 2)
            {
                float z = end * (l * 0.5f - 0.2f);
                c.Solid(gh, "GH_EndL_" + end, new Vector3(cx - 4.1f, fy + 1.9f, z), new Vector3(5.8f, 3.8f, 0.4f), SurfaceType.Metal, MarsMat.PaintRust);
                c.Solid(gh, "GH_EndR_" + end, new Vector3(cx + 4.1f, fy + 1.9f, z), new Vector3(5.8f, 3.8f, 0.4f), SurfaceType.Metal, MarsMat.PaintRust);
                c.Solid(gh, "GH_EndLintel_" + end, new Vector3(cx, fy + 3.2f, z), new Vector3(2.4f, 1.2f, 0.4f), SurfaceType.Metal, MarsMat.DarkSteel);
                // Framed airlock collar
                s.Box(MarsMat.SafetyYellow, new Vector3(cx, fy + 2.65f, z + end * 0.28f), new Vector3(2.9f, 0.18f, 0.22f), Quaternion.identity);
                s.Box(MarsMat.DarkSteel, new Vector3(cx - 1.32f, fy + 1.3f, z + end * 0.24f), new Vector3(0.24f, 2.6f, 0.26f), Quaternion.identity);
                s.Box(MarsMat.DarkSteel, new Vector3(cx + 1.32f, fy + 1.3f, z + end * 0.24f), new Vector3(0.24f, 2.6f, 0.26f), Quaternion.identity);
            }

            // Side low knee walls with East & West doorway openings (2.2 m wide x 2.6 m high)
            for (int side = -1; side <= 1; side += 2)
            {
                float x = cx + side * (w * 0.5f - 0.2f);
                c.Solid(gh, "GH_SideS_" + side, new Vector3(x, fy + 0.6f, -6.5f), new Vector3(0.4f, 1.2f, 10.6f), SurfaceType.Concrete, MarsMat.Concrete);
                c.Solid(gh, "GH_SideN_" + side, new Vector3(x, fy + 0.6f, 6.5f), new Vector3(0.4f, 1.2f, 10.6f), SurfaceType.Concrete, MarsMat.Concrete);
                // Upper glazed sidewall collision panels (keeps air visual solid, open doorways clear)
                c.Solid(gh, "GH_GlassColS_" + side, new Vector3(x, fy + 2.35f, -6.5f), new Vector3(0.18f, 2.3f, 10.6f), SurfaceType.Glass, MarsMat.GlassGrow);
                c.Solid(gh, "GH_GlassColN_" + side, new Vector3(x, fy + 2.35f, 6.5f), new Vector3(0.18f, 2.3f, 10.6f), SurfaceType.Glass, MarsMat.GlassGrow);
                s.Box(MarsMat.SafetyYellow, new Vector3(x + side * 0.22f, fy + 2.65f, 0f), new Vector3(0.22f, 0.16f, 2.6f), Quaternion.identity);
            }

            // Arched steel ribs & vaulted glass canopy (apex 5.6 m)
            float radius = w * 0.5f;
            float kneeY = fy + 1.4f;
            for (int i = 0; i <= 6; i++)
            {
                float z = -l * 0.5f + i * (l / 6f);
                for (int a = 0; a < 8; a++)
                {
                    float t0 = (a / 8f) * Mathf.PI;
                    float t1 = ((a + 1) / 8f) * Mathf.PI;
                    Vector3 p0 = new Vector3(cx + Mathf.Cos(t0) * radius, kneeY + Mathf.Sin(t0) * 3.6f, z);
                    Vector3 p1 = new Vector3(cx + Mathf.Cos(t1) * radius, kneeY + Mathf.Sin(t1) * 3.6f, z);
                    s.Strut(MarsMat.DarkSteel, p0, p1, 0.22f, 0.28f);
                }
            }
            // Curved glazing strips + dust-bleached tarp shade band down the sunny west shoulder
            for (int a = 0; a < 8; a++)
            {
                float t0 = (a / 8f) * Mathf.PI;
                float t1 = ((a + 1) / 8f) * Mathf.PI;
                Vector3 q0 = new Vector3(cx + Mathf.Cos(t0) * (radius - 0.12f), kneeY + Mathf.Sin(t0) * 3.48f, -l * 0.5f);
                Vector3 q1 = new Vector3(cx + Mathf.Cos(t1) * (radius - 0.12f), kneeY + Mathf.Sin(t1) * 3.48f, -l * 0.5f);
                Vector3 q2 = q1 + Vector3.forward * l;
                Vector3 q3 = q0 + Vector3.forward * l;
                Vector3 n = Vector3.Cross(q1 - q0, q3 - q0).normalized;
                s.Quad(a >= 5 ? MarsMat.TarpWhite : MarsMat.GlassGrow, q0, q1, q2, q3, n);
            }

            // Interior hydroponic planter troughs (waist-high tactical cover 1.05 m)
            float[] px = { cx - 3.6f, cx + 3.6f };
            float[] pz = { -6.0f, 6.0f };
            foreach (float x in px)
                foreach (float z in pz)
                {
                    c.Solid(gh, "GH_Planter", new Vector3(x, fy + 0.52f, z), new Vector3(1.5f, 1.04f, 4.8f), SurfaceType.Concrete, MarsMat.Concrete);
                    s.Box(MarsMat.HydroPlant, new Vector3(x, fy + 1.12f, z), new Vector3(1.22f, 0.36f, 4.4f), Quaternion.identity);
                    s.Box(MarsMat.DarkSteel, new Vector3(x, fy + 1.02f, z), new Vector3(1.56f, 0.08f, 4.86f), Quaternion.identity);
                }

            // Suspended grow-light frames matching the 4 point lights placed in MarsDressing
            foreach (float z in new[] { -7.5f, -2.5f, 2.5f, 7.5f })
            {
                s.Strut(MarsMat.DarkSteel, new Vector3(cx - 2.6f, fy + 3.7f, z), new Vector3(cx + 2.6f, fy + 3.7f, z), 0.14f, 0.14f);
                s.Box(MarsMat.LampGrow, new Vector3(cx, fy + 3.58f, z), new Vector3(4.2f, 0.10f, 0.24f), Quaternion.identity);
                s.Strut(MarsMat.DarkSteel, new Vector3(cx - 1.8f, fy + 3.7f, z), new Vector3(cx - 1.8f, fy + 4.7f, z), 0.05f, 0.05f);
                s.Strut(MarsMat.DarkSteel, new Vector3(cx + 1.8f, fy + 3.7f, z), new Vector3(cx + 1.8f, fy + 4.7f, z), 0.05f, 0.05f);
            }
        }

        private static void BuildDrillRig(MarsContext c, Transform home, MarsShape s)
        {
            Vector3 ctr = MarsPlan.DrillCenter;
            float baseY = ctr.y;
            float deckY = MarsPlan.DrillDeckY;
            var rig = MarsContext.Child(home, "DrillRig");

            // Heavy concrete octagonal collar sunk into pit floor
            s.Cylinder(MarsMat.Concrete, ctr + Vector3.down * 1.4f, ctr + Vector3.up * 0.35f, 5.8f, 5.2f, 8, true);

            // Elevated platform deck collider (y = 2.4 m) + chamfered skirt fascia
            c.Solid(rig, "Drill_Deck", new Vector3(ctr.x, deckY - 0.18f, ctr.z), new Vector3(11.2f, 0.36f, 9.4f), SurfaceType.Metal, MarsMat.RustMetal);
            s.Box(MarsMat.SafetyYellow, new Vector3(ctr.x, deckY - 0.18f, ctr.z - 4.74f), new Vector3(11.3f, 0.18f, 0.12f), Quaternion.identity);
            s.Box(MarsMat.SafetyYellow, new Vector3(ctr.x, deckY - 0.18f, ctr.z + 4.74f), new Vector3(11.3f, 0.18f, 0.12f), Quaternion.identity);

            // 4 corner legs sunk into pit + cross-bracing
            Vector3[] corners =
            {
                new(-5.1f, 0f, -4.2f), new(5.1f, 0f, -4.2f), new(-5.1f, 0f, 4.2f), new(5.1f, 0f, 4.2f)
            };
            foreach (var off in corners)
            {
                Vector3 foot = new Vector3(ctr.x + off.x, baseY - 1.2f, ctr.z + off.z);
                Vector3 top = new Vector3(ctr.x + off.x, deckY, ctr.z + off.z);
                c.Solid(rig, "Drill_Leg", (foot + top) * 0.5f, new Vector3(0.55f, top.y - foot.y, 0.55f), SurfaceType.Metal, MarsMat.DarkSteel);
            }

            // 14 m tapered steel derrick lattice
            for (int tier = 0; tier < 4; tier++)
            {
                float y0 = deckY + tier * 2.9f;
                float y1 = y0 + 2.9f;
                float w0 = Mathf.Lerp(2.9f, 0.95f, tier / 4f);
                float w1 = Mathf.Lerp(2.9f, 0.95f, (tier + 1) / 4f);
                for (int k = 0; k < 4; k++)
                {
                    Vector2 a0 = Corner2(k, w0), b0 = Corner2((k + 1) % 4, w0);
                    Vector2 a1 = Corner2(k, w1), b1 = Corner2((k + 1) % 4, w1);
                    Vector3 p0 = new Vector3(ctr.x + a0.x, y0, ctr.z + a0.y);
                    Vector3 p1 = new Vector3(ctr.x + a1.x, y1, ctr.z + a1.y);
                    Vector3 q0 = new Vector3(ctr.x + b0.x, y0, ctr.z + b0.y);
                    Vector3 q1 = new Vector3(ctr.x + b1.x, y1, ctr.z + b1.y);
                    s.Strut(MarsMat.RustMetal, p0, p1, 0.22f);
                    s.Strut(MarsMat.DarkSteel, p0, q0, 0.16f);
                    s.Strut(MarsMat.DarkSteel, p0, q1, 0.10f);
                }
            }
            // Crown cap + warning beacon bulb
            s.Box(MarsMat.DarkSteel, new Vector3(ctr.x, deckY + 11.75f, ctr.z), new Vector3(2.3f, 0.35f, 2.3f), Quaternion.identity);
            s.Cylinder(MarsMat.LampRed, new Vector3(ctr.x, deckY + 11.9f, ctr.z), new Vector3(ctr.x, deckY + 12.6f, ctr.z), 0.22f, 0.18f, 8, true);

            // Rotating drill shaft & auger head (animated in MarsStorm)
            var headGo = new GameObject("DrillHead");
            headGo.transform.SetParent(rig, false);
            headGo.transform.position = new Vector3(ctr.x, deckY, ctr.z);
            var ds = new MarsShape();
            ds.Cylinder(MarsMat.DarkSteel, new Vector3(0f, -4.6f, 0f), new Vector3(0f, 8.2f, 0f), 0.44f, 0.32f, 10, true);
            for (int f = 0; f < 6; f++)
            {
                float fy = -4.2f + f * 0.55f;
                ds.Cylinder(MarsMat.SafetyYellow, new Vector3(0f, fy, 0f), new Vector3(0f, fy + 0.18f, 0f), 0.95f, 0.65f, 6, true);
            }
            var dm = ds.ToMesh(MarsMat.DarkSteel, "DrillBitMesh");
            c.MergedMeshes.Add(dm);
            headGo.AddComponent<MeshFilter>().sharedMesh = dm;
            headGo.AddComponent<MeshRenderer>().sharedMaterial = c.Mat(MarsMat.DarkSteel);
            DrillHead = headGo.transform;

            // Two ramps/stairs leading up to Drill Deck (North & South) with PlayerClip rails
            BuildStair(c, rig, s, new Vector3(ctr.x - 1.2f, MarsPlan.GroundY(ctr.x - 1.2f, ctr.z - 10.6f), ctr.z - 10.6f),
                new Vector3(ctr.x - 1.2f, deckY, ctr.z - 4.7f), 1.9f);
            BuildStair(c, rig, s, new Vector3(ctr.x + 1.2f, MarsPlan.GroundY(ctr.x + 1.2f, ctr.z + 10.6f), ctr.z + 10.6f),
                new Vector3(ctr.x + 1.2f, deckY, ctr.z + 4.7f), 1.9f);

            // Waist-high deck parapet blocks leaving jump & stair gaps clear
            c.Solid(rig, "Drill_ParapetW", new Vector3(ctr.x - 5.4f, deckY + 0.55f, ctr.z), new Vector3(0.32f, 1.1f, 5.2f), SurfaceType.Metal, MarsMat.RustMetal);
            c.Solid(rig, "Drill_ParapetE", new Vector3(ctr.x + 5.4f, deckY + 0.55f, ctr.z), new Vector3(0.32f, 1.1f, 5.2f), SurfaceType.Metal, MarsMat.RustMetal);
        }

        private static void BuildCrashedLander(MarsContext c, Transform home, MarsShape s)
        {
            var root = MarsContext.Child(home, "CrashedLander");
            root.position = MarsPlan.LanderCenter + Vector3.up * 1.1f;
            root.rotation = Quaternion.Euler(MarsPlan.LanderPitch, MarsPlan.LanderYaw, -8f);
            Quaternion rot = root.rotation;
            Vector3 pos = root.position;

            var ls = new MarsShape();
            // Hexagonal faceted split hull: bottom floor + two angled armored flank shells leaving a walk-through cargo bay
            c.Solid(root, "Lander_Floor", pos + rot * new Vector3(0f, -0.7f, 0f), new Vector3(4.6f, 0.45f, 7.6f), rot, SurfaceType.Metal, MarsMat.DarkSteel, false);
            c.Solid(root, "Lander_WallL", pos + rot * new Vector3(-2.35f, 0.9f, 0f), new Vector3(0.42f, 3.1f, 7.0f), rot * Quaternion.Euler(0f, 0f, -14f), SurfaceType.Metal, MarsMat.LanderHull, false);
            c.Solid(root, "Lander_WallR", pos + rot * new Vector3(2.35f, 0.9f, 0f), new Vector3(0.42f, 3.1f, 7.0f), rot * Quaternion.Euler(0f, 0f, 14f), SurfaceType.Metal, MarsMat.LanderHull, false);
            c.Solid(root, "Lander_Roof", pos + rot * new Vector3(0f, 2.55f, -0.6f), new Vector3(4.1f, 0.45f, 5.2f), rot, SurfaceType.Metal, MarsMat.LanderHull, false);

            // Gold foil thermal blankets + nose cone fairing + twin thruster bells
            ls.Cylinder(MarsMat.LanderGold, pos + rot * new Vector3(0f, -0.4f, -3.5f), pos + rot * new Vector3(0f, 1.8f, -5.2f), 2.1f, 0.7f, 6, true);
            ls.Cylinder(MarsMat.DarkSteel, pos + rot * new Vector3(-1.3f, 0.3f, 3.8f), pos + rot * new Vector3(-1.3f, 0.1f, 5.1f), 0.75f, 1.05f, 8, false);
            ls.Cylinder(MarsMat.DarkSteel, pos + rot * new Vector3(1.3f, 0.3f, 3.8f), pos + rot * new Vector3(1.3f, 0.1f, 5.1f), 0.75f, 1.05f, 8, false);

            // Four buckled landing struts anchored deep into the crater floor
            Vector3[] legs = { new(-2.2f, -0.5f, -2.5f), new(2.2f, -0.5f, -2.5f), new(-2.2f, -0.5f, 2.5f), new(2.2f, -0.5f, 2.5f) };
            for (int i = 0; i < legs.Length; i++)
            {
                Vector3 hip = pos + rot * legs[i];
                Vector3 foot = hip + rot * new Vector3(Mathf.Sign(legs[i].x) * 2.8f, -2.6f, Mathf.Sign(legs[i].z) * 1.2f);
                ls.Strut(MarsMat.DarkSteel, hip, foot, 0.28f, 0.28f);
                ls.Cylinder(MarsMat.SafetyYellow, foot + Vector3.down * 0.4f, foot + Vector3.up * 0.15f, 0.65f, 0.55f, 8, true);
            }

            // Cracked tilted solar wing resting half-buried beside the hull
            Vector3 wingAt = MarsPlan.LanderCenter + new Vector3(5.6f, 0.9f, -1.8f);
            Quaternion wingRot = Quaternion.Euler(26f, 44f, -19f);
            c.Solid(root, "Lander_SolarWing", wingAt, new Vector3(5.4f, 0.18f, 2.2f), wingRot, SurfaceType.Metal, MarsMat.SolarCell, false);
            ls.Box(MarsMat.DarkSteel, wingAt, new Vector3(5.5f, 0.14f, 0.14f), wingRot);

            // Spilled cargo pods acting as low cover around the crater rim
            Vector3[] pods =
            {
                MarsPlan.OnGround(-6.2f, 10.5f, 0.55f),
                MarsPlan.OnGround(4.8f, 17.5f, 0.55f),
                MarsPlan.OnGround(-5.5f, 18.2f, 0.55f),
            };
            for (int i = 0; i < pods.Length; i++)
            {
                var q = Quaternion.Euler(0f, 18f + i * 47f, (i - 1) * 6f);
                c.Solid(root, "CargoPod_" + i, pods[i], new Vector3(2.2f, 1.3f, 1.35f), q, SurfaceType.Metal, i == 1 ? MarsMat.PaintRust : MarsMat.LanderHull, false);
                ls.Box(MarsMat.SafetyYellow, pods[i] + q * Vector3.up * 0.66f, new Vector3(2.25f, 0.08f, 0.25f), q);
            }

            ls.FlushTo(c, 0);
        }

        private static void BuildSlurryBridge(MarsContext c, Transform home, MarsShape s)
        {
            float y = MarsPlan.SlurryBridgeY, z = -15f;
            var br = MarsContext.Child(home, "SlurryBridge");

            // Elevated catwalk spanning x -17..+17
            c.Solid(br, "Bridge_Deck", new Vector3(0f, y - 0.16f, z), new Vector3(34f, 0.32f, 2.6f), SurfaceType.Metal, MarsMat.RustMetal);
            // Large parallel orange slurry pipeline slung underneath
            s.FlangedPipe(MarsMat.PipeOrange, MarsMat.DarkSteel, new Vector3(-19f, y - 0.72f, z - 0.75f), new Vector3(19f, y - 0.72f, z - 0.75f), 0.38f, 10);
            s.FlangedPipe(MarsMat.RustMetal, MarsMat.DarkSteel, new Vector3(-19f, y - 0.68f, z + 0.85f), new Vector3(19f, y - 0.68f, z + 0.85f), 0.28f, 10);

            // Support A-frame piers sunk into ground
            foreach (float px in new[] { -14f, -6f, 6f, 14f })
            {
                float gy = MarsPlan.GroundY(px, z);
                c.Solid(br, "Bridge_Pier", new Vector3(px, (gy - 1f + y - 0.3f) * 0.5f, z), new Vector3(0.7f, y - gy + 0.7f, 2.1f), SurfaceType.Metal, MarsMat.DarkSteel);
                s.Box(MarsMat.Concrete, new Vector3(px, gy - 0.25f, z), new Vector3(1.5f, 1.1f, 2.7f), Quaternion.identity);
            }

            // Mid-span parapet cover & safety rails
            c.Solid(br, "Bridge_CoverN", new Vector3(0f, y + 0.55f, z + 1.18f), new Vector3(14f, 1.1f, 0.2f), SurfaceType.Metal, MarsMat.PaintRust);
            c.Solid(br, "Bridge_CoverS", new Vector3(-8f, y + 0.55f, z - 1.18f), new Vector3(8f, 1.1f, 0.2f), SurfaceType.Metal, MarsMat.PaintRust);
            c.Solid(br, "Bridge_CoverS2", new Vector3(8f, y + 0.55f, z - 1.18f), new Vector3(8f, 1.1f, 0.2f), SurfaceType.Metal, MarsMat.PaintRust);

            // Stairs at both outer ends connecting down to west & east terraces
            BuildStair(c, br, s, new Vector3(-17.8f, MarsPlan.GroundY(-17.8f, z - 6.2f), z - 6.2f), new Vector3(-16.2f, y, z - 1.3f), 1.8f);
            BuildStair(c, br, s, new Vector3(17.8f, MarsPlan.GroundY(17.8f, z + 6.2f), z + 6.2f), new Vector3(16.2f, y, z + 1.3f), 1.8f);
        }

        private static void BuildAssayAndCrusher(MarsContext c, Transform home, MarsShape s)
        {
            float cx = 26f, fy = MarsPlan.AssayFloor;
            var lab = MarsContext.Child(home, "AssayCrusher");

            // Concrete slab foundation sunk below terrace
            c.Solid(lab, "Lab_Foundation", new Vector3(cx, fy - 0.7f, 0f), new Vector3(15.6f, 1.4f, 22.8f), SurfaceType.Concrete, MarsMat.Concrete);

            // Pressurized Assay Control Room (z -5..+5, x 19.5..32.5, height 4.2 m)
            c.Solid(lab, "Lab_WallW_S", new Vector3(19.7f, fy + 2.0f, -3.2f), new Vector3(0.4f, 4.0f, 3.6f), SurfaceType.Metal, MarsMat.PaintRust);
            c.Solid(lab, "Lab_WallW_N", new Vector3(19.7f, fy + 2.0f, 3.2f), new Vector3(0.4f, 4.0f, 3.6f), SurfaceType.Metal, MarsMat.PaintRust);
            c.Solid(lab, "Lab_WallW_L", new Vector3(19.7f, fy + 3.3f, 0f), new Vector3(0.4f, 1.4f, 2.8f), SurfaceType.Metal, MarsMat.DarkSteel);

            c.Solid(lab, "Lab_WallE", new Vector3(32.3f, fy + 2.0f, 0f), new Vector3(0.4f, 4.0f, 10.0f), SurfaceType.Metal, MarsMat.PaintRust);
            for (int end = -1; end <= 1; end += 2)
            {
                float z = end * 4.9f;
                c.Solid(lab, "Lab_EndL_" + end, new Vector3(cx - 3.8f, fy + 2.0f, z), new Vector3(5.0f, 4.0f, 0.4f), SurfaceType.Metal, MarsMat.PaintRust);
                c.Solid(lab, "Lab_EndR_" + end, new Vector3(cx + 3.8f, fy + 2.0f, z), new Vector3(5.0f, 4.0f, 0.4f), SurfaceType.Metal, MarsMat.PaintRust);
                c.Solid(lab, "Lab_EndLin_" + end, new Vector3(cx, fy + 3.3f, z), new Vector3(2.6f, 1.4f, 0.4f), SurfaceType.Metal, MarsMat.DarkSteel);
                s.Box(MarsMat.SafetyYellow, new Vector3(cx, fy + 2.68f, z + end * 0.28f), new Vector3(2.8f, 0.16f, 0.20f), Quaternion.identity);
            }
            c.Solid(lab, "Lab_Roof", new Vector3(cx, MarsPlan.AssayCatwalk - 0.18f, 0f), new Vector3(13.4f, 0.36f, 10.6f), SurfaceType.Metal, MarsMat.DarkSteel);

            // Ore crusher hopper towers flanking the control room (North & South)
            foreach (int side in new[] { -1, 1 })
            {
                float z = side * 8.4f;
                c.Solid(lab, "Crusher_Hopper_" + side, new Vector3(cx + 1.5f, fy + 2.4f, z), new Vector3(5.4f, 4.8f, 4.2f), SurfaceType.Metal, MarsMat.RustMetal);
                s.Cylinder(MarsMat.DarkSteel, new Vector3(cx + 1.5f, fy + 4.8f, z), new Vector3(cx + 1.5f, fy + 6.9f, z), 2.5f, 1.2f, 8, true);
                s.FlangedPipe(MarsMat.PipeOrange, MarsMat.DarkSteel, new Vector3(cx - 1.2f, fy + 3.6f, z), new Vector3(cx - 5.2f, fy + 3.6f, z), 0.32f, 8);
            }

            // Stairs up to Assay Catwalk roof overlooking the 70 m East Haul Road
            BuildStair(c, lab, s, new Vector3(30.4f, fy, -11.4f), new Vector3(30.4f, MarsPlan.AssayCatwalk, -5.2f), 1.8f);
            BuildStair(c, lab, s, new Vector3(30.4f, fy, 11.4f), new Vector3(30.4f, MarsPlan.AssayCatwalk, 5.2f), 1.8f);

            // Interior assay desk cover & emissive lamp fixtures
            c.Solid(lab, "Lab_Console", new Vector3(cx, fy + 0.55f, 0f), new Vector3(1.2f, 1.1f, 3.8f), SurfaceType.Metal, MarsMat.DarkSteel);
            s.Box(MarsMat.LampCool, new Vector3(cx - 2.6f, fy + 3.85f, 0f), new Vector3(2.2f, 0.10f, 0.22f), Quaternion.identity);
            s.Box(MarsMat.LampWarm, new Vector3(cx + 2.6f, fy + 3.85f, 0f), new Vector3(2.2f, 0.10f, 0.22f), Quaternion.identity);
        }

        private static void BuildTarpCanopies(MarsContext c, Transform home, MarsShape s)
        {
            var tarps = MarsContext.Child(home, "TarpCanopies");
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 ctr = new Vector3(-26f, MarsPlan.GroundY(-26f, side * 21f), side * 21f);
                float h = 4.2f, hw = 4.6f, hl = 3.8f;
                Vector3 p00 = ctr + new Vector3(-hw, h, -hl);
                Vector3 p10 = ctr + new Vector3(hw, h - 0.35f, -hl);
                Vector3 p11 = ctr + new Vector3(hw, h - 0.35f, hl);
                Vector3 p01 = ctr + new Vector3(-hw, h, hl);

                // Sagged white tarpaulin overhead
                s.CatenaryTarp(MarsMat.TarpWhite, p00, p10, p11, p01, 0.55f, 6, 5);
                // Corner steel stanchions sunk deep into the Martian dust
                foreach (var p in new[] { p00, p10, p11, p01 })
                {
                    float gy = MarsPlan.GroundY(p.x, p.z);
                    c.Solid(tarps, "TarpPost", new Vector3(p.x, (gy - 0.8f + p.y) * 0.5f, p.z), new Vector3(0.24f, p.y - gy + 0.8f, 0.24f), SurfaceType.Metal, MarsMat.DarkSteel);
                }
                // Supply crates underneath as tactical cover
                c.Solid(tarps, "SupplyCrate_" + side, MarsPlan.OnGround(ctr.x - 1.6f, ctr.z, 0.55f), new Vector3(2.2f, 1.2f, 1.3f), SurfaceType.Metal, MarsMat.PaintRust);
                c.Solid(tarps, "SupplyCrate2_" + side, MarsPlan.OnGround(ctr.x + 1.8f, ctr.z + side * 0.6f, 0.55f), new Vector3(1.8f, 1.15f, 1.2f), SurfaceType.Metal, MarsMat.Concrete);
            }
        }

        private static void BuildStair(MarsContext c, Transform parent, MarsShape s, Vector3 foot, Vector3 head, float width)
        {
            const float Thick = 0.28f;
            Vector3 run = head - foot;
            float len = run.magnitude;
            var turn = Quaternion.LookRotation(run.normalized, Vector3.Cross(run, Vector3.Cross(Vector3.up, run)).normalized);
            Vector3 mid = (foot + head) * 0.5f - turn * Vector3.up * (Thick * 0.5f);
            c.Solid(parent, "StairRamp", mid, new Vector3(width, Thick, len), turn, SurfaceType.Metal, null, false);

            int steps = Mathf.Max(4, Mathf.RoundToInt(Mathf.Abs(run.y) / 0.20f));
            Vector3 flat = new Vector3(run.x, 0f, run.z);
            var level = Quaternion.LookRotation(flat.normalized);
            float going = flat.magnitude / steps, rise = run.y / steps;
            for (int i = 0; i < steps; i++)
            {
                Vector3 at = foot + flat.normalized * (going * (i + 0.5f)) + Vector3.up * (rise * (i + 0.5f));
                s.Box(MarsMat.RustMetal, at, new Vector3(width - 0.08f, 0.06f, going + 0.04f), level);
            }
            // Side stringers + handrail + PlayerClip guard rails
            Vector3 side = Vector3.Cross(Vector3.up, flat.normalized);
            foreach (float sg in new[] { -1f, 1f })
            {
                Vector3 off = side * (sg * (width * 0.5f));
                s.Strut(MarsMat.DarkSteel, foot + off, head + off, 0.10f, 0.24f);
                s.Strut(MarsMat.SafetyYellow, foot + off + Vector3.up * 0.98f, head + off + Vector3.up * 0.98f, 0.05f, 0.05f);
                var rail = new GameObject("Clip_StairRail");
                rail.transform.SetParent(parent, false);
                rail.transform.SetPositionAndRotation(mid + off + Vector3.up * 0.65f, turn);
                rail.layer = LR2Layers.PlayerClip;
                rail.AddComponent<BoxCollider>().size = new Vector3(0.08f, 1.3f, len);
            }
        }

        private static void BuildAirVolumes(MarsContext c)
        {
            var home = MarsContext.Child(c.Gameplay, "AirVolumes");
            foreach (var a in MarsPlan.AirVolumes)
            {
                // Inactive & WITHOUT BoxCollider so Awake initializes _fill cleanly without blocking players or bullets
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
                av.cycleSeconds = 2.0f;
                go.SetActive(true);
            }
        }

        private static void BuildPlayerClip(MarsContext c)
        {
            var home = MarsContext.Child(c.Structures, "PlayerClip");
            void Wall(Vector3 at, Vector3 size, bool noNav)
            {
                var go = new GameObject("Clip");
                go.transform.SetParent(home, false);
                go.transform.localPosition = at;
                go.layer = LR2Layers.PlayerClip;
                go.AddComponent<BoxCollider>().size = size;
                if (noNav) go.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
            }
            float x = MarsPlan.HalfX, z = MarsPlan.HalfZ, h = MarsPlan.ClipHigh - MarsPlan.ClipLow, y = (MarsPlan.ClipHigh + MarsPlan.ClipLow) * 0.5f;
            Wall(new Vector3(-x - 0.25f, y, 0f), new Vector3(0.5f, h, z * 2f + 2f), false);
            Wall(new Vector3(x + 0.25f, y, 0f), new Vector3(0.5f, h, z * 2f + 2f), false);
            Wall(new Vector3(0f, y, -z - 0.25f), new Vector3(x * 2f + 2f, h, 0.5f), false);
            Wall(new Vector3(0f, y, z + 0.25f), new Vector3(x * 2f + 2f, h, 0.5f), false);
            Wall(new Vector3(0f, MarsPlan.ClipHigh + 0.25f, 0f), new Vector3(x * 2f + 2f, 0.5f, z * 2f + 2f), true);
        }

        private static Vector2 Corner2(int k, float w) => k switch
        {
            0 => new(-w, -w),
            1 => new(w, -w),
            2 => new(w, w),
            _ => new(-w, w),
        };
    }
}
