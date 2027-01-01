using LR2.Combat;
using LR2.Core;
using UnityEngine;

namespace LR2.World.Jungle
{
    /// <summary>
    /// Builds Jungle's three signature landmarks with buried foundations, worn edges, accessible stairs/doors, and zero plain boxes:
    /// (1) Ruined Stone Temple overgrown by strangler roots, (2) Broken River Bridge, (3) Airstrip, Wrecked Cargo Plane & Control Hut.
    /// </summary>
    public static class JungleStructures
    {
        public static void Build(JungleContext c)
        {
            BuildTemple(c, JungleContext.Child(c.Structures, "Temple"));
            BuildBridge(c, JungleContext.Child(c.Structures, "Bridge"));
            BuildAirstripAndPlane(c, JungleContext.Child(c.Structures, "Airstrip"));
            BuildControlHut(c, JungleContext.Child(c.Structures, "ControlHut"));
        }

        private static void BuildTemple(JungleContext c, Transform home)
        {
            float cy = JunglePlan.TempleCourtyardY, sy = JunglePlan.TempleSanctumY;
            // Stepped inner sanctum terrace buried 0.8 m into plateau
            c.Solid(home, "Temple_Base1", new Vector3(-26.5f, (sy - 0.8f + cy) * 0.5f - 0.4f, 10f), new Vector3(13.2f, sy - cy + 0.8f, 15.6f), SurfaceType.Concrete, null);
            c.Draw(JungleMat.CarvedStone, JungleMeshes.WornBlock(new Vector3(13.6f, sy - cy + 0.6f, 16.0f), 0.14f, 301), Matrix4x4.TRS(new Vector3(-26.5f, (sy + cy) * 0.5f - 0.3f, 10f), Quaternion.identity, Vector3.one));
            c.Draw(JungleMat.MossStone, JungleMeshes.WornBlock(new Vector3(14.8f, 0.9f, 17.2f), 0.16f, 302), Matrix4x4.TRS(new Vector3(-26.5f, cy + 0.35f, 10f), Quaternion.identity, Vector3.one));

            // 3 wide stone staircases (slope < 35 deg, width >= 2.2 m)
            StoneStair(c, home, "Temple_Stair_S", new Vector3(-26.5f, cy, -2.5f), new Vector3(-26.5f, sy, 2.2f), 2.8f);
            StoneStair(c, home, "Temple_Stair_N", new Vector3(-26.5f, cy, 22.5f), new Vector3(-26.5f, sy, 17.8f), 2.8f);
            StoneStair(c, home, "Temple_Stair_E", new Vector3(-15.2f, cy, 10f), new Vector3(-19.9f, sy, 10f), 2.6f);

            // Ruined outer sanctum walls with wide recessed doors (>= 2.2 m) and windows (1.0 m sill)
            Wall(c, home, "Temple_Wall_W1", new Vector3(-32.8f, sy + 2.0f, 5.2f), new Vector3(0.55f, 4.0f, 5.2f), JungleMat.CarvedStone, 310);
            Wall(c, home, "Temple_Wall_W2", new Vector3(-32.8f, sy + 2.0f, 14.8f), new Vector3(0.55f, 4.0f, 5.2f), JungleMat.CarvedStone, 311);
            Wall(c, home, "Temple_Wall_N1", new Vector3(-30.5f, sy + 1.8f, 17.5f), new Vector3(4.5f, 3.6f, 0.55f), JungleMat.MossStone, 312);
            Wall(c, home, "Temple_Wall_N2", new Vector3(-22.5f, sy + 1.6f, 17.5f), new Vector3(4.5f, 3.2f, 0.55f), JungleMat.CarvedStone, 313);
            Wall(c, home, "Temple_Wall_S1", new Vector3(-30.5f, sy + 1.5f, 2.5f), new Vector3(4.5f, 3.0f, 0.55f), JungleMat.MossStone, 314);
            Wall(c, home, "Temple_Wall_S2", new Vector3(-22.5f, sy + 1.9f, 2.5f), new Vector3(4.5f, 3.8f, 0.55f), JungleMat.CarvedStone, 315);
            Wall(c, home, "Temple_Wall_E1", new Vector3(-20.1f, sy + 1.7f, 5.5f), new Vector3(0.55f, 3.4f, 5.4f), JungleMat.CarvedStone, 316);
            Wall(c, home, "Temple_Wall_E2", new Vector3(-20.1f, sy + 1.7f, 14.5f), new Vector3(0.55f, 3.4f, 5.4f), JungleMat.MossStone, 317);

            // Central mossy altar (crouch/lean cover)
            c.Solid(home, "Temple_Altar", new Vector3(-26.5f, sy + 0.55f, 10f), new Vector3(2.2f, 1.1f, 1.4f), SurfaceType.Concrete, null);
            c.Draw(JungleMat.CarvedStone, JungleMeshes.WornBlock(new Vector3(2.35f, 1.15f, 1.5f), 0.08f, 320), Matrix4x4.TRS(new Vector3(-26.5f, sy + 0.55f, 10f), Quaternion.identity, Vector3.one));

            // Fluted broken temple columns around courtyard perimeter (zero spawn sightlines)
            Vector3[] cols =
            {
                new Vector3(-35f, cy, 0f), new Vector3(-35f, cy, 20f), new Vector3(-16.5f, cy, -1f),
                new Vector3(-16.5f, cy, 21f), new Vector3(-22f, cy, -8f), new Vector3(-31f, cy, -8f),
                new Vector3(-22f, cy, 25f), new Vector3(-31f, cy, 25f),
            };
            for (int i = 0; i < cols.Length; i++)
            {
                float h = 2.6f + (i % 3) * 1.4f;
                Vector3 at = new Vector3(cols[i].x, cols[i].y - 0.5f, cols[i].z);
                c.Solid(home, "Temple_Col_" + i, at + Vector3.up * (h * 0.5f), new Vector3(0.95f, h, 0.95f), SurfaceType.Concrete, null);
                c.Draw(i % 2 == 0 ? JungleMat.CarvedStone : JungleMat.MossStone,
                    JungleMeshes.TaperedTube(0.55f, 0.44f, h, 10, 4, 0.04f, 400 + i, true),
                    Matrix4x4.TRS(at, Quaternion.identity, Vector3.one));
            }

            // Courtyard low broken parapet blocks (1.1 m cover)
            LowCover(c, home, "Temple_Parapet_SW", new Vector3(-33f, cy, -10.5f), new Vector3(4.2f, 1.1f, 0.6f), 12f, 330);
            LowCover(c, home, "Temple_Parapet_NW", new Vector3(-33f, cy, 26.5f), new Vector3(4.0f, 1.1f, 0.6f), -8f, 331);
            LowCover(c, home, "Temple_Parapet_SE", new Vector3(-17f, cy, -10.5f), new Vector3(3.6f, 1.1f, 0.6f), -10f, 332);

            // Gnarled strangler roots wrapping temple corners and plunging into soil
            Vector3[] rootAnchors =
            {
                new Vector3(-32.8f, sy + 3.6f, 17.5f), new Vector3(-20.1f, sy + 3.1f, 2.5f),
                new Vector3(-32.8f, sy + 3.2f, 2.5f), new Vector3(-20.1f, sy + 3.0f, 17.5f),
            };
            for (int i = 0; i < rootAnchors.Length; i++) StranglerRoot(c, home, rootAnchors[i], i);
        }

