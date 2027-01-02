using System;
using System.Collections.Generic;
using System.IO;
using LR2.Weapons.Special;
using UnityEngine;
using G = LR2.Weapons.Special.LR2SpecialGunGeo;
using Object = UnityEngine.Object;

namespace LR2.Weapons.Roster
{
    /// <summary>
    /// The models of the roster guns, each drawn in its donor's frame (+X right, +Y up, +Z muzzle, metres) so that the donor's hands
    /// meet its grips and the donor's sights sit on its rail. The bolt rifle is the pack's unused sniper mesh, read from a file
    /// that Tools/bake_gun_meshes.py writes; without the file a plainer chassis rifle is drawn.
    /// </summary>
    public static class LR2RosterMeshes
    {
        public sealed class Piece
        {
            public Mesh mesh;
            public Material[] materials;
        }

        public sealed class Model
        {
            public Piece body, irons, magazine, moving;
            /// <summary>The revolver's case heads (turn and swing with the cylinder), the machine gun's feed cover and the belt on its tray.</summary>
            public Piece rounds, cover, belt;
            public Vector3 movingPivot, muzzle, sight, port;
            public float travel = 0.05f;
            /// <summary>The donor's reload clip runs at this share of its usual speed.</summary>
            public float reloadPace = 1f;
            /// <summary>The donor's sights to choose from are raised by this (metres) onto a higher rail.</summary>
            public float sightLift;
        }

        private static readonly Dictionary<int, Model> s_models = new Dictionary<int, Model>(6);
        private static readonly Dictionary<int, Sprite> s_icons = new Dictionary<int, Sprite>(6);
        private static readonly List<Object> s_made = new List<Object>(64);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            foreach (var o in s_made) if (o != null) Object.Destroy(o);
            s_made.Clear();
            s_models.Clear();
            s_icons.Clear();
        }

        public static Model Get(RosterGun gun)
        {
            if (s_models.TryGetValue((int)gun, out var m) && m != null && m.body.mesh != null && m.body.materials[0] != null) return m;
            switch (gun)
            {
                case RosterGun.Smg: m = Smg(); break;
                case RosterGun.Shotgun: m = Shotgun(); break;
                case RosterGun.BoltRifle: m = BoltRifleFromPack() ?? BoltRifle(); break;
                case RosterGun.Lmg: m = Lmg(); break;
                case RosterGun.Revolver: m = Revolver(); break;
                default: m = BattleRifle(); break;
            }
            s_models[(int)gun] = m;
            return m;
        }

        // ------------------------------------------------------------------ helpers
        private static Piece Done(G g, string name)
        {
            var mesh = g.ToMesh(name, out int[] used);
            s_made.Add(mesh);
            return new Piece { mesh = mesh, materials = g.ResolveMaterials(used) };
        }

        private static void Box(G g, float z0, float z1, float y0, float y1, float width, int mat, float bevel = 0.003f, float x = 0f) =>
            g.AddBeveledBox("p", new Vector3(x, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), new Vector3(width, y1 - y0, z1 - z0), bevel, mat);

        /// <summary>A side outline given as (z, y) pairs, as wide as <paramref name="width"/>.</summary>
        private static void Side(G g, float width, int mat, float chamfer, params float[] zy)
        {
            var o = new Vector2[zy.Length / 2];
            for (int i = 0; i < o.Length; i++) o[i] = new Vector2(zy[i * 2], zy[i * 2 + 1]);
            g.AddBeveledProfile("p", o, 0, -width * 0.5f, width * 0.5f, chamfer, mat);
        }

        private static void Rod(G g, float y, float z0, float z1, float radius, int mat, float x = 0f, int sides = 16) =>
            g.AddCylinder("p", new Vector3(x, y, z0), new Vector3(x, y, z1), radius, radius, sides, radius * 0.15f, mat);

        private static void Tube(G g, float y, float z0, float z1, float outer, float inner, int mat, float x = 0f) =>
            g.AddTube("p", new Vector3(x, y, z0), new Vector3(x, y, z1), outer, inner, 16, mat);

        private static void Pin(G g, float z, float y, float halfWidth, int mat = G.MatAlloy, float radius = 0.0042f)
        {
            g.AddHexBolt("p", new Vector3(halfWidth, y, z), Vector3.right, radius, 0.0022f, mat);
            g.AddHexBolt("p", new Vector3(-halfWidth, y, z), Vector3.left, radius, 0.0022f, mat);
        }

        /// <summary>Guard and blade of a trigger whose top is at (z, y).</summary>
        private static void Trigger(G g, float z, float y, int mat)
        {
            g.AddTrigger("p", new Vector3(0f, y, z), 0.022f, 0.007f, G.MatAlloy);
            Box(g, z - 0.035f, z + 0.033f, y - 0.034f, y - 0.029f, 0.013f, mat, 0.0015f);
            Box(g, z + 0.028f, z + 0.035f, y - 0.031f, y + 0.004f, 0.013f, mat, 0.0015f);
        }

        /// <summary>A front post and a rear notch whose tops are at <paramref name="y"/>.</summary>
        private static Piece Irons(float y, float zRear, float zFront, float rail, float frontBase)
        {
            var g = new G();
            Box(g, zRear - 0.006f, zRear + 0.006f, rail - 0.002f, y - 0.006f, 0.020f, G.MatGunmetal, 0.0012f);
            Box(g, zRear - 0.002f, zRear + 0.002f, y - 0.007f, y + 0.004f, 0.0045f, G.MatGunmetal, 0.0008f, -0.0048f);
            Box(g, zRear - 0.002f, zRear + 0.002f, y - 0.007f, y + 0.004f, 0.0045f, G.MatGunmetal, 0.0008f, 0.0048f);
            Box(g, zFront - 0.009f, zFront + 0.009f, frontBase - 0.002f, frontBase + 0.008f, 0.018f, G.MatGunmetal, 0.0012f);
            Box(g, zFront - 0.0016f, zFront + 0.0016f, frontBase + 0.006f, y, 0.0024f, G.MatGunmetal, 0.0003f);
            Box(g, zFront - 0.004f, zFront + 0.004f, frontBase + 0.006f, y + 0.002f, 0.0025f, G.MatGunmetal, 0.0005f, -0.0085f);
            Box(g, zFront - 0.004f, zFront + 0.004f, frontBase + 0.006f, y + 0.002f, 0.0025f, G.MatGunmetal, 0.0005f, 0.0085f);
            return Done(g, "Irons");
        }

