using System.Collections.Generic;
using LR2.Combat;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.Jungle
{
    /// <summary>
    /// Cover every 6–10 m, fallen mossy logs, river boulders, cargo crates, sandbag arcs, rusted drums, physical lamp fixtures
    /// paired with real HDRP lights (within budget), and the wrecked plane engine fire/smoke.
    /// </summary>
    public static class JungleDressing
    {
        public static void Build(JungleContext c)
        {
            var props = JungleContext.Child(c.Props, "JungleProps");
            BuildBouldersAndLogs(c, props);
            // the crates, sandbags and drums are JungleRuin's (JungleRuinCamps.cs, JungleRuinStrip.cs)
            BuildLampFixtures(c, JungleContext.Child(c.Props, "Lamps"));
            BuildEngineFire(c, JungleContext.Child(c.Props, "PlaneFire"));
        }

        private static void BuildBouldersAndLogs(JungleContext c, Transform home)
        {
            // Sunk mossy river boulders along banks & spawn blockers (0 spawn-to-spawn LOS)
            Vector3[] rocks =
            {
                new Vector3(-8.5f, 0f, -15f), new Vector3(6.2f, 0f, -18f), new Vector3(-7.4f, 0f, 14f), new Vector3(7.0f, 0f, 16f),
                new Vector3(-16.5f, 0f, -24f), new Vector3(-25f, 0f, -22f), new Vector3(13f, 0f, 24f), new Vector3(22f, 0f, 24f),
                new Vector3(-3f, 0f, -28f), new Vector3(2f, 0f, 25f), new Vector3(-30f, 0f, -20f), new Vector3(14f, 0f, -25f),
                new Vector3(-13f, 0f, 27f), new Vector3(33f, 0f, 24f), new Vector3(33f, 0f, -27f), new Vector3(-35f, 0f, 26f),
                new Vector3(0.5f, 0f, -12f), new Vector3(-2.5f, 0f, 11f),
            };
            var rng = c.Rng("boulders");
            for (int i = 0; i < rocks.Length; i++)
            {
                float x = rocks[i].x, z = rocks[i].z;
                float y = JunglePlan.GroundY(x, z);
                float rx = 1.25f + (float)rng.NextDouble() * 1.15f;
                float ry = 0.85f + (float)rng.NextDouble() * 0.95f;
                float rz = 1.15f + (float)rng.NextDouble() * 1.05f;
                float yaw = (float)rng.NextDouble() * 360f;
                var at = new Vector3(x, y + ry * 0.25f, z);
                c.Solid(home, "Boulder_" + i, at, new Vector3(rx * 1.6f, ry * 1.35f, rz * 1.6f), Quaternion.Euler(0f, yaw, 0f), SurfaceType.Concrete, null);
                c.Draw(i % 2 == 0 ? JungleMat.MossStone : JungleMat.CrackedStone,
                    JungleMeshes.Boulder(rx, ry, rz, 800 + i),
                    Matrix4x4.TRS(at - Vector3.up * (ry * 0.12f), Quaternion.Euler(0f, yaw, 0f), Vector3.one));
            }

            // Two fallen mossy logs crossing low banks (low crouch cover)
            Log(c, home, "FallenLog_S", new Vector3(-9.5f, 0f, -25f), new Vector3(-3.2f, 0f, -23.5f), 0.48f, 881);
            Log(c, home, "FallenLog_N", new Vector3(3.5f, 0f, 22.5f), new Vector3(10.0f, 0f, 24.0f), 0.50f, 882);
        }

        private static void Log(JungleContext c, Transform home, string name, Vector3 a, Vector3 b, float rad, int seed)
        {
            a.y = JunglePlan.GroundY(a.x, a.z) + rad * 0.45f;
            b.y = JunglePlan.GroundY(b.x, b.z) + rad * 0.45f;
            Vector3 d = b - a;
            var q = Quaternion.FromToRotation(Vector3.up, d.normalized);
            c.Solid(home, name, (a + b) * 0.5f, new Vector3(rad * 1.6f, d.magnitude, rad * 1.6f), q, SurfaceType.Wood, null);
            c.Draw(JungleMat.Bark, JungleMeshes.TaperedTube(rad, rad * 0.86f, d.magnitude, 9, 4, 0.05f, seed), Matrix4x4.TRS(a, q, Vector3.one));
        }

        private static void BuildCoverProps(JungleContext c, Transform home)
        {
            // Sandbag arcs at bridgeheads, temple approaches & airstrip
            SandbagArc(c, home, new Vector3(-13.5f, JunglePlan.BridgeY, -1.8f), 90f, 0);
            SandbagArc(c, home, new Vector3(13.2f, JunglePlan.BridgeY, 1.8f), -90f, 1);
            SandbagArc(c, home, new Vector3(26.5f, JunglePlan.AirstripY, -14.5f), 0f, 2);
            SandbagArc(c, home, new Vector3(26.5f, JunglePlan.AirstripY, 18.5f), 180f, 3);
            SandbagArc(c, home, new Vector3(-21f, JunglePlan.GroundY(-21f, -26f), -26f), 15f, 4);
            SandbagArc(c, home, new Vector3(16f, JunglePlan.GroundY(16f, 26f), 26f), 195f, 5);

            // Supply crates & fuel drums on runway and camp edges (every 6-10 m)
            Vector3[] crates =
            {
                new Vector3(21.5f, 0f, -22f), new Vector3(31.5f, 0f, -20f), new Vector3(31.8f, 0f, -4f),
                new Vector3(21.2f, 0f, 12f), new Vector3(31.0f, 0f, 14f), new Vector3(29.5f, 0f, -29f),
                new Vector3(19.5f, 0f, -29f), new Vector3(-24.5f, 0f, -29.5f), new Vector3(19.5f, 0f, 29f),
                new Vector3(-17.5f, 0f, 29f), new Vector3(36.5f, 0f, -25.5f),
            };
            var rng = c.Rng("crates");
            for (int i = 0; i < crates.Length; i++)
            {
                float x = crates[i].x, z = crates[i].z;
                float y = JunglePlan.GroundY(x, z);
                float yaw = (float)(rng.NextDouble() * 30.0 - 15.0);
                var q = Quaternion.Euler(0f, yaw, 0f);
                var sz = i % 3 == 0 ? new Vector3(1.8f, 1.35f, 1.2f) : new Vector3(1.35f, 1.15f, 1.15f);
                var at = new Vector3(x, y + sz.y * 0.5f - 0.08f, z);
                c.Solid(home, "Crate_" + i, at, sz, q, SurfaceType.Wood, null);
                c.Draw(i % 2 == 0 ? JungleMat.Wood : JungleMat.TinRust, JungleMeshes.WornBlock(sz, 0.04f, 950 + i), Matrix4x4.TRS(at, q, Vector3.one));

                // Paired rusted fuel drum beside every second crate
                if (i % 2 == 0)
                {
                    Vector3 dPos = at + q * new Vector3(sz.x * 0.5f + 0.45f, -sz.y * 0.5f, 0.1f);
                    dPos.y = JunglePlan.GroundY(dPos.x, dPos.z) - 0.06f;
                    c.Draw(JungleMat.TinRust, JungleMeshes.TaperedTube(0.30f, 0.30f, 0.90f, 10, 1, 0f, 1000 + i), Matrix4x4.TRS(dPos, Quaternion.identity, Vector3.one));
                }
            }

            // Fuel scorch decal under detached burning engine nacelle
            var lib = LR2FxLibrary.Instance;
            if (lib != null && lib.fuelScorch != null)
            {
                var go = new GameObject("EngineScorch");
                go.transform.SetParent(home, false);
                go.transform.SetPositionAndRotation(new Vector3(33.2f, JunglePlan.AirstripY + 0.25f, -10f), Quaternion.Euler(90f, 22f, 0f));
                var dp = go.AddComponent<DecalProjector>();
                dp.material = lib.fuelScorch;
                dp.size = new Vector3(6.5f, 6.5f, 0.8f);
            }
        }

        private static void SandbagArc(JungleContext c, Transform home, Vector3 centre, float yaw, int id)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 at = centre + Vector3.up * 0.48f;
            c.Solid(home, "Sandbags_" + id, at, new Vector3(3.2f, 1.05f, 0.72f), q, SurfaceType.Fabric, null);
            var bag = JungleMeshes.WornBlock(new Vector3(0.68f, 0.24f, 0.42f), 0.06f, 1100 + id);
            for (int row = 0; row < 4; row++)
                for (int col = -2; col <= 2; col++)
                {
                    float xOff = col * 0.58f + (row % 2) * 0.24f;
                    if (Mathf.Abs(xOff) > 1.45f) continue;
                    Vector3 p = centre + q * new Vector3(xOff, 0.08f + row * 0.23f, 0f);
                    c.Draw(JungleMat.Sandbag, bag, Matrix4x4.TRS(p, q * Quaternion.Euler(0f, (row - col) * 4f, 0f), Vector3.one));
                }
        }

        private static void BuildLampFixtures(JungleContext c, Transform home)
        {
            for (int i = 0; i < JunglePlan.Lamps.Length; i++)
            {
                var lp = JunglePlan.Lamps[i];
                float gy = JunglePlan.GroundY(lp.at.x, lp.at.z);
                if (!lp.beacon && lp.at.y - gy > 1.8f)
                {
                    // Physical pole / lamp stand down into the ground
                    float poleH = lp.at.y - gy + 0.5f;
                    c.Draw(JungleMat.MetalDark, JungleMeshes.TaperedTube(0.08f, 0.055f, poleH, 6, 1, 0f, 1200 + i),
                        Matrix4x4.TRS(new Vector3(lp.at.x, gy - 0.5f, lp.at.z), Quaternion.identity, Vector3.one));
                }
                else if (!lp.beacon)
                {
                    // Temple stone brazier pedestal
                    c.Draw(JungleMat.CarvedStone, JungleMeshes.WornBlock(new Vector3(0.65f, 1.1f, 0.65f), 0.04f, 1220 + i),
                        Matrix4x4.TRS(lp.at - Vector3.up * 0.6f, Quaternion.identity, Vector3.one));
                }
                // Cage housing + glowing lens
                c.Draw(JungleMat.MetalDark, JungleMeshes.Box(new Vector3(0.32f, 0.16f, 0.32f), lp.at),
                    Matrix4x4.TRS(lp.at + Vector3.up * 0.08f, Quaternion.identity, Vector3.one));
                c.Draw(lp.warm ? JungleMat.LampWarm : JungleMat.LampRed, JungleMeshes.Box(new Vector3(0.22f, 0.10f, 0.22f), lp.at),
                    Matrix4x4.TRS(lp.at - Vector3.up * 0.02f, Quaternion.identity, Vector3.one));

                var go = new GameObject(lp.beacon ? "BeaconLight_" + i : "JungleLamp_" + i);
                go.transform.SetParent(home, false);
                go.transform.position = lp.at + Vector3.down * 0.14f;
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = lp.warm ? new Color(1f, 0.72f, 0.38f) : new Color(1f, 0.12f, 0.06f);
                l.range = lp.range;
                l.shadows = lp.shadow ? LightShadows.Soft : LightShadows.None;
                var hd = go.AddComponent<HDAdditionalLightData>();
                hd.fadeDistance = 65f;
                hd.volumetricDimmer = 0.08f;
                l.lightUnit = LightUnit.Candela;
                l.intensity = lp.candela;
            }
        }

        private static void BuildEngineFire(JungleContext c, Transform home)
        {
            var host = home.gameObject.AddComponent<JungleEngineFire>();
            host.at = new Vector3(33.2f, JunglePlan.AirstripY + 0.5f, -10.0f);
        }
    }
}