        private static void StranglerRoot(JungleContext c, Transform home, Vector3 top, int idx)
        {
            var rng = c.Rng("root_" + idx);
            Vector3 dirOut = new Vector3(top.x < -26f ? -1f : 1f, 0f, top.z < 10f ? -1f : 1f).normalized;
            Vector3 p = top;
            for (int s = 0; s < 5; s++)
            {
                float r0 = Mathf.Lerp(0.32f, 0.14f, s / 5f);
                float r1 = Mathf.Lerp(0.32f, 0.14f, (s + 1) / 5f);
                Vector3 next = p + dirOut * (0.65f + (float)rng.NextDouble() * 0.4f) + Vector3.down * 1.15f
                    + new Vector3((float)(rng.NextDouble() - 0.5) * 0.6f, 0f, (float)(rng.NextDouble() - 0.5) * 0.6f);
                if (s == 4) next.y = JunglePlan.GroundY(next.x, next.z) - 0.45f;
                Vector3 d = next - p;
                Quaternion q = Quaternion.FromToRotation(Vector3.up, d.normalized);
                c.Draw(JungleMat.RootBark, JungleMeshes.TaperedTube(r0, r1, d.magnitude, 7, 2, 0.08f, 500 + idx * 10 + s), Matrix4x4.TRS(p, q, Vector3.one));
                p = next;
            }
        }