        /// <summary>The shotgun's sights: a thin ring between two guard ears at the rear, a brass bead on a post at the front.</summary>
        private static Piece GhostRing(float y, float zRear, float zFront, float rail, float frontBase)
        {
            var g = new G();
            Box(g, zRear - 0.009f, zRear + 0.009f, rail - 0.002f, y - 0.0105f, 0.022f, G.MatGunmetal, 0.0012f);
            g.AddTube("p", new Vector3(0f, y, zRear - 0.0028f), new Vector3(0f, y, zRear + 0.0028f), 0.0082f, 0.0063f, 28, G.MatGunmetal);
            Box(g, zRear - 0.006f, zRear + 0.006f, y - 0.012f, y + 0.005f, 0.0030f, G.MatGunmetal, 0.0006f, -0.0118f);
            Box(g, zRear - 0.006f, zRear + 0.006f, y - 0.012f, y + 0.005f, 0.0030f, G.MatGunmetal, 0.0006f, 0.0118f);
            Box(g, zFront - 0.007f, zFront + 0.007f, frontBase - 0.002f, frontBase + 0.008f, 0.016f, G.MatGunmetal, 0.0012f);
            Box(g, zFront - 0.0014f, zFront + 0.0014f, frontBase + 0.006f, y - 0.0018f, 0.0030f, G.MatGunmetal, 0.0003f);
            Rod(g, y, zFront - 0.0022f, zFront + 0.0022f, 0.0024f, G.MatBrass, 0f, 12);
            return Done(g, "GhostRing");
        }

        // ------------------------------------------------------------------ PIKE PDW-9 (MK18 frame)
        private static Model Smg()
        {
            var g = new G();
            Side(g, 0.040f, G.MatGunmetal, 0.004f, -0.138f, -0.006f, 0.118f, -0.006f, 0.118f, 0.026f, 0.100f, 0.034f, -0.128f, 0.034f, -0.138f, 0.022f);
            Side(g, 0.037f, G.MatPolymer, 0.003f, -0.135f, -0.040f, 0.050f, -0.040f, 0.082f, -0.012f, 0.082f, -0.004f, -0.135f, -0.004f);
            Side(g, 0.030f, G.MatPolymer, 0.005f, -0.104f, -0.036f, -0.058f, -0.036f, -0.070f, -0.056f, -0.098f, -0.131f, -0.146f, -0.128f, -0.128f, -0.084f);
            Trigger(g, -0.046f, -0.040f, G.MatPolymer);
            Box(g, -0.010f, 0.050f, -0.058f, -0.036f, 0.036f, G.MatPolymer, 0.003f);      // magazine well
            // the foregrip shroud, eight-sided, with slots cut dark into it
            Side(g, 0.038f, G.MatPolymer, 0.006f, 0.118f, -0.020f, 0.226f, -0.020f, 0.246f, -0.004f, 0.246f, 0.026f, 0.232f, 0.034f, 0.118f, 0.034f);
            for (int i = 0; i < 4; i++) Box(g, 0.136f + i * 0.026f, 0.152f + i * 0.026f, 0.002f, 0.016f, 0.040f, G.MatRubber, 0.002f);
            Box(g, 0.228f, 0.238f, -0.030f, -0.018f, 0.030f, G.MatPolymer, 0.002f);       // hand stop
            Rod(g, 0.010f, 0.245f, 0.292f, 0.0085f, G.MatGunmetal);
            Tube(g, 0.010f, 0.268f, 0.305f, 0.0140f, 0.0060f, G.MatGunmetal);
            for (int i = 0; i < 3; i++) Box(g, 0.274f + i * 0.009f, 0.277f + i * 0.009f, 0.004f, 0.016f, 0.0292f, G.MatRubber, 0.0004f);
            g.AddPicatinnyRail("p", -0.125f, 0.105f, 0.041f, G.MatGunmetal);
            // collapsing stock on two steel rods
            Rod(g, 0.016f, -0.292f, -0.130f, 0.0055f, G.MatAlloy, -0.013f, 10);
            Rod(g, 0.016f, -0.292f, -0.130f, 0.0055f, G.MatAlloy, 0.013f, 10);
            Box(g, -0.150f, -0.134f, -0.012f, 0.032f, 0.044f, G.MatGunmetal, 0.004f);
            Side(g, 0.038f, G.MatPolymer, 0.004f, -0.308f, -0.078f, -0.290f, -0.078f, -0.272f, -0.002f, -0.272f, 0.028f, -0.308f, 0.028f);
            Box(g, -0.318f, -0.307f, -0.084f, 0.030f, 0.040f, G.MatRubber, 0.003f);
            // ejection port, selector, magazine catch, pins
            Box(g, -0.020f, 0.040f, 0.004f, 0.022f, 0.0014f, G.MatRubber, 0.0003f, 0.0203f);
            Box(g, -0.088f, -0.066f, -0.020f, -0.014f, 0.045f, G.MatAlloy, 0.0012f);
            Box(g, -0.012f, 0.000f, -0.030f, -0.020f, 0.043f, G.MatAlloy, 0.0012f);
            Pin(g, -0.122f, -0.016f, 0.0185f);
            Pin(g, 0.066f, -0.016f, 0.0185f);
            Pin(g, 0.106f, 0.010f, 0.020f);

            var mag = new G();
            Side(mag, 0.026f, G.MatGunmetal, 0.003f, -0.002f, -0.186f, 0.038f, -0.186f, 0.042f, -0.040f, -0.002f, -0.040f);
            for (int i = 0; i < 2; i++) Box(mag, 0.008f + i * 0.016f, 0.014f + i * 0.016f, -0.176f, -0.070f, 0.0285f, G.MatGunmetal, 0.001f);
            Box(mag, -0.006f, 0.044f, -0.200f, -0.184f, 0.033f, G.MatPolymer, 0.003f);

            var bolt = new G();
            Box(bolt, 0.050f, 0.066f, 0.014f, 0.026f, 0.014f, G.MatAlloy, 0.002f, -0.026f);
            Box(bolt, 0.054f, 0.062f, 0.011f, 0.029f, 0.007f, G.MatAlloy, 0.0015f, -0.035f);

            return new Model
            {
                body = Done(g, "PikeBody"), magazine = Done(mag, "PikeMag"), moving = Done(bolt, "PikeCharge"),
                irons = Irons(0.0718f, -0.097f, 0.210f, 0.040f, 0.034f),
                muzzle = new Vector3(0f, 0.010f, 0.307f), sight = new Vector3(0f, 0.0718f, -0.218f), port = new Vector3(0.022f, 0.013f, 0.012f),
                travel = 0.045f, reloadPace = 1.2f,
            };
        }

