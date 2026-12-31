using UnityEngine.Rendering;
using LR2.Combat;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.Desert
{
    /// <summary>
    /// Desert micro-detail &amp; cover every 6–10 m: wadi sandstone boulders, adobe rubble, crates, rusted barrels,
    /// sandbag positions, physical lamp fixtures paired with HDRP lights, and distant Ring oil derricks.
    /// </summary>
    public static class DesertDressing
    {
        public static void Build(DesertContext c)
        {
            var props = DesertContext.Child(c.Props, "DesertProps");
            BuildBouldersAndRubble(c, props);
            BuildCoverProps(c, props);
            BuildLampFixtures(c, DesertContext.Child(c.Props, "Lamps"));
            BuildDistantDerricks(c);
        }

        private static void BuildBouldersAndRubble(DesertContext c, Transform home)
        {
            Vector3[] rocks =
            {
                new Vector3(-7f, 0f, -18f), new Vector3(4f, 0f, -16f), new Vector3(-5f, 0f, 18f), new Vector3(6f, 0f, 15f),
                new Vector3(-1f, 0f, -29f), new Vector3(-4f, 0f, 29f), new Vector3(-12f, 0f, -26f), new Vector3(11f, 0f, 26f),
                new Vector3(-34f, 0f, -24f), new Vector3(-38f, 0f, 22f), new Vector3(38f, 0f, -29f), new Vector3(39f, 0f, 29f),
                new Vector3(12f, 0f, -31f), new Vector3(-11f, 0f, 28f), new Vector3(-3f, 0f, -10f), new Vector3(2f, 0f, 11f),
            };
            var rng = c.Rng("desert rocks");
            for (int i = 0; i < rocks.Length; i++)
            {
                float x = rocks[i].x, z = rocks[i].z;
                float y = DesertPlan.GroundY(x, z);
                float rx = 1.3f + (float)rng.NextDouble() * 1.1f;
                float ry = 0.85f + (float)rng.NextDouble() * 0.9f;
                float rz = 1.2f + (float)rng.NextDouble() * 1.0f;
                float yaw = (float)rng.NextDouble() * 360f;
                var at = new Vector3(x, y + ry * 0.25f, z);
                c.Solid(home, "SandstoneRock_" + i, at, new Vector3(rx * 1.5f, ry * 1.3f, rz * 1.5f), Quaternion.Euler(0f, yaw, 0f), SurfaceType.Concrete, null);
                c.Draw(DesertMat.Sandstone, DesertMeshes.Boulder(rx, ry, rz, 1400 + i),
                    Matrix4x4.TRS(at - Vector3.up * (ry * 0.14f), Quaternion.Euler(0f, yaw, 0f), Vector3.one));
            }
        }

        private static void BuildCoverProps(DesertContext c, Transform home)
        {
            Vector3[] crates =
            {
                new Vector3(-24f, 0f, -19f), new Vector3(-24f, 0f, 20f), new Vector3(-10f, 0f, -5f),
                new Vector3(11f, 0f, -6f), new Vector3(19f, 0f, -26f), new Vector3(31f, 0f, 26f),
                new Vector3(23f, 0f, -14f), new Vector3(28.5f, 0f, 6f), new Vector3(15f, 0f, 22f),
            };
            var rng = c.Rng("desert crates");
            for (int i = 0; i < crates.Length; i++)
            {
                float x = crates[i].x, z = crates[i].z, gy = DesertPlan.GroundY(x, z);
                float yaw = (float)(rng.NextDouble() * 36.0 - 18.0);
                var q = Quaternion.Euler(0f, yaw, 0f);
                var sz = i % 2 == 0 ? new Vector3(1.65f, 1.15f, 1.15f) : new Vector3(1.25f, 1.15f, 1.25f);
                var at = new Vector3(x, gy + sz.y * 0.5f - 0.08f, z);
                c.Solid(home, "DesertCrate_" + i, at, sz, q, SurfaceType.Wood, null);
                c.Draw(i % 2 == 0 ? DesertMat.Timber : DesertMat.Sandbag, DesertMeshes.WornBlock(sz, 0.04f, 1500 + i), Matrix4x4.TRS(at, q, Vector3.one));
                if (i % 2 == 0)
                {
                    Vector3 bp = at + q * new Vector3(sz.x * 0.5f + 0.42f, -sz.y * 0.5f, 0f);
                    bp.y = DesertPlan.GroundY(bp.x, bp.z) - 0.06f;
                    c.Draw(DesertMat.SteelRust, DesertMeshes.Cylinder(0.30f, 0.30f, 0.90f, 10), Matrix4x4.TRS(bp, Quaternion.identity, Vector3.one));
                }
            }
        }

        private static void BuildLampFixtures(DesertContext c, Transform home)
        {
            for (int i = 0; i < DesertPlan.Lamps.Length; i++)
            {
                var lp = DesertPlan.Lamps[i];
                float gy = DesertPlan.GroundY(lp.at.x, lp.at.z);
                if (!lp.beacon && lp.at.x > 0f && lp.at.y - gy > 1.8f)
                {
                    // Industrial oil-field floodlight pole buried into sand
                    c.Draw(DesertMat.SteelDark, DesertMeshes.Cylinder(0.08f, 0.06f, lp.at.y - gy + 0.5f, 6),
                        Matrix4x4.TRS(new Vector3(lp.at.x, gy - 0.5f, lp.at.z), Quaternion.identity, Vector3.one));
                }
                else if (!lp.beacon && lp.at.x < -20f)
                {
                    // Hanging market lantern cord to cloth roof beam above
                    c.Draw(DesertMat.SteelDark, DesertMeshes.Cylinder(0.02f, 0.02f, 0.65f, 4),
                        Matrix4x4.TRS(lp.at, Quaternion.identity, Vector3.one));
                }
                c.Draw(DesertMat.SteelDark, DesertMeshes.Box(new Vector3(0.34f, 0.16f, 0.34f), lp.at), Matrix4x4.TRS(lp.at + Vector3.up * 0.06f, Quaternion.identity, Vector3.one));
                c.Draw(lp.warm ? DesertMat.LampWarm : DesertMat.LampRed, DesertMeshes.Box(new Vector3(0.24f, 0.12f, 0.24f), lp.at), Matrix4x4.TRS(lp.at - Vector3.up * 0.02f, Quaternion.identity, Vector3.one));

                var go = new GameObject(lp.beacon ? "RadioBeacon_" + i : "DesertLamp_" + i);
                go.transform.SetParent(home, false);
                go.transform.position = lp.at + Vector3.down * 0.14f;
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = lp.warm ? new Color(1f, 0.72f, 0.36f) : new Color(1f, 0.12f, 0.05f);
                l.range = lp.range;
                l.shadows = lp.shadow ? LightShadows.Soft : LightShadows.None;
                var hd = go.AddComponent<HDAdditionalLightData>();
                hd.fadeDistance = 75f;
                hd.volumetricDimmer = 0.08f;
                l.lightUnit = LightUnit.Candela;
                l.intensity = lp.candela;
                if (lp.beacon) DesertMotion.BeaconLight = l;
            }
        }

        private static void BuildDistantDerricks(DesertContext c)
        {
            Vector3[] sites = { new Vector3(95f, 0f, -60f), new Vector3(110f, 0f, 35f), new Vector3(85f, 0f, 95f), new Vector3(125f, 0f, -15f) };
            for (int i = 0; i < sites.Length; i++)
            {
                float x = sites[i].x, z = sites[i].z, gy = DesertPlan.GroundY(x, z) - 1f;
                c.Draw(DesertMat.SteelRust, DesertMeshes.Cylinder(2.6f, 0.75f, 22f, 4), Matrix4x4.TRS(new Vector3(x, gy, z), Quaternion.Euler(0f, 45f, 0f), Vector3.one));
            }
        }
    }
}