        private static void BuildBridge(JungleContext c, Transform home)
        {
            float by = JunglePlan.BridgeY;
            // West abutment (buried deeply in bank)
            c.Solid(home, "Bridge_Abut_W", new Vector3(-11.8f, by - 1.5f, 0f), new Vector3(4.4f, 3.0f, 7.2f), SurfaceType.Concrete, null);
            c.Draw(JungleMat.BridgeConcrete, JungleMeshes.WornBlock(new Vector3(4.5f, 3.1f, 7.3f), 0.12f, 601), Matrix4x4.TRS(new Vector3(-11.8f, by - 1.5f, 0f), Quaternion.identity, Vector3.one));
            // East abutment
            c.Solid(home, "Bridge_Abut_E", new Vector3(11.4f, by - 1.5f, 0f), new Vector3(4.4f, 3.0f, 7.2f), SurfaceType.Concrete, null);
            c.Draw(JungleMat.BridgeConcrete, JungleMeshes.WornBlock(new Vector3(4.5f, 3.1f, 7.3f), 0.12f, 602), Matrix4x4.TRS(new Vector3(11.4f, by - 1.5f, 0f), Quaternion.identity, Vector3.one));

            // Approach ramps down to banks
            StoneStair(c, home, "Bridge_Ramp_W", new Vector3(-17.8f, JunglePlan.GroundY(-17.8f, 0f), 0f), new Vector3(-13.8f, by, 0f), 4.8f, true);
            StoneStair(c, home, "Bridge_Ramp_E", new Vector3(17.2f, JunglePlan.GroundY(17.2f, 0f), 0f), new Vector3(13.4f, by, 0f), 4.8f, true);

            // Intact west deck + snapped tilted centre slab acting as playable ramp down into river
            c.Solid(home, "Bridge_Deck_W", new Vector3(-7.0f, by - 0.25f, 0f), new Vector3(5.8f, 0.5f, 5.6f), SurfaceType.Concrete, JungleMat.BridgeConcrete);
            c.Solid(home, "Bridge_Deck_E", new Vector3(7.4f, by - 0.25f, 0f), new Vector3(4.8f, 0.5f, 5.6f), SurfaceType.Concrete, JungleMat.BridgeConcrete);
            var tilt = Quaternion.Euler(0f, 0f, -20.5f);
            c.Solid(home, "Bridge_Deck_Fallen", new Vector3(-0.6f, 0.78f, 0f), new Vector3(8.5f, 0.45f, 4.6f), tilt, SurfaceType.Concrete, JungleMat.BridgeConcrete);

            // Exposed bent steel I-beams protruding from snapped edges
            for (int i = -1; i <= 1; i++)
            {
                c.Draw(JungleMat.TinRust, JungleMeshes.Box(new Vector3(3.2f, 0.22f, 0.16f), new Vector3(-3.6f, by - 0.45f, i * 1.6f)),
                    Matrix4x4.TRS(new Vector3(-3.6f, by - 0.45f, i * 1.6f), Quaternion.Euler(0f, i * 4f, -12f), Vector3.one));
                c.Draw(JungleMat.TinRust, JungleMeshes.Box(new Vector3(2.8f, 0.22f, 0.16f), new Vector3(4.3f, by - 0.42f, i * 1.6f)),
                    Matrix4x4.TRS(new Vector3(4.3f, by - 0.42f, i * 1.6f), Quaternion.Euler(0f, -i * 5f, 9f), Vector3.one));
            }

            // Broken parapets (1.1 m crouch cover)
            LowCover(c, home, "Bridge_Parapet_WS", new Vector3(-7.4f, by, -2.5f), new Vector3(4.8f, 1.1f, 0.45f), 0f, 610);
            LowCover(c, home, "Bridge_Parapet_WN", new Vector3(-6.8f, by, 2.5f), new Vector3(3.6f, 1.1f, 0.45f), 0f, 611);
            LowCover(c, home, "Bridge_Parapet_ES", new Vector3(7.4f, by, -2.5f), new Vector3(4.2f, 1.1f, 0.45f), 0f, 612);
            LowCover(c, home, "Bridge_Parapet_EN", new Vector3(7.8f, by, 2.5f), new Vector3(3.2f, 1.1f, 0.45f), 0f, 613);
        }