        // ------------------------------------------------------------------ GRAVEL 12 (AK-12 frame)
        private static Model Shotgun()
        {
            var g = new G();
            Side(g, 0.044f, G.MatGunmetal, 0.005f, -0.205f, -0.034f, 0.076f, -0.034f, 0.076f, 0.034f, -0.150f, 0.034f, -0.205f, 0.012f);
            // wooden stock with a steel plate and a rubber pad
            Side(g, 0.038f, G.MatWood, 0.008f, -0.200f, -0.032f, -0.200f, 0.012f, -0.262f, 0.004f, -0.375f, -0.004f, -0.380f, -0.116f, -0.350f, -0.118f, -0.262f, -0.062f, -0.215f, -0.042f);
            Box(g, -0.394f, -0.378f, -0.120f, 0.000f, 0.040f, G.MatRubber, 0.005f);
            Side(g, 0.032f, G.MatWood, 0.006f, -0.166f, -0.030f, -0.118f, -0.030f, -0.130f, -0.058f, -0.150f, -0.142f, -0.198f, -0.136f, -0.178f, -0.070f);
            Trigger(g, -0.094f, -0.036f, G.MatGunmetal);
            Box(g, -0.048f, 0.056f, -0.050f, -0.032f, 0.040f, G.MatGunmetal, 0.003f);      // magazine well
            // ribbed wooden fore-end
            Side(g, 0.052f, G.MatWood, 0.010f, 0.076f, -0.036f, 0.246f, -0.032f, 0.264f, -0.014f, 0.264f, 0.004f, 0.076f, 0.004f);
            for (int i = 0; i < 6; i++) Box(g, 0.102f + i * 0.022f, 0.108f + i * 0.022f, -0.028f, -0.006f, 0.054f, G.MatWood, 0.0015f);
            // barrel, gas tube, clamps, choke
            Rod(g, 0.010f, 0.070f, 0.492f, 0.0125f, G.MatGunmetal, 0f, 20);
            Rod(g, -0.014f, 0.262f, 0.410f, 0.0105f, G.MatAlloy);
            Box(g, 0.392f, 0.412f, -0.027f, 0.024f, 0.030f, G.MatGunmetal, 0.006f);
            Box(g, 0.262f, 0.280f, -0.027f, 0.024f, 0.030f, G.MatGunmetal, 0.006f);
            Tube(g, 0.010f, 0.478f, 0.515f, 0.0165f, 0.0095f, G.MatGunmetal);
            // vented heat shield over the barrel
            Box(g, 0.076f, 0.262f, 0.022f, 0.032f, 0.034f, G.MatGunmetal, 0.003f);
            for (int i = 0; i < 7; i++) Box(g, 0.092f + i * 0.023f, 0.104f + i * 0.023f, 0.031f, 0.0326f, 0.022f, G.MatRubber, 0.0003f);
            g.AddPicatinnyRail("p", -0.150f, 0.070f, 0.0425f, G.MatGunmetal);
            // spare shells in a carrier on the left side
            Box(g, -0.150f, -0.052f, -0.012f, 0.004f, 0.006f, G.MatPolymer, 0.001f, -0.025f);
            for (int i = 0; i < 4; i++)
            {
                float z = -0.138f + i * 0.024f;
                // crimped end down in the loop, brass head and rim up toward the eye, the primer in it
                g.AddCylinder("p", new Vector3(-0.031f, -0.028f, z), new Vector3(-0.031f, 0.014f, z), 0.0096f, 0.0096f, 16, 0.001f, G.MatHull);
                g.AddCylinder("p", new Vector3(-0.031f, -0.032f, z), new Vector3(-0.031f, -0.027f, z), 0.0074f, 0.0090f, 10, 0.001f, G.MatHull);
                g.AddCylinder("p", new Vector3(-0.031f, 0.013f, z), new Vector3(-0.031f, 0.025f, z), 0.0100f, 0.0100f, 16, 0.0008f, G.MatBrass);
                g.AddCylinder("p", new Vector3(-0.031f, 0.024f, z), new Vector3(-0.031f, 0.027f, z), 0.0112f, 0.0112f, 18, 0.0006f, G.MatBrass);
                g.AddCylinder("p", new Vector3(-0.031f, 0.0265f, z), new Vector3(-0.031f, 0.0278f, z), 0.0034f, 0.0034f, 10, 0.0003f, G.MatCopper);
            }
            Box(g, -0.050f, 0.030f, 0.000f, 0.020f, 0.0014f, G.MatRubber, 0.0003f, 0.0222f);
            Box(g, -0.120f, -0.060f, -0.020f, -0.012f, 0.0035f, G.MatAlloy, 0.001f, 0.0235f);
            Pin(g, -0.190f, -0.012f, 0.0222f);
            Pin(g, 0.056f, -0.012f, 0.0222f);

            var mag = new G();
            Side(mag, 0.034f, G.MatPolymer, 0.004f, -0.034f, -0.150f, 0.052f, -0.156f, 0.046f, -0.036f, -0.038f, -0.036f);
            for (int i = 0; i < 3; i++) Box(mag, -0.028f + i * 0.026f, -0.016f + i * 0.026f, -0.140f, -0.064f, 0.037f, G.MatPolymer, 0.0015f);
            Box(mag, -0.038f, 0.056f, -0.170f, -0.150f, 0.040f, G.MatGunmetal, 0.004f);

            var bolt = new G();
            Box(bolt, -0.004f, 0.014f, 0.006f, 0.016f, 0.024f, G.MatAlloy, 0.002f, 0.032f);
            Rod(bolt, 0.011f, -0.010f, 0.016f, 0.0060f, G.MatAlloy, 0.044f, 10);

            return new Model
            {
                body = Done(g, "GravelBody"), magazine = Done(mag, "GravelMag"), moving = Done(bolt, "GravelCharge"),
                irons = GhostRing(0.057f, -0.128f, 0.476f, 0.0425f, 0.024f),
                muzzle = new Vector3(0f, 0.010f, 0.517f), sight = new Vector3(0f, 0.057f, -0.228f), port = new Vector3(0.024f, 0.010f, -0.010f),
                travel = 0.065f, reloadPace = 0.95f,
            };
        }

