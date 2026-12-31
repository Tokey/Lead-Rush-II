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
            BuildLampFixtures(c, DesertContext.Child(c.Props, "Lamps"));
            BuildDistantDerricks(c);
            // last: it asks the physics scene what already stands
            DesertLife.Build(c);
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