        private static void BuildAirstripAndPlane(JungleContext c, Transform home)
        {
            float y = JunglePlan.AirstripY;
            // Cracked concrete airstrip slab running N-S (one deliberate ~72 m sightline)
            c.Draw(JungleMat.AirstripConcrete, JungleMeshes.Box(new Vector3(13.5f, 0.18f, 68f), new Vector3(26.5f, y - 0.05f, -1f)),
                Matrix4x4.TRS(new Vector3(26.5f, y - 0.05f, -1f), Quaternion.identity, Vector3.one));
            // Faded runway centre stripes
            for (int z = -30; z <= 28; z += 8)
                c.Draw(JungleMat.BridgeConcrete, JungleMeshes.Box(new Vector3(0.45f, 0.03f, 3.6f), new Vector3(26.5f, y + 0.045f, z)),
                    Matrix4x4.TRS(new Vector3(26.5f, y + 0.045f, z), Quaternion.identity, Vector3.one));

            // Wrecked twin-prop cargo plane canted across mid-runway (walk-through fuselage!)
            var plane = JungleContext.Child(home, "WreckedPlane");
            plane.position = new Vector3(24.0f, y + 0.15f, 2.0f);
            plane.rotation = Quaternion.Euler(4f, -24f, 6f);
            // Floor + ribs + arched walls (open front cargo ramp + side escape hatch)
            c.Solid(plane, "Plane_Floor", plane.TransformPoint(new Vector3(0f, 0.52f, 0f)), new Vector3(3.2f, 0.25f, 11.4f), plane.rotation, SurfaceType.Metal, JungleMat.MetalDark);
            c.Solid(plane, "Plane_Ramp", plane.TransformPoint(new Vector3(0f, 0.12f, -7.0f)), new Vector3(2.8f, 0.20f, 3.2f), plane.rotation * Quaternion.Euler(14f, 0f, 0f), SurfaceType.Metal, JungleMat.TinRust);
            c.Solid(plane, "Plane_Wall_L", plane.TransformPoint(new Vector3(-1.55f, 1.85f, 0.4f)), new Vector3(0.24f, 2.5f, 10.6f), plane.rotation, SurfaceType.Metal, JungleMat.PlaneAlloy);
            c.Solid(plane, "Plane_Wall_R1", plane.TransformPoint(new Vector3(1.55f, 1.85f, -3.1f)), new Vector3(0.24f, 2.5f, 3.8f), plane.rotation, SurfaceType.Metal, JungleMat.PlaneAlloy);
            c.Solid(plane, "Plane_Wall_R2", plane.TransformPoint(new Vector3(1.55f, 1.85f, 3.3f)), new Vector3(0.24f, 2.5f, 4.2f), plane.rotation, SurfaceType.Metal, JungleMat.PlaneAlloy);
            c.Solid(plane, "Plane_Roof", plane.TransformPoint(new Vector3(0f, 3.15f, 0.6f)), new Vector3(3.3f, 0.26f, 10.0f), plane.rotation, SurfaceType.Metal, JungleMat.PlaneAlloy);
            // High gull wing + tail fin (visual overhead silhouette)
            c.Draw(JungleMat.PlaneAlloy, JungleMeshes.Box(new Vector3(16.5f, 0.35f, 2.8f), Vector3.zero),
                Matrix4x4.TRS(plane.TransformPoint(new Vector3(0.4f, 3.38f, 1.2f)), plane.rotation * Quaternion.Euler(0f, 0f, -5f), Vector3.one));
            c.Draw(JungleMat.PlaneBurnt, JungleMeshes.Box(new Vector3(0.32f, 3.6f, 2.5f), Vector3.zero),
                Matrix4x4.TRS(plane.TransformPoint(new Vector3(-0.2f, 4.4f, 5.2f)), plane.rotation * Quaternion.Euler(14f, 0f, 0f), Vector3.one));
            // Detached burning engine nacelle with bent prop blades
            Vector3 eng = new Vector3(33.2f, y + 0.45f, -10.0f);
            c.Solid(home, "Plane_Engine", eng, new Vector3(1.8f, 1.2f, 2.6f), Quaternion.Euler(0f, 32f, 8f), SurfaceType.Metal, JungleMat.PlaneBurnt);
            for (int b = 0; b < 3; b++)
                c.Draw(JungleMat.MetalDark, JungleMeshes.Box(new Vector3(0.14f, 1.45f, 0.08f), eng),
                    Matrix4x4.TRS(eng + new Vector3(-0.6f, 0.35f, -1.25f), Quaternion.Euler(0f, 32f, b * 120f + 18f), Vector3.one));
        }