        // ------------------------------------------------------------------ BULWARK G-80 (AK-12 frame)
        private static Model Lmg()
        {
            var g = new G();
            Side(g, 0.056f, G.MatGunmetal, 0.006f, -0.210f, -0.038f, 0.110f, -0.038f, 0.124f, -0.010f, 0.124f, 0.026f, -0.190f, 0.026f, -0.210f, 0.008f);
            // the feed tray under the cover; the cover itself is a piece of its own, so that a reload can open it
            Box(g, -0.160f, 0.060f, 0.020f, 0.027f, 0.044f, G.MatSoot, 0.001f);
            var cover = new G();
            Box(cover, -0.160f, 0.064f, 0.027f, 0.038f, 0.054f, G.MatGunmetal, 0.004f);
            Box(cover, -0.140f, 0.030f, 0.037f, 0.041f, 0.030f, G.MatGunmetal, 0.0015f);
            Box(cover, -0.166f, -0.152f, 0.030f, 0.040f, 0.022f, G.MatAlloy, 0.002f);     // latch
            // the underside, seen when it stands open: two rails, the feed lever between them and the pawls across
            foreach (float x in new[] { -0.019f, 0.019f }) Box(cover, -0.150f, 0.050f, 0.0252f, 0.0275f, 0.0048f, G.MatAlloy, 0.0008f, x);
            Box(cover, -0.120f, 0.030f, 0.0244f, 0.0272f, 0.0090f, G.MatSoot, 0.0008f, 0.004f);
            for (int i = 0; i < 4; i++) Box(cover, -0.104f + i * 0.030f, -0.094f + i * 0.030f, 0.0240f, 0.0272f, 0.030f, G.MatAlloy, 0.0008f);
            var belt = new G();
            for (int i = 0; i < 7; i++)
            {
                float x = -0.034f + i * 0.0115f;
                belt.AddCylinder("p", new Vector3(x, 0.029f, -0.052f), new Vector3(x, 0.029f, -0.006f), 0.0052f, 0.0052f, 10, 0.001f, G.MatBrass);
                belt.AddCylinder("p", new Vector3(x, 0.029f, -0.006f), new Vector3(x, 0.029f, 0.014f), 0.0044f, 0.0012f, 10, 0.0003f, G.MatCopper);
                Box(belt, -0.038f, -0.028f, 0.0236f, 0.0344f, 0.0040f, G.MatGunmetal, 0.0008f, x + 0.0057f);
            }
            Box(g, -0.170f, -0.150f, 0.012f, 0.034f, 0.060f, G.MatAlloy, 0.003f);
            Side(g, 0.032f, G.MatTan, 0.006f, -0.168f, -0.034f, -0.118f, -0.034f, -0.132f, -0.060f, -0.150f, -0.144f, -0.200f, -0.138f, -0.180f, -0.074f);
            Trigger(g, -0.094f, -0.040f, G.MatGunmetal);
            // stock: tan, with a shoulder rest
            Side(g, 0.040f, G.MatTan, 0.008f, -0.212f, -0.030f, -0.212f, 0.010f, -0.372f, 0.006f, -0.378f, -0.112f, -0.338f, -0.112f, -0.300f, -0.050f, -0.240f, -0.036f);
            Box(g, -0.394f, -0.374f, -0.122f, 0.012f, 0.044f, G.MatRubber, 0.006f);
            Box(g, -0.400f, -0.360f, 0.010f, 0.018f, 0.040f, G.MatGunmetal, 0.002f);
            // fore-end
            Side(g, 0.052f, G.MatTan, 0.009f, 0.114f, -0.046f, 0.244f, -0.042f, 0.262f, -0.020f, 0.262f, 0.000f, 0.114f, 0.000f);
            for (int i = 0; i < 4; i++) Box(g, 0.138f + i * 0.028f, 0.154f + i * 0.028f, -0.034f, -0.016f, 0.054f, G.MatRubber, 0.002f);
            // heavy barrel with cooling rings, gas tube, flash hider
            Rod(g, 0.008f, 0.120f, 0.640f, 0.0150f, G.MatGunmetal, 0f, 20);
            for (int i = 0; i < 9; i++) Rod(g, 0.008f, 0.140f + i * 0.018f, 0.147f + i * 0.018f, 0.0195f, G.MatGunmetal, 0f, 20);
            Rod(g, -0.022f, 0.250f, 0.450f, 0.0092f, G.MatAlloy);
            Box(g, 0.436f, 0.466f, -0.032f, 0.026f, 0.030f, G.MatGunmetal, 0.006f);
            Tube(g, 0.008f, 0.632f, 0.692f, 0.0175f, 0.0090f, G.MatGunmetal);
            for (int i = 0; i < 4; i++) Box(g, 0.650f + i * 0.009f, 0.654f + i * 0.009f, 0.002f, 0.014f, 0.036f, G.MatRubber, 0.0004f);
            // bipod, folded back under the barrel
            Box(g, 0.470f, 0.492f, -0.030f, -0.004f, 0.040f, G.MatGunmetal, 0.004f);
            foreach (float x in new[] { -0.019f, 0.019f })
            {
                g.AddCylinder("p", new Vector3(x, -0.026f, 0.482f), new Vector3(x, -0.040f, 0.272f), 0.0064f, 0.0064f, 10, 0.001f, G.MatGunmetal);
                g.AddCylinder("p", new Vector3(x, -0.0395f, 0.280f), new Vector3(x, -0.0418f, 0.246f), 0.0090f, 0.0090f, 10, 0.002f, G.MatRubber);
            }
            // carrying handle, folded to the left
            g.AddCable("p", new[] { new Vector3(-0.012f, 0.016f, 0.300f), new Vector3(-0.044f, 0.030f, 0.308f), new Vector3(-0.044f, 0.030f, 0.388f), new Vector3(-0.012f, 0.016f, 0.396f) },
                0.0055f, 10, G.MatPolymer, G.MatGunmetal);
            cover.AddPicatinnyRail("p", -0.146f, 0.060f, 0.0425f, G.MatGunmetal);
            Box(cover, -0.085f, -0.005f, 0.044f, 0.0615f, 0.022f, G.MatGunmetal, 0.003f);      // the riser the sight stands on
            Box(g, -0.040f, 0.040f, -0.004f, 0.016f, 0.0014f, G.MatRubber, 0.0003f, 0.0282f);
            Pin(g, -0.188f, -0.014f, 0.0282f, G.MatAlloy, 0.0050f);
            Pin(g, -0.060f, -0.020f, 0.0282f);
            Pin(g, 0.092f, -0.016f, 0.0282f, G.MatAlloy, 0.0050f);

            // the box of rounds and the belt that runs up from it into the feed
            var mag = new G();
            Box(mag, -0.052f, 0.072f, -0.168f, -0.048f, 0.092f, G.MatTan, 0.008f, -0.014f);
            Box(mag, -0.056f, 0.076f, -0.056f, -0.042f, 0.098f, G.MatTan, 0.004f, -0.014f);
            for (int i = 0; i < 3; i++) Box(mag, -0.036f + i * 0.038f, -0.020f + i * 0.038f, -0.160f, -0.070f, 0.096f, G.MatTan, 0.002f, -0.014f);
            Box(mag, -0.010f, 0.030f, -0.046f, -0.034f, 0.030f, G.MatGunmetal, 0.003f);
            for (int i = 0; i < 6; i++)
            {
                float t = i / 5f;
                var at = new Vector3(Mathf.Lerp(-0.052f, -0.036f, t) - 0.008f * Mathf.Sin(t * Mathf.PI), Mathf.Lerp(-0.046f, 0.016f, t), 0f);
                mag.AddCylinder("p", at + new Vector3(0f, 0f, -0.020f), at + new Vector3(0f, 0f, 0.022f), 0.0062f, 0.0062f, 10, 0.001f, G.MatBrass);
                mag.AddCylinder("p", at + new Vector3(0f, 0f, 0.022f), at + new Vector3(0f, 0f, 0.040f), 0.0050f, 0.0016f, 10, 0.0004f, G.MatCopper);
                Box(mag, -0.008f, 0.006f, at.y - 0.0075f, at.y + 0.0075f, 0.0050f, G.MatGunmetal, 0.001f, at.x + 0.006f);
            }

            var bolt = new G();
            Box(bolt, -0.010f, 0.012f, -0.012f, 0.000f, 0.022f, G.MatAlloy, 0.002f, 0.037f);
            Rod(bolt, -0.006f, -0.016f, 0.018f, 0.0068f, G.MatPolymer, 0.050f, 10);

            return new Model
            {
                body = Done(g, "BulwarkBody"), magazine = Done(mag, "BulwarkBox"), moving = Done(bolt, "BulwarkCharge"),
                cover = Done(cover, "BulwarkCover"), belt = Done(belt, "BulwarkBelt"),
                irons = Irons(0.073f, -0.128f, 0.440f, 0.0425f, 0.022f), sightLift = 0.018f,
                muzzle = new Vector3(0f, 0.008f, 0.694f), sight = new Vector3(0f, 0.073f, -0.228f), port = new Vector3(0.030f, 0.006f, 0.000f),
                travel = 0.030f, reloadPace = 0.56f,
            };
        }

        // ------------------------------------------------------------------ TALON .44 (MK23 frame)
        private static Model Revolver()
        {
            var g = new G();
            const float bore = 0.060f, axis = 0.043f;
            Side(g, 0.030f, G.MatWood, 0.009f, -0.046f, 0.022f, 0.000f, 0.022f, 0.024f, 0.004f, 0.012f, -0.016f, 0.002f, -0.046f, 0.000f, -0.082f, -0.054f, -0.080f, -0.044f, -0.030f, -0.054f, 0.004f);
            Side(g, 0.0315f, G.MatGunmetal, 0.002f, -0.042f, 0.014f, -0.030f, 0.014f, -0.024f, -0.076f, -0.032f, -0.076f);   // strap through the grip
            g.AddCylinder("p", new Vector3(-0.0165f, -0.036f, -0.022f), new Vector3(0.0165f, -0.036f, -0.022f), 0.0040f, 0.0040f, 10, 0.001f, G.MatBrass);
            // frame: the rear shield, the rail under the cylinder, the strap over it, the block the barrel screws into
            Side(g, 0.024f, G.MatAlloy, 0.003f, -0.052f, 0.014f, -0.012f, 0.014f, -0.012f, 0.074f, -0.030f, 0.074f, -0.052f, 0.052f, -0.062f, 0.028f);
            Box(g, -0.014f, 0.062f, 0.012f, 0.022f, 0.022f, G.MatAlloy, 0.002f);
            Box(g, -0.014f, 0.062f, 0.0655f, 0.0745f, 0.018f, G.MatAlloy, 0.0018f);
            Box(g, 0.047f, 0.068f, 0.014f, 0.072f, 0.024f, G.MatAlloy, 0.004f);
            // barrel with a full underlug and a vented rib
            Rod(g, bore, 0.064f, 0.208f, 0.0100f, G.MatAlloy, 0f, 20);
            Tube(g, bore, 0.190f, 0.212f, 0.0106f, 0.0062f, G.MatAlloy);
            Side(g, 0.017f, G.MatAlloy, 0.004f, 0.064f, 0.034f, 0.196f, 0.040f, 0.208f, 0.052f, 0.208f, 0.060f, 0.064f, 0.060f);
            Box(g, 0.064f, 0.206f, 0.0685f, 0.0730f, 0.0095f, G.MatGunmetal, 0.001f);
            for (int i = 0; i < 5; i++) Box(g, 0.074f + i * 0.025f, 0.092f + i * 0.025f, 0.0668f, 0.0690f, 0.0104f, G.MatRubber, 0.0004f);
            // sights: a ramped front blade, a notched rear; their tops on one line
            Side(g, 0.0026f, G.MatGunmetal, 0.0004f, 0.184f, 0.0725f, 0.204f, 0.0725f, 0.198f, 0.0800f, 0.192f, 0.0800f);
            Box(g, 0.1916f, 0.1966f, 0.0776f, 0.0800f, 0.0027f, G.MatAccent, 0.0003f);
            Box(g, -0.044f, -0.030f, 0.0720f, 0.0752f, 0.022f, G.MatGunmetal, 0.0008f);
            Box(g, -0.042f, -0.038f, 0.0745f, 0.0806f, 0.0062f, G.MatGunmetal, 0.0005f, -0.0082f);
            Box(g, -0.042f, -0.038f, 0.0745f, 0.0806f, 0.0062f, G.MatGunmetal, 0.0005f, 0.0082f);
            // hammer, cylinder latch, ejector rod, trigger and guard
            Side(g, 0.008f, G.MatGunmetal, 0.0012f, -0.056f, 0.046f, -0.042f, 0.050f, -0.050f, 0.061f, -0.066f, 0.069f, -0.076f, 0.067f, -0.064f, 0.060f);
            Box(g, -0.040f, -0.026f, 0.038f, 0.050f, 0.028f, G.MatGunmetal, 0.0015f);
            Rod(g, 0.040f, 0.064f, 0.150f, 0.0036f, G.MatGunmetal, 0f, 10);
            g.AddTrigger("p", new Vector3(0f, 0.014f, 0.034f), 0.022f, 0.0070f, G.MatGunmetal);
            Box(g, 0.000f, 0.066f, -0.016f, -0.011f, 0.011f, G.MatAlloy, 0.0014f);
            Box(g, 0.061f, 0.067f, -0.013f, 0.016f, 0.011f, G.MatAlloy, 0.0014f);
            Pin(g, -0.030f, 0.026f, 0.012f, G.MatGunmetal, 0.0030f);
            Pin(g, 0.010f, 0.019f, 0.012f, G.MatGunmetal, 0.0026f);

            // the cylinder turns about its own axis: drawn about the origin, hung at the axis
            var cyl = new G();
            var heads = new G();
            Rod(cyl, 0f, -0.011f, 0.045f, 0.0212f, G.MatAlloy, 0f, 30);
            for (int i = 0; i < 6; i++)
            {
                float a = (i * 60f + 30f) * Mathf.Deg2Rad;
                var out_ = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                cyl.AddCylinder("p", out_ * 0.0205f + Vector3.forward * 0.008f, out_ * 0.0205f + Vector3.forward * 0.046f, 0.0046f, 0.0046f, 10, 0.002f, G.MatGunmetal);
                float b = i * 60f * Mathf.Deg2Rad;
                var at = new Vector3(Mathf.Cos(b), Mathf.Sin(b), 0f) * 0.0133f;
                cyl.AddCylinder("p", at + Vector3.forward * 0.040f, at + Vector3.forward * 0.0458f, 0.0052f, 0.0052f, 10, 0.0005f, G.MatRubber);
                heads.AddCylinder("p", at + Vector3.forward * -0.0122f, at + Vector3.forward * -0.008f, 0.0048f, 0.0048f, 10, 0.0005f, G.MatBrass);
                heads.AddCylinder("p", at + Vector3.forward * -0.0128f, at + Vector3.forward * -0.012f, 0.0017f, 0.0017f, 8, 0.0002f, G.MatCopper);
                cyl.AddCylinder("p", at + Vector3.forward * -0.0114f, at + Vector3.forward * -0.0104f, 0.0052f, 0.0052f, 10, 0.0002f, G.MatRubber);
            }

            return new Model
            {
                body = Done(g, "TalonBody"), moving = Done(cyl, "TalonCylinder"), movingPivot = new Vector3(0f, axis, 0f),
                rounds = Done(heads, "TalonHeads"),
                muzzle = new Vector3(0f, bore, 0.213f), sight = new Vector3(0f, 0.0797f, -0.207f), port = new Vector3(0.022f, axis, 0f),
                reloadPace = 0.9f,
            };
        }