        private static void BuildControlHut(JungleContext c, Transform home)
        {
            float y = 0.45f, top = JunglePlan.CommsDeckY;
            c.Solid(home, "Hut_Slab", new Vector3(39.5f, y - 0.3f, -16f), new Vector3(7.6f, 0.8f, 11.4f), SurfaceType.Concrete, JungleMat.BridgeConcrete);
            // Open walls with two doorways (>= 1.8 m)
            c.Solid(home, "Hut_Wall_E", new Vector3(43.0f, y + 1.35f, -16f), new Vector3(0.4f, 2.7f, 10.6f), SurfaceType.Wood, JungleMat.TinRust);
            c.Solid(home, "Hut_Wall_W1", new Vector3(36.0f, y + 1.35f, -19.2f), new Vector3(0.4f, 2.7f, 3.8f), SurfaceType.Wood, JungleMat.TinRust);
            c.Solid(home, "Hut_Wall_W2", new Vector3(36.0f, y + 1.35f, -12.6f), new Vector3(0.4f, 2.7f, 3.6f), SurfaceType.Wood, JungleMat.TinRust);
            c.Solid(home, "Hut_Wall_N", new Vector3(39.5f, y + 1.35f, -10.8f), new Vector3(6.8f, 2.7f, 0.4f), SurfaceType.Wood, JungleMat.TinRust);
            // Walkable upper comms deck with railing
            c.Solid(home, "Hut_Deck", new Vector3(39.5f, top, -16f), new Vector3(7.8f, 0.28f, 11.4f), SurfaceType.Metal, JungleMat.Wood);
            LowCover(c, home, "Hut_Rail_W", new Vector3(35.8f, top, -16.8f), new Vector3(0.28f, 1.05f, 7.6f), 0f, 701);
            StoneStair(c, home, "Hut_Stair", new Vector3(39.5f, y, -25.8f), new Vector3(39.5f, top, -21.7f), 1.8f, true);
            // Small comms antenna mast for red beacon
            c.Draw(JungleMat.MetalDark, JungleMeshes.TaperedTube(0.14f, 0.06f, 5.8f, 6, 1, 0f, 710), Matrix4x4.TRS(new Vector3(40.2f, top, -16f), Quaternion.identity, Vector3.one));
        }

        private static void Wall(JungleContext c, Transform home, string name, Vector3 at, Vector3 size, JungleMat mat, int seed)
        {
            c.Solid(home, name, at, size, SurfaceType.Concrete, null);
            c.Draw(mat, JungleMeshes.WornBlock(size, 0.09f, seed), Matrix4x4.TRS(at, Quaternion.identity, Vector3.one));
        }

        private static void LowCover(JungleContext c, Transform home, string name, Vector3 baseAt, Vector3 size, float yaw, int seed)
        {
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 at = baseAt + Vector3.up * (size.y * 0.5f - 0.1f);
            c.Solid(home, name, at, size + Vector3.up * 0.2f, q, SurfaceType.Concrete, null);
            c.Draw(JungleMat.MossStone, JungleMeshes.WornBlock(size + Vector3.up * 0.2f, 0.08f, seed), Matrix4x4.TRS(at, q, Vector3.one));
        }

        private static void StoneStair(JungleContext c, Transform home, string name, Vector3 foot, Vector3 head, float width, bool metal = false)
        {
            Vector3 run = head - foot, flat = new Vector3(run.x, 0f, run.z);
            float len = run.magnitude;
            var turn = Quaternion.LookRotation(run.normalized, Vector3.Cross(run, Vector3.Cross(Vector3.up, run)).normalized);
            Vector3 mid = (foot + head) * 0.5f - turn * Vector3.up * 0.16f;
            c.Solid(home, name, mid, new Vector3(width, 0.32f, len), turn, metal ? SurfaceType.Metal : SurfaceType.Concrete, null);
            int n = Mathf.Max(4, Mathf.RoundToInt(Mathf.Abs(run.y) / 0.20f));
            float going = flat.magnitude / n, rise = run.y / n;
            var level = Quaternion.LookRotation(flat.normalized);
            var step = JungleMeshes.Box(new Vector3(width, Mathf.Abs(rise) + 0.06f, going + 0.04f), foot);
            for (int i = 0; i < n; i++)
                c.Draw(metal ? JungleMat.TinRust : JungleMat.CarvedStone, step,
                    Matrix4x4.TRS(foot + flat.normalized * (going * (i + 0.5f)) + Vector3.up * (rise * (i + 0.5f) - 0.04f), level, Vector3.one));
        }
    }
}