        // ------------------------------------------------------------------ VESPER BR-7 (MK18 frame)
        private static Model BattleRifle()
        {
            var g = new G();
            Side(g, 0.042f, G.MatGunmetal, 0.005f, -0.138f, -0.010f, 0.078f, -0.010f, 0.078f, 0.034f, -0.126f, 0.034f, -0.138f, 0.022f);
            Side(g, 0.040f, G.MatTan, 0.004f, -0.134f, -0.042f, -0.012f, -0.042f, -0.010f, -0.058f, 0.070f, -0.052f, 0.078f, -0.008f, -0.134f, -0.008f);
            Side(g, 0.031f, G.MatTan, 0.006f, -0.104f, -0.036f, -0.056f, -0.036f, -0.070f, -0.058f, -0.098f, -0.134f, -0.148f, -0.130f, -0.128f, -0.084f);
            Trigger(g, -0.046f, -0.040f, G.MatGunmetal);
            // long handguard with slots, then the bare barrel and a ported brake
            Side(g, 0.046f, G.MatTan, 0.010f, 0.080f, -0.020f, 0.334f, -0.014f, 0.350f, -0.002f, 0.350f, 0.034f, 0.080f, 0.034f);
            for (int i = 0; i < 6; i++) Box(g, 0.100f + i * 0.040f, 0.126f + i * 0.040f, 0.000f, 0.012f, 0.048f, G.MatRubber, 0.002f);
            for (int i = 0; i < 6; i++) Pin(g, 0.093f + i * 0.050f, 0.024f, 0.023f, G.MatGunmetal, 0.0030f);
            Rod(g, 0.010f, 0.340f, 0.512f, 0.0105f, G.MatGunmetal, 0f, 18);
            Box(g, 0.386f, 0.412f, -0.004f, 0.028f, 0.024f, G.MatGunmetal, 0.005f);
            Tube(g, 0.010f, 0.500f, 0.562f, 0.0160f, 0.0072f, G.MatGunmetal);
            for (int i = 0; i < 3; i++) Box(g, 0.512f + i * 0.015f, 0.520f + i * 0.015f, 0.002f, 0.018f, 0.0334f, G.MatRubber, 0.0006f);
            g.AddPicatinnyRail("p", -0.126f, 0.340f, 0.041f, G.MatGunmetal);
            // a long low magnifier on its flip mount, swung out of the sight line to the left
            g.AddTube("p", new Vector3(-0.040f, 0.036f, 0.012f), new Vector3(-0.040f, 0.036f, 0.104f), 0.0150f, 0.0118f, 28, G.MatGunmetal);
            g.AddTube("p", new Vector3(-0.040f, 0.036f, 0.008f), new Vector3(-0.040f, 0.036f, 0.026f), 0.0172f, 0.0130f, 28, G.MatRubber);
            g.AddTube("p", new Vector3(-0.040f, 0.036f, 0.092f), new Vector3(-0.040f, 0.036f, 0.112f), 0.0172f, 0.0140f, 28, G.MatGunmetal);
            g.AddCylinder("p", new Vector3(-0.040f, 0.036f, 0.060f), new Vector3(-0.040f, 0.036f, 0.063f), 0.0120f, 0.0120f, 24, 0.0004f, G.MatAlloy);
            Box(g, 0.044f, 0.076f, 0.030f, 0.046f, 0.016f, G.MatGunmetal, 0.003f, -0.022f);
            // stock with a cheek riser
            Rod(g, 0.008f, -0.175f, -0.134f, 0.0150f, G.MatGunmetal);
            Side(g, 0.038f, G.MatTan, 0.007f, -0.170f, -0.012f, -0.170f, 0.022f, -0.316f, 0.018f, -0.322f, -0.098f, -0.292f, -0.098f, -0.230f, -0.036f);
            Box(g, -0.296f, -0.186f, 0.020f, 0.034f, 0.030f, G.MatPolymer, 0.006f);
            Box(g, -0.336f, -0.320f, -0.104f, 0.024f, 0.041f, G.MatRubber, 0.005f);
            Box(g, -0.020f, 0.052f, 0.002f, 0.022f, 0.0014f, G.MatRubber, 0.0003f, 0.0213f);
            Box(g, -0.090f, -0.066f, -0.022f, -0.015f, 0.047f, G.MatAlloy, 0.0012f);
            Pin(g, -0.120f, -0.018f, 0.0205f);
            Pin(g, 0.060f, -0.018f, 0.0205f);

            var mag = new G();
            Side(mag, 0.029f, G.MatGunmetal, 0.003f, 0.004f, -0.150f, 0.076f, -0.142f, 0.066f, -0.044f, -0.004f, -0.044f);
            for (int i = 0; i < 3; i++) Box(mag, 0.012f + i * 0.020f, 0.018f + i * 0.020f, -0.134f, -0.066f, 0.0315f, G.MatGunmetal, 0.001f);
            Box(mag, 0.000f, 0.082f, -0.162f, -0.146f, 0.034f, G.MatPolymer, 0.003f);

            var bolt = new G();
            Box(bolt, 0.150f, 0.166f, 0.016f, 0.026f, 0.016f, G.MatAlloy, 0.002f, -0.030f);
            Rod(bolt, 0.021f, 0.150f, 0.168f, 0.0052f, G.MatAlloy, -0.040f, 10);

            return new Model
            {
                body = Done(g, "VesperBody"), magazine = Done(mag, "VesperMag"), moving = Done(bolt, "VesperCharge"),
                irons = Irons(0.0718f, -0.097f, 0.330f, 0.040f, 0.038f),
                muzzle = new Vector3(0f, 0.010f, 0.564f), sight = new Vector3(0f, 0.0718f, -0.218f), port = new Vector3(0.023f, 0.012f, 0.016f),
                travel = 0.05f, reloadPace = 0.95f,
            };
        }

        // ------------------------------------------------------------------ HARROW LR-8 (SVD frame)
        // the trigger's top on the SVD's, where the pack's mesh has its origin
        private static readonly Vector3 TriggerAt = new Vector3(0f, -0.042f, -0.095f);

        private static Model BoltRifleFromPack()
        {
            string path = Path.Combine(Application.streamingAssetsPath, "LR2", "Guns", "l115.bytes");
            if (!File.Exists(path)) { Debug.Log("[LR2] roster: no l115.bytes (Tools/bake_gun_meshes.py), the plain chassis rifle is drawn"); return null; }
            try
            {
                using var r = new BinaryReader(File.OpenRead(path));
                if (new string(r.ReadChars(4)) != "LR2M") return null;
                var model = Rifle();
                model.travel = 0.085f;
                Vector3 axis = new Vector3(0f, TriggerAt.y + 0.060f, 0f);
                int[] surfaces = { G.MatGunmetal, G.MatTan, G.MatBrass };
                for (int p = r.ReadInt32(); p > 0; p--)
                {
                    string part = r.ReadString();
                    int n = r.ReadInt32();
                    var v = new Vector3[n];
                    var nn = new Vector3[n];
                    var uv = new Vector2[n];
                    Vector3 offset = part == "bolt" ? TriggerAt - axis : TriggerAt;
                    for (int i = 0; i < n; i++)
                    {
                        v[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()) + offset;
                        nn[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                        // the grain of the game's surfaces laid along the gun, six tiles to the metre
                        float ax = Mathf.Abs(nn[i].x), ay = Mathf.Abs(nn[i].y), az = Mathf.Abs(nn[i].z);
                        uv[i] = (ay >= ax && ay >= az ? new Vector2(v[i].x, v[i].z) : ax >= az ? new Vector2(v[i].z, v[i].y) : new Vector2(v[i].x, v[i].y)) * 6f;
                    }
                    int subs = r.ReadInt32();
                    var mesh = new Mesh { name = "Harrow_" + part, hideFlags = HideFlags.HideAndDontSave };
                    mesh.vertices = v;
                    mesh.normals = nn;
                    mesh.uv = uv;
                    mesh.subMeshCount = subs;
                    var mats = new Material[subs];
                    for (int s = 0; s < subs; s++)
                    {
                        int surface = r.ReadInt32();
                        var tri = new int[r.ReadInt32()];
                        for (int i = 0; i < tri.Length; i++) tri[i] = r.ReadInt32();
                        mesh.SetTriangles(tri, s);
                        mats[s] = G.GetMaterial(surfaces[Mathf.Clamp(surface, 0, 2)]);
                    }
                    mesh.RecalculateTangents();
                    mesh.RecalculateBounds();
                    s_made.Add(mesh);
                    var piece = new Piece { mesh = mesh, materials = mats };
                    if (part == "body") model.body = piece;
                    else if (part == "mag") model.magazine = piece;
                    else if (part == "bolt") { model.moving = piece; model.movingPivot = axis; }
                    else model.irons = piece;          // the trigger: always shown (the rifle has no iron sights)
                }
                return model.body != null ? model : null;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[LR2] roster: l115.bytes could not be read: " + e.Message);
                return null;
            }
        }

        private static Model Rifle() => new Model
        {
            muzzle = new Vector3(0f, 0.018f, TriggerAt.z + 0.900f), sight = new Vector3(0f, 0.070f, -0.230f), port = new Vector3(0.024f, 0.020f, -0.020f),
            reloadPace = 0.85f, sightLift = 0.012f,
        };

        /// <summary>The stand-in for the pack's sniper: a chassis rifle of the same length and rail.</summary>
        private static Model BoltRifle()
        {
            var g = new G();
            Side(g, 0.040f, G.MatGunmetal, 0.004f, -0.170f, -0.010f, 0.180f, -0.010f, 0.180f, 0.034f, -0.170f, 0.034f);
            Side(g, 0.044f, G.MatTan, 0.008f, -0.170f, -0.046f, 0.300f, -0.030f, 0.300f, 0.004f, -0.170f, -0.006f);
            Side(g, 0.032f, G.MatTan, 0.006f, -0.172f, -0.034f, -0.122f, -0.034f, -0.150f, -0.124f, -0.200f, -0.120f);
            Trigger(g, -0.095f, -0.042f, G.MatGunmetal);
            Side(g, 0.040f, G.MatTan, 0.008f, -0.180f, -0.040f, -0.180f, 0.016f, -0.480f, 0.012f, -0.490f, -0.116f, -0.440f, -0.116f, -0.300f, -0.052f);
            Box(g, -0.508f, -0.488f, -0.122f, 0.018f, 0.044f, G.MatRubber, 0.006f);
            Rod(g, 0.018f, 0.180f, 0.790f, 0.0120f, G.MatGunmetal, 0f, 20);
            Tube(g, 0.018f, 0.770f, 0.806f, 0.0165f, 0.0080f, G.MatGunmetal);
            g.AddPicatinnyRail("p", -0.150f, 0.180f, 0.040f, G.MatGunmetal);
            var mag = new G();
            Box(mag, -0.038f, 0.060f, -0.108f, -0.040f, 0.030f, G.MatGunmetal, 0.003f);
            var bolt = new G();
            Rod(bolt, 0f, -0.150f, -0.060f, 0.010f, G.MatAlloy, 0f, 12);
            // the knob where the pack's rifle has it: one written reload for both
            bolt.AddCylinder("p", new Vector3(0f, 0f, -0.090f), new Vector3(0.044f, -0.040f, -0.098f), 0.005f, 0.005f, 8, 0.001f, G.MatAlloy);
            bolt.AddCylinder("p", new Vector3(0.040f, -0.037f, -0.097f), new Vector3(0.053f, -0.050f, -0.101f), 0.009f, 0.009f, 10, 0.003f, G.MatAlloy);
            var model = Rifle();
            model.body = Done(g, "HarrowBody");
            model.magazine = Done(mag, "HarrowMag");
            model.moving = Done(bolt, "HarrowBolt");
            model.movingPivot = new Vector3(0f, 0.018f, 0f);
            model.travel = 0.085f;
            return model;
        }

        // ------------------------------------------------------------------ what the revolver's reload handles
        private static Piece s_loaderBody, s_loaderRounds, s_case, s_ejector;

        /// <summary>The revolver's ejector, in the cylinder's own axes: the rod ahead of it with its knurled head, the star behind it.</summary>
        public static Piece Ejector()
        {
            if (s_ejector != null && s_ejector.mesh != null) return s_ejector;
            var g = new G();
            Rod(g, 0f, 0.044f, 0.098f, 0.0030f, G.MatAlloy, 0f, 12);
            Rod(g, 0f, 0.096f, 0.110f, 0.0046f, G.MatGunmetal, 0f, 12);
            Rod(g, 0f, -0.0118f, -0.0100f, 0.0088f, G.MatAlloy, 0f, 18);
            Rod(g, 0f, -0.0118f, 0.020f, 0.0028f, G.MatAlloy, 0f, 10);
            return s_ejector = Done(g, "TalonEjector");
        }

        /// <summary>A speed loader: a black drum with its knob behind z = 0, six rounds pointing ahead of it.</summary>
        public static void Loader(out Piece body, out Piece rounds)
        {
            if (s_loaderBody == null || s_loaderBody.mesh == null)
            {
                var g = new G();
                Rod(g, 0f, -0.013f, 0f, 0.0195f, G.MatPolymer, 0f, 24);
                Rod(g, 0f, -0.032f, -0.013f, 0.0075f, G.MatAlloy, 0f, 14);
                Rod(g, 0f, -0.037f, -0.031f, 0.0105f, G.MatRubber, 0f, 14);
                var r = new G();
                for (int i = 0; i < 6; i++)
                {
                    float b = i * 60f * Mathf.Deg2Rad;
                    var at = new Vector3(Mathf.Cos(b), Mathf.Sin(b), 0f) * 0.0133f;
                    r.AddCylinder("p", at, at + Vector3.forward * 0.026f, 0.0052f, 0.0052f, 10, 0.0006f, G.MatBrass);
                    r.AddCylinder("p", at + Vector3.forward * 0.026f, at + Vector3.forward * 0.037f, 0.0048f, 0.0022f, 10, 0.0006f, G.MatCopper);
                }
                s_loaderBody = Done(g, "SpeedLoader");
                s_loaderRounds = Done(r, "SpeedLoaderRounds");
            }
            body = s_loaderBody;
            rounds = s_loaderRounds;
        }

        public static Mesh CaseMesh(out Material[] materials)
        {
            if (s_case == null || s_case.mesh == null)
            {
                var g = new G();
                Rod(g, 0f, -0.016f, 0.016f, 0.0050f, G.MatBrass, 0f, 12);
                Rod(g, 0f, -0.018f, -0.015f, 0.0058f, G.MatBrass, 0f, 12);
                Rod(g, 0f, 0.0152f, 0.0166f, 0.0036f, G.MatSoot, 0f, 10);
                s_case = Done(g, "RevolverCase");
            }
            materials = s_case.materials;
            return s_case.mesh;
        }

        // ------------------------------------------------------------------ the bolt rifle's scope
        private static Piece s_scope;

        /// <summary>A round scope body in the SVD's frame before the sight lift: lens plane at z -0.182, sight line at y 0.0742.</summary>
        public static Piece SniperScope()
        {
            if (s_scope != null && s_scope.mesh != null) return s_scope;
            var g = new G();
            const float y = 0.0742f;
            void Round(float z0, float z1, float outer, float inner, int mat) =>
                g.AddTube("p", new Vector3(0f, y, z0), new Vector3(0f, y, z1), outer, inner, 32, mat);
            Round(-0.196f, -0.184f, 0.0262f, 0.0200f, G.MatRubber);          // eye cup
            Round(-0.186f, -0.140f, 0.0244f, 0.0200f, G.MatGunmetal);        // eyepiece
            Round(-0.176f, -0.164f, 0.0258f, 0.0236f, G.MatRubber);          // focus ring
            Round(-0.142f, -0.112f, 0.0214f, 0.0120f, G.MatGunmetal);
            Round(-0.114f, 0.066f, 0.0162f, 0.0110f, G.MatGunmetal);         // main tube
            Round(0.062f, 0.092f, 0.0220f, 0.0120f, G.MatGunmetal);
            Round(0.090f, 0.150f, 0.0268f, 0.0232f, G.MatGunmetal);          // objective bell
            Round(0.146f, 0.156f, 0.0276f, 0.0244f, G.MatRubber);
            g.AddCylinder("p", new Vector3(0f, y, 0.138f), new Vector3(0f, y, 0.141f), 0.0234f, 0.0234f, 32, 0.0004f, G.MatAlloy);   // front glass
            // turret housing, elevation on top, windage on the right, each with a knurled cap
            Box(g, -0.036f, -0.004f, y - 0.018f, y + 0.018f, 0.036f, G.MatGunmetal, 0.006f);
            g.AddCylinder("p", new Vector3(0f, y + 0.017f, -0.020f), new Vector3(0f, y + 0.030f, -0.020f), 0.0108f, 0.0108f, 24, 0.0008f, G.MatGunmetal);
            g.AddCylinder("p", new Vector3(0f, y + 0.022f, -0.020f), new Vector3(0f, y + 0.028f, -0.020f), 0.0120f, 0.0120f, 14, 0.0006f, G.MatSoot);
            g.AddCylinder("p", new Vector3(0.017f, y, -0.020f), new Vector3(0.031f, y, -0.020f), 0.0100f, 0.0100f, 24, 0.0008f, G.MatGunmetal);
            g.AddCylinder("p", new Vector3(0.022f, y, -0.020f), new Vector3(0.029f, y, -0.020f), 0.0113f, 0.0113f, 14, 0.0006f, G.MatSoot);
            // two rings on the rail
            foreach (float z in new[] { -0.085f, 0.040f })
            {
                Round(z - 0.008f, z + 0.008f, 0.0200f, 0.0158f, G.MatAlloy);
                Box(g, z - 0.008f, z + 0.008f, 0.028f, y - 0.016f, 0.018f, G.MatAlloy, 0.002f);
                Box(g, z - 0.010f, z + 0.010f, 0.028f, 0.036f, 0.030f, G.MatGunmetal, 0.0015f);
                g.AddHexBolt("p", new Vector3(-0.015f, 0.032f, z), Vector3.left, 0.0040f, 0.0030f, G.MatSoot);
            }
            s_scope = Done(g, "HarrowScope");
            return s_scope;
        }

        // ------------------------------------------------------------------ HUD icon
        /// <summary>The gun's side view, white on nothing, drawn from its own triangles (muzzle to the right).</summary>
        public static Sprite Icon(RosterGun gun)
        {
            if (s_icons.TryGetValue((int)gun, out var cached) && cached != null) return cached;
            var model = Get(gun);
            var parts = new List<(Mesh mesh, Vector3 at)>(4) { (model.body.mesh, Vector3.zero) };
            if (model.magazine != null) parts.Add((model.magazine.mesh, Vector3.zero));
            if (model.cover != null) parts.Add((model.cover.mesh, Vector3.zero));
            if (model.moving != null) parts.Add((model.moving.mesh, model.movingPivot));
            float z0 = float.MaxValue, z1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            foreach (var (mesh, at) in parts)
            {
                var b = mesh.bounds;
                z0 = Mathf.Min(z0, b.min.z + at.z); z1 = Mathf.Max(z1, b.max.z + at.z);
                y0 = Mathf.Min(y0, b.min.y + at.y); y1 = Mathf.Max(y1, b.max.y + at.y);
            }
            const int W = 256, H = 96, S = 2;     // drawn twice as large, then averaged, for smooth edges
            float scale = Mathf.Min((W * S - 8) / (z1 - z0), (H * S - 8) / (y1 - y0));
            var big = new byte[W * S * H * S];
            var off = new Vector2((W * S - (z1 - z0) * scale) * 0.5f, (H * S - (y1 - y0) * scale) * 0.5f);
            foreach (var (mesh, at) in parts)
            {
                var v = mesh.vertices;
                var t = mesh.triangles;
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    Vector2 P(int k) => new Vector2((v[t[k]].z + at.z - z0) * scale, (v[t[k]].y + at.y - y0) * scale) + off;
                    Fill(big, W * S, H * S, P(i), P(i + 1), P(i + 2));
                }
            }
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int sum = 0;
                    for (int j = 0; j < S; j++) for (int i = 0; i < S; i++) sum += big[(y * S + j) * W * S + x * S + i];
                    px[y * W + x] = new Color32(255, 255, 255, (byte)(sum * 255 / (S * S)));
                }
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(px);
            tex.Apply(false, false);
            var sprite = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            s_made.Add(tex);
            s_made.Add(sprite);
            s_icons[(int)gun] = sprite;
            return sprite;
        }

        private static void Fill(byte[] img, int w, int h, Vector2 a, Vector2 b, Vector2 c)
        {
            float area = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
            if (Mathf.Abs(area) < 1e-6f) return;
            int x0 = Mathf.Max(0, (int)Mathf.Min(a.x, Mathf.Min(b.x, c.x))), x1 = Mathf.Min(w - 1, (int)Mathf.Max(a.x, Mathf.Max(b.x, c.x)));
            int y0 = Mathf.Max(0, (int)Mathf.Min(a.y, Mathf.Min(b.y, c.y))), y1 = Mathf.Min(h - 1, (int)Mathf.Max(a.y, Mathf.Max(b.y, c.y)));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f;
                    float u = ((b.x - px) * (c.y - py) - (b.y - py) * (c.x - px)) / area;
                    float v = ((c.x - px) * (a.y - py) - (c.y - py) * (a.x - px)) / area;
                    if (u >= -0.001f && v >= -0.001f && u + v <= 1.001f) img[y * w + x] = 1;
                }
        }
    }
}
