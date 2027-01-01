using System.Collections.Generic;
using UnityEngine;

namespace LR2.Weapons.Special
{
    /// <summary>
    /// B429: complete procedural weapon models in real metres (+X right, +Y up, +Z muzzle).
    /// HELION LR-4 (laser rifle) and MILLSTONE MG-6 (gatling gun) each exceed 70 separate named parts
    /// with bevels, rails, hex bolts, radiator vents, cables, and moving barrel/drum sub-meshes.
    /// </summary>
    public static class LR2SpecialGunMeshes
    {
        public sealed class BuiltGun
        {
            public SpecialWeaponKind kind;
            public Mesh bodyMesh;
            public int[] bodyMatSlots;
            public Mesh movingMesh;
            public int[] movingMatSlots;
            public Vector3 movingOffset;
            public Mesh emissiveMesh;
            public int[] emissiveMatSlots;
            /// <summary>What the reload takes out and puts in: a cell, a drum, a box of slugs (null: none).</summary>
            public Mesh magMesh;
            public int[] magMatSlots;
            /// <summary>What else moves or is brought in a reload (lever, lid, grenades, cases).</summary>
            public readonly List<Piece> pieces = new List<Piece>();
            public int partCount;
            public Vector3 gripPoint;
            public Vector3 triggerPoint;
            public Vector3 foreEndPoint;
            public Vector3 sightPoint;
            public Vector3 muzzle;
            public Vector3 ejectionPort;
            public Vector3 laserEmitter;
        }

        /// <summary>1 January: a part of its own for the written reload. A spare one is drawn only while the gun is reloaded.</summary>
        public sealed class Piece
        {
            public string name;
            public Mesh mesh;
            public int[] slots;
            public Vector3 at;
            public bool onDrum, spare;
        }

        private static void Add(BuiltGun gun, string name, LR2SpecialGunGeo geo, Vector3 at, bool onDrum = false, bool spare = false)
        {
            var mesh = geo.ToMesh("LR2_" + gun.kind + "_" + name, out var slots);
            gun.pieces.Add(new Piece { name = name, mesh = mesh, slots = slots, at = at, onDrum = onDrum, spare = spare });
        }

        public sealed class BuiltCase
        {
            public Mesh baseMesh;
            public int[] baseMatSlots;
            public Mesh lidMesh;
            public int[] lidMatSlots;
            public Vector3 lidPivot;
            public Vector3 gunMountPos;
            public Vector3 ledPos;
        }

        private static readonly Dictionary<SpecialWeaponKind, BuiltGun> s_guns = new Dictionary<SpecialWeaponKind, BuiltGun>(6);
        private static BuiltCase s_case;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            foreach (var kv in s_guns)
            {
                if (kv.Value == null) continue;
                if (kv.Value.bodyMesh != null) Object.Destroy(kv.Value.bodyMesh);
                if (kv.Value.movingMesh != null) Object.Destroy(kv.Value.movingMesh);
                if (kv.Value.emissiveMesh != null) Object.Destroy(kv.Value.emissiveMesh);
                if (kv.Value.magMesh != null) Object.Destroy(kv.Value.magMesh);
                foreach (var p in kv.Value.pieces) if (p.mesh != null) Object.Destroy(p.mesh);
            }
            s_guns.Clear();
            if (s_case != null)
            {
                if (s_case.baseMesh != null) Object.Destroy(s_case.baseMesh);
                if (s_case.lidMesh != null) Object.Destroy(s_case.lidMesh);
                s_case = null;
            }
        }

        public static BuiltGun GetGun(SpecialWeaponKind kind)
        {
            if (s_guns.TryGetValue(kind, out var cached) && cached != null && cached.bodyMesh != null) return cached;
            BuiltGun built;
            switch (kind)
            {
                case SpecialWeaponKind.LaserRifle: built = BuildLaserRifle(); break;
                case SpecialWeaponKind.Gatling: built = BuildGatling(); break;
                case SpecialWeaponKind.RailRifle: built = BuildRailRifle(); break;
                case SpecialWeaponKind.GrenadeLauncher: built = BuildGrenadeLauncher(); break;
                case SpecialWeaponKind.ArcGun: built = BuildArcGun(); break;
                default: return null;
            }
            s_guns[kind] = built;
            return built;
        }

        public static BuiltCase GetPickupCase()
        {
            if (s_case != null && s_case.baseMesh != null) return s_case;
            s_case = BuildPickupCase();
            return s_case;
        }

        // ================================================================== 1. HELION LR-4 (Laser Rifle, 74 parts)
        private static BuiltGun BuildLaserRifle()
        {
            var g = new LR2SpecialGunGeo();
            var e = new LR2SpecialGunGeo();

            // Receiver core & machined cheeklines (aligned to MK18 grip/sight frame)
            g.AddBeveledBox("UpperReceiverCore", new Vector3(0f, 0.022f, 0.020f), new Vector3(0.044f, 0.044f, 0.270f), 0.0045f, LR2SpecialGunGeo.MatGunmetal);
            g.AddBeveledBox("LowerReceiverCore", new Vector3(0f, -0.014f, -0.005f), new Vector3(0.040f, 0.030f, 0.205f), 0.0035f, LR2SpecialGunGeo.MatPolymer);
            g.AddBeveledBox("ReceiverBridgeL", new Vector3(-0.024f, 0.022f, 0.060f), new Vector3(0.006f, 0.028f, 0.165f), 0.0018f, LR2SpecialGunGeo.MatAlloy);
            g.AddBeveledBox("ReceiverBridgeR", new Vector3(0.024f, 0.022f, 0.060f), new Vector3(0.006f, 0.028f, 0.165f), 0.0018f, LR2SpecialGunGeo.MatAlloy);
            g.AddBeveledBox("RearTrunnion", new Vector3(0f, 0.018f, -0.118f), new Vector3(0.042f, 0.042f, 0.028f), 0.004f, LR2SpecialGunGeo.MatGunmetal);
            g.AddBeveledBox("SerialPlateR", new Vector3(0.023f, 0.006f, -0.012f), new Vector3(0.002f, 0.011f, 0.048f), 0.0005f, LR2SpecialGunGeo.MatAlloy);

            // Stock assembly
            g.AddBeveledBox("StockBufferTube", new Vector3(0f, 0.018f, -0.205f), new Vector3(0.028f, 0.028f, 0.165f), 0.005f, LR2SpecialGunGeo.MatGunmetal);
            g.AddBeveledBox("StockUpperSpar", new Vector3(0f, 0.034f, -0.245f), new Vector3(0.022f, 0.014f, 0.145f), 0.003f, LR2SpecialGunGeo.MatPolymer);
            g.AddBeveledBox("StockLowerStrut", new Vector3(0f, -0.022f, -0.255f), new Vector3(0.020f, 0.016f, 0.135f), 0.003f, LR2SpecialGunGeo.MatPolymer);
            g.AddBeveledBox("StockCheekRiser", new Vector3(0f, 0.044f, -0.235f), new Vector3(0.032f, 0.012f, 0.105f), 0.004f, LR2SpecialGunGeo.MatRubber);
            g.AddBeveledBox("StockButtPlate", new Vector3(0f, -0.008f, -0.320f), new Vector3(0.036f, 0.118f, 0.020f), 0.005f, LR2SpecialGunGeo.MatPolymer);
            g.AddBeveledBox("StockButtPad", new Vector3(0f, -0.008f, -0.333f), new Vector3(0.038f, 0.120f, 0.010f), 0.003f, LR2SpecialGunGeo.MatRubber);
            g.AddTube("StockSlingLoop", new Vector3(-0.021f, -0.038f, -0.295f), new Vector3(-0.015f, -0.038f, -0.295f), 0.009f, 0.006f, 10, LR2SpecialGunGeo.MatAlloy);

            // Grip, trigger & controls
            Vector2[] gripProf =
            {
                new Vector2(-0.068f, -0.022f),
                new Vector2(-0.032f, -0.022f),
                new Vector2(-0.056f, -0.118f),
                new Vector2(-0.098f, -0.116f),
            };
            g.AddBeveledProfile("PistolGrip", gripProf, 0, -0.015f, 0.015f, 0.004f, LR2SpecialGunGeo.MatPolymer);
            g.AddBeveledBox("GripBackstrap", new Vector3(0f, -0.070f, -0.088f), new Vector3(0.026f, 0.078f, 0.010f), 0.003f, LR2SpecialGunGeo.MatRubber);
            g.AddBeveledBox("TriggerGuardBase", new Vector3(0f, -0.055f, -0.006f), new Vector3(0.014f, 0.006f, 0.056f), 0.0015f, LR2SpecialGunGeo.MatGunmetal);
            g.AddBeveledBox("TriggerGuardFront", new Vector3(0f, -0.042f, 0.021f), new Vector3(0.014f, 0.028f, 0.007f), 0.0015f, LR2SpecialGunGeo.MatGunmetal);
            g.AddTrigger("TriggerBlade", new Vector3(0f, -0.028f, -0.012f), 0.024f, 0.007f, LR2SpecialGunGeo.MatAlloy);
            g.AddBeveledBox("SafetyLeverL", new Vector3(-0.023f, -0.004f, -0.055f), new Vector3(0.005f, 0.007f, 0.024f), 0.0012f, LR2SpecialGunGeo.MatAccent);
            g.AddBeveledBox("SafetyLeverR", new Vector3(0.023f, -0.004f, -0.055f), new Vector3(0.005f, 0.007f, 0.024f), 0.0012f, LR2SpecialGunGeo.MatAccent);

            // Underslung removable power cell: in the hand during a reload
            var mag = new LR2SpecialGunGeo();
            g.AddBeveledBox("CellWellCollar", new Vector3(0f, -0.032f, 0.068f), new Vector3(0.044f, 0.022f, 0.086f), 0.003f, LR2SpecialGunGeo.MatGunmetal);
            mag.AddBeveledBox("PowerCellBody", new Vector3(0f, -0.086f, 0.072f), new Vector3(0.038f, 0.098f, 0.074f), 0.005f, LR2SpecialGunGeo.MatPolymer);
            mag.AddBeveledBox("PowerCellCap", new Vector3(0f, -0.136f, 0.072f), new Vector3(0.042f, 0.012f, 0.078f), 0.0025f, LR2SpecialGunGeo.MatAlloy);
            mag.AddBeveledBox("PowerCellLatch", new Vector3(0f, -0.036f, 0.022f), new Vector3(0.022f, 0.012f, 0.010f), 0.0015f, LR2SpecialGunGeo.MatAccent);
            // contacts on its head, seen when it is out; they sit in the collar
            for (int i = -1; i <= 1; i += 2)
                mag.AddBeveledBox($"CellContact_{i}", new Vector3(i * 0.010f, -0.034f, 0.072f), new Vector3(0.006f, 0.008f, 0.046f), 0.001f, LR2SpecialGunGeo.MatCopper);
            mag.AddVentArray("CellRib", new Vector3(0f, -0.056f, 0.072f), new Vector3(0f, -0.016f, 0f), 4, new Vector3(0.041f, 0.005f, 0.060f), 0f, LR2SpecialGunGeo.MatGunmetal);

            // the cooling flap on the left flank (hinge along its upper edge) and the copper fins it covers: it springs open when the gun
            // has run dry and is struck shut at the end of the reload
            var flap = new LR2SpecialGunGeo();
            flap.AddBeveledBox("CoolingFlap", new Vector3(-0.0015f, -0.018f, 0f), new Vector3(0.0035f, 0.036f, 0.112f), 0.0012f, LR2SpecialGunGeo.MatAlloy);
            flap.AddBeveledBox("CoolingFlapLip", new Vector3(-0.0040f, -0.034f, 0f), new Vector3(0.0050f, 0.005f, 0.070f), 0.0012f, LR2SpecialGunGeo.MatAccent);
            flap.AddCylinder("CoolingFlapHinge", new Vector3(0f, 0f, -0.056f), new Vector3(0f, 0f, 0.056f), 0.0028f, 0.0028f, 8, 0.0004f, LR2SpecialGunGeo.MatGunmetal);
            g.AddBeveledBox("CoolingBed", new Vector3(-0.0285f, 0.025f, -0.006f), new Vector3(0.0015f, 0.034f, 0.108f), 0.0004f, LR2SpecialGunGeo.MatSoot);
            g.AddVentArray("CoolingFin", new Vector3(-0.0298f, 0.025f, -0.053f), new Vector3(0f, 0f, 0.0104f), 10, new Vector3(0.0024f, 0.030f, 0.0028f), 0f, LR2SpecialGunGeo.MatCopper);

            // Top, bottom, and side MIL-STD-1913 rails
            g.AddPicatinnyRail("TopRail", -0.095f, 0.340f, 0.051f, LR2SpecialGunGeo.MatGunmetal);
            g.AddPicatinnyRail("BottomRail", 0.145f, 0.305f, -0.024f, LR2SpecialGunGeo.MatGunmetal, flipY: true);
            g.AddBeveledBox("SideRailMountL", new Vector3(-0.032f, 0.016f, 0.235f), new Vector3(0.008f, 0.014f, 0.115f), 0.0015f, LR2SpecialGunGeo.MatGunmetal);
            g.AddBeveledBox("SideRailMountR", new Vector3(0.032f, 0.016f, 0.235f), new Vector3(0.008f, 0.014f, 0.115f), 0.0015f, LR2SpecialGunGeo.MatGunmetal);

            // Forward octagonal shroud & thermal frame
            g.AddBeveledBox("ForwardShroudTop", new Vector3(0f, 0.038f, 0.240f), new Vector3(0.052f, 0.014f, 0.195f), 0.003f, LR2SpecialGunGeo.MatGunmetal);
            g.AddBeveledBox("ForwardShroudBot", new Vector3(0f, -0.010f, 0.240f), new Vector3(0.048f, 0.016f, 0.195f), 0.003f, LR2SpecialGunGeo.MatGunmetal);
            g.AddBeveledBox("RearThermalCollar", new Vector3(0f, 0.016f, 0.145f), new Vector3(0.058f, 0.058f, 0.024f), 0.005f, LR2SpecialGunGeo.MatAlloy);
            g.AddBeveledBox("FrontThermalCollar", new Vector3(0f, 0.016f, 0.340f), new Vector3(0.056f, 0.056f, 0.024f), 0.005f, LR2SpecialGunGeo.MatAlloy);

            // 10 angled copper radiator fins along the barrel shroud
            g.AddVentArray("RadiatorFin", new Vector3(0f, 0.016f, 0.172f), new Vector3(0f, 0f, 0.0155f), 10, new Vector3(0.062f, 0.040f, 0.0045f), 18f, LR2SpecialGunGeo.MatCopper);

            // Copper busbars & dual super-capacitor canisters
            g.AddCylinder("BusbarTopL", new Vector3(-0.020f, 0.034f, 0.015f), new Vector3(-0.020f, 0.034f, 0.340f), 0.0035f, 0.0035f, 8, 0.0005f, LR2SpecialGunGeo.MatCopper);
            g.AddCylinder("BusbarTopR", new Vector3(0.020f, 0.034f, 0.015f), new Vector3(0.020f, 0.034f, 0.340f), 0.0035f, 0.0035f, 8, 0.0005f, LR2SpecialGunGeo.MatCopper);
            g.AddCylinder("CapacitorCanL", new Vector3(-0.034f, -0.004f, 0.155f), new Vector3(-0.034f, -0.004f, 0.285f), 0.011f, 0.011f, 12, 0.002f, LR2SpecialGunGeo.MatAlloy);
            g.AddCylinder("CapacitorCanR", new Vector3(0.034f, -0.004f, 0.155f), new Vector3(0.034f, -0.004f, 0.285f), 0.011f, 0.011f, 12, 0.002f, LR2SpecialGunGeo.MatAlloy);
            g.AddCylinder("CapEndRearL", new Vector3(-0.034f, -0.004f, 0.148f), new Vector3(-0.034f, -0.004f, 0.160f), 0.0125f, 0.0125f, 12, 0.0015f, LR2SpecialGunGeo.MatGunmetal);
            g.AddCylinder("CapEndFrontL", new Vector3(-0.034f, -0.004f, 0.280f), new Vector3(-0.034f, -0.004f, 0.292f), 0.0125f, 0.0125f, 12, 0.0015f, LR2SpecialGunGeo.MatGunmetal);
            g.AddCylinder("CapEndRearR", new Vector3(0.034f, -0.004f, 0.148f), new Vector3(0.034f, -0.004f, 0.160f), 0.0125f, 0.0125f, 12, 0.0015f, LR2SpecialGunGeo.MatGunmetal);
            g.AddCylinder("CapEndFrontR", new Vector3(0.034f, -0.004f, 0.280f), new Vector3(0.034f, -0.004f, 0.292f), 0.0125f, 0.0125f, 12, 0.0015f, LR2SpecialGunGeo.MatGunmetal);

            // Focusing barrel, collimator, emitter cage & prongs
            g.AddCylinder("BarrelRear", new Vector3(0f, 0.016f, 0.140f), new Vector3(0f, 0.016f, 0.425f), 0.0135f, 0.012f, 16, 0.0015f, LR2SpecialGunGeo.MatGunmetal);
            g.AddCylinder("CollimatorRingA", new Vector3(0f, 0.016f, 0.375f), new Vector3(0f, 0.016f, 0.392f), 0.018f, 0.018f, 16, 0.002f, LR2SpecialGunGeo.MatAlloy);
            g.AddCylinder("CollimatorRingB", new Vector3(0f, 0.016f, 0.415f), new Vector3(0f, 0.016f, 0.438f), 0.0165f, 0.015f, 16, 0.002f, LR2SpecialGunGeo.MatCopper);
            g.AddTube("EmitterCrown", new Vector3(0f, 0.016f, 0.438f), new Vector3(0f, 0.016f, 0.492f), 0.017f, 0.011f, 16, LR2SpecialGunGeo.MatGunmetal);
            for (int i = 0; i < 3; i++)
            {
                float a = (i * 120f + 90f) * Mathf.Deg2Rad;
                Vector3 off = new Vector3(Mathf.Cos(a) * 0.0145f, Mathf.Sin(a) * 0.0145f, 0f);
                g.AddBeveledBox($"EmitterProng_{i}", new Vector3(0f, 0.016f, 0.506f) + off, new Vector3(0.0055f, 0.0055f, 0.036f), 0.001f, LR2SpecialGunGeo.MatAlloy);
            }

            // Flip backup iron sights aligned with MK18 sight line (y = 0.068)
            g.AddBeveledBox("RearSightBase", new Vector3(0f, 0.055f, -0.072f), new Vector3(0.010f, 0.012f, 0.012f), 0.0018f, LR2SpecialGunGeo.MatGunmetal);
            g.AddTube("RearSightAperture", new Vector3(0f, 0.068f, -0.076f), new Vector3(0f, 0.068f, -0.068f), 0.0072f, 0.0060f, 32, LR2SpecialGunGeo.MatSoot);
            g.AddBeveledBox("FrontSightBase", new Vector3(0f, 0.056f, 0.325f), new Vector3(0.022f, 0.012f, 0.024f), 0.0018f, LR2SpecialGunGeo.MatGunmetal);
            g.AddBeveledBox("FrontSightPost", new Vector3(0f, 0.067f, 0.325f), new Vector3(0.0024f, 0.012f, 0.003f), 0.0004f, LR2SpecialGunGeo.MatAccent);
            g.AddBeveledBox("FrontSightEarL", new Vector3(-0.009f, 0.068f, 0.325f), new Vector3(0.003f, 0.018f, 0.008f), 0.0006f, LR2SpecialGunGeo.MatGunmetal);
            g.AddBeveledBox("FrontSightEarR", new Vector3(0.009f, 0.068f, 0.325f), new Vector3(0.003f, 0.018f, 0.008f), 0.0006f, LR2SpecialGunGeo.MatGunmetal);

            // Braided power cable (left) and coolant hose (right) with end ferrules
            g.AddCable("PowerCableL", new[]
            {
                new Vector3(-0.022f, -0.052f, 0.095f),
                new Vector3(-0.044f, -0.042f, 0.118f),
                new Vector3(-0.046f, -0.012f, 0.145f),
                new Vector3(-0.036f, -0.004f, 0.155f),
            }, 0.0038f, 8, LR2SpecialGunGeo.MatRubber, LR2SpecialGunGeo.MatCopper);

            g.AddCable("CoolantHoseR", new[]
            {
                new Vector3(0.022f, 0.010f, 0.035f),
                new Vector3(0.040f, 0.008f, 0.082f),
                new Vector3(0.042f, 0.002f, 0.125f),
                new Vector3(0.034f, -0.004f, 0.155f),
            }, 0.0034f, 8, LR2SpecialGunGeo.MatRubber, LR2SpecialGunGeo.MatAlloy);

            // 12 flanged hex receiver/shroud bolts
            float[] boltZs = { -0.082f, -0.012f, 0.068f, 0.145f, 0.240f, 0.340f };
            for (int i = 0; i < boltZs.Length; i++)
            {
                float y = i < 3 ? 0.022f : 0.034f;
                float x = i < 3 ? 0.0255f : 0.028f;
                g.AddHexBolt($"HexBoltL_{i}", new Vector3(-x, y, boltZs[i]), Vector3.left, 0.0026f, 0.0026f, LR2SpecialGunGeo.MatAlloy);
                g.AddHexBolt($"HexBoltR_{i}", new Vector3(x, y, boltZs[i]), Vector3.right, 0.0026f, 0.0026f, LR2SpecialGunGeo.MatAlloy);
            }

            // Emissive cyan plasma conduits & recessed focusing lens (separate mesh so glow pulses cleanly)
            e.AddCylinder("PlasmaConduitL", new Vector3(-0.025f, 0.012f, 0.005f), new Vector3(-0.025f, 0.012f, 0.335f), 0.0036f, 0.0036f, 8, 0f, LR2SpecialGunGeo.MatEmissiveCyan);
            e.AddCylinder("PlasmaConduitR", new Vector3(0.025f, 0.012f, 0.005f), new Vector3(0.025f, 0.012f, 0.335f), 0.0036f, 0.0036f, 8, 0f, LR2SpecialGunGeo.MatEmissiveCyan);
            mag.AddBeveledBox("CellGlowStripL", new Vector3(-0.020f, -0.086f, 0.072f), new Vector3(0.003f, 0.064f, 0.012f), 0.0005f, LR2SpecialGunGeo.MatEmissiveCyan);
            mag.AddBeveledBox("CellGlowStripR", new Vector3(0.020f, -0.086f, 0.072f), new Vector3(0.003f, 0.064f, 0.012f), 0.0005f, LR2SpecialGunGeo.MatEmissiveCyan);
            e.AddCylinder("FocusingLens", new Vector3(0f, 0.016f, 0.455f), new Vector3(0f, 0.016f, 0.463f), 0.0102f, 0.0102f, 16, 0f, LR2SpecialGunGeo.MatEmissiveCyan);

            var bodyMesh = g.ToMesh("LR2_HelionLR4_Body", out var bodySlots);
            var emMesh = e.ToMesh("LR2_HelionLR4_Emissive", out var emSlots);
            var built = new BuiltGun
            {
                kind = SpecialWeaponKind.LaserRifle,
                bodyMesh = bodyMesh,
                bodyMatSlots = bodySlots,
                emissiveMesh = emMesh,
                emissiveMatSlots = emSlots,
                magMesh = mag.ToMesh("LR2_HelionLR4_Cell", out var magSlots),
                magMatSlots = magSlots,
                partCount = g.PartCount + e.PartCount,
                gripPoint = new Vector3(0f, -0.045f, -0.056f),
                triggerPoint = new Vector3(0f, -0.036f, -0.012f),
                foreEndPoint = new Vector3(0f, -0.022f, 0.220f),
                sightPoint = new Vector3(0f, 0.068f, -0.175f),
                muzzle = new Vector3(0f, 0.016f, 0.525f),
                ejectionPort = new Vector3(0.028f, 0.016f, 0.045f),
                laserEmitter = new Vector3(0f, 0.016f, 0.525f),
            };
            Add(built, "CoolFlap", flap, new Vector3(-0.0310f, 0.044f, -0.006f));
            return built;
        }

        // ================================================================== 2. MILLSTONE MG-6 (Gatling, 78 parts)
        private static BuiltGun BuildGatling()
        {
            var g = new LR2SpecialGunGeo();
            var m = new LR2SpecialGunGeo(); // RotatingBarrels (centered on bore Z axis)
            var e = new LR2SpecialGunGeo(); // Hot-barrel emissive overlay on moving rotor

            const float boreY = -0.018f;

            // Static rotor housing & motor canister
            g.AddCylinder("RotorHousing", new Vector3(0f, boreY, -0.040f), new Vector3(0f, boreY, 0.145f), 0.047f, 0.044f, 24, 0.006f, LR2SpecialGunGeo.MatSoot);
            g.AddCylinder("MotorCanister", new Vector3(0f, boreY, -0.185f), new Vector3(0f, boreY, -0.040f), 0.040f, 0.044f, 20, 0.005f, LR2SpecialGunGeo.MatSoot);
            g.AddCylinder("MotorEndCap", new Vector3(0f, boreY, -0.205f), new Vector3(0f, boreY, -0.182f), 0.036f, 0.042f, 16, 0.004f, LR2SpecialGunGeo.MatGunmetal);
            for (int i = 0; i < 6; i++)
            {
                float a = i * 60f * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                g.AddBeveledBox($"MotorCoolingFin_{i}", new Vector3(0f, boreY, -0.115f) + dir * 0.043f, new Vector3(0.008f, 0.008f, 0.115f), 0.0012f, LR2SpecialGunGeo.MatGunmetal);
            }

            // Carry handle on the left, so that the eye behind the gun sees past it along the barrels
            g.AddBeveledBox("TopSpineBridge", new Vector3(0f, boreY + 0.040f, 0.040f), new Vector3(0.030f, 0.010f, 0.180f), 0.003f, LR2SpecialGunGeo.MatSoot);
            g.AddBeveledBox("HandleStrutRear", new Vector3(-0.078f, boreY + 0.038f, -0.045f), new Vector3(0.052f, 0.018f, 0.022f), 0.003f, LR2SpecialGunGeo.MatAlloy);
            g.AddBeveledBox("HandleStrutFront", new Vector3(-0.078f, boreY + 0.038f, 0.135f), new Vector3(0.052f, 0.018f, 0.022f), 0.003f, LR2SpecialGunGeo.MatAlloy);
            g.AddCylinder("CarryHandleGrip", new Vector3(-0.102f, boreY + 0.038f, -0.056f), new Vector3(-0.102f, boreY + 0.038f, 0.146f), 0.014f, 0.014f, 12, 0.002f, LR2SpecialGunGeo.MatRubber);
            g.AddVentArray("CarryGripRib", new Vector3(-0.102f, boreY + 0.038f, -0.020f), new Vector3(0f, 0f, 0.022f), 7, new Vector3(0.030f, 0.030f, 0.004f), 0f, LR2SpecialGunGeo.MatPolymer);

            // Rear spade grip & wide trigger paddle
            Vector2[] rearGrip =
            {
                new Vector2(-0.185f, boreY + 0.055f),
                new Vector2(-0.155f, boreY + 0.055f),
                new Vector2(-0.195f, boreY - 0.065f),
                new Vector2(-0.228f, boreY - 0.065f),
            };
            g.AddBeveledProfile("RearGrip", rearGrip, 0, -0.016f, 0.016f, 0.004f, LR2SpecialGunGeo.MatPolymer);
            g.AddBeveledBox("SpadeGuardTop", new Vector3(0f, boreY + 0.058f, -0.152f), new Vector3(0.034f, 0.010f, 0.068f), 0.002f, LR2SpecialGunGeo.MatGunmetal);
            g.AddBeveledBox("SpadeThumbSafety", new Vector3(0f, boreY + 0.065f, -0.172f), new Vector3(0.020f, 0.008f, 0.018f), 0.0015f, LR2SpecialGunGeo.MatAccent);
            g.AddTrigger("TriggerPaddle", new Vector3(0f, boreY + 0.028f, -0.145f), 0.042f, 0.018f, LR2SpecialGunGeo.MatAlloy);

            // the drum goes out and in with the reload; cradle and chute stay
            var mag = new LR2SpecialGunGeo();
            // Underslung ammo drum + cradle + straps + battery pack
            mag.AddCylinder("AmmoDrumBody", new Vector3(0.048f, boreY - 0.118f, 0.015f), new Vector3(0.048f, boreY - 0.118f, 0.145f), 0.072f, 0.072f, 20, 0.005f, LR2SpecialGunGeo.MatGunmetal);
            mag.AddCylinder("AmmoDrumCapRear", new Vector3(0.048f, boreY - 0.118f, 0.006f), new Vector3(0.048f, boreY - 0.118f, 0.018f), 0.076f, 0.076f, 20, 0.003f, LR2SpecialGunGeo.MatAccent);
            mag.AddCylinder("AmmoDrumCapFront", new Vector3(0.048f, boreY - 0.118f, 0.142f), new Vector3(0.048f, boreY - 0.118f, 0.154f), 0.076f, 0.076f, 20, 0.003f, LR2SpecialGunGeo.MatAccent);
            g.AddBeveledBox("DrumCradle", new Vector3(0.032f, boreY - 0.062f, 0.080f), new Vector3(0.095f, 0.024f, 0.118f), 0.003f, LR2SpecialGunGeo.MatPolymer);
            mag.AddBeveledBox("DrumStrapA", new Vector3(0.048f, boreY - 0.118f, 0.048f), new Vector3(0.150f, 0.012f, 0.014f), 0.002f, LR2SpecialGunGeo.MatAlloy);
            mag.AddBeveledBox("DrumStrapB", new Vector3(0.048f, boreY - 0.118f, 0.112f), new Vector3(0.150f, 0.012f, 0.014f), 0.002f, LR2SpecialGunGeo.MatAlloy);
            // a handle on its left side, where the hand of the reload takes it
            mag.AddCylinder("DrumHandle", new Vector3(-0.060f, boreY - 0.168f, 0.080f), new Vector3(-0.060f, boreY - 0.076f, 0.080f), 0.0095f, 0.0095f, 12, 0.002f, LR2SpecialGunGeo.MatRubber);
            mag.AddBeveledBox("DrumHandleArmLow", new Vector3(-0.031f, boreY - 0.164f, 0.080f), new Vector3(0.066f, 0.010f, 0.016f), 0.002f, LR2SpecialGunGeo.MatAlloy);
            mag.AddBeveledBox("DrumHandleArmTop", new Vector3(-0.031f, boreY - 0.080f, 0.080f), new Vector3(0.066f, 0.010f, 0.016f), 0.002f, LR2SpecialGunGeo.MatAlloy);
            g.AddBeveledBox("BatteryPack", new Vector3(-0.048f, boreY - 0.056f, -0.095f), new Vector3(0.052f, 0.042f, 0.115f), 0.004f, LR2SpecialGunGeo.MatPolymer);

            // Feed chute + linked brass belt (8 cartridges) + guide rollers
            g.AddBeveledBox("FeedChuteBody", new Vector3(0.076f, boreY - 0.036f, 0.055f), new Vector3(0.034f, 0.072f, 0.062f), 0.003f, LR2SpecialGunGeo.MatGunmetal);
            g.AddCylinder("FeedRollerA", new Vector3(0.068f, boreY - 0.066f, 0.020f), new Vector3(0.068f, boreY - 0.066f, 0.090f), 0.008f, 0.008f, 10, 0.001f, LR2SpecialGunGeo.MatAlloy);
            g.AddCylinder("FeedRollerB", new Vector3(0.088f, boreY - 0.016f, 0.020f), new Vector3(0.088f, boreY - 0.016f, 0.090f), 0.008f, 0.008f, 10, 0.001f, LR2SpecialGunGeo.MatAlloy);
            for (int i = 0; i < 8; i++)
            {
                float t = i / 7f;
                float bx = Mathf.Lerp(0.092f, 0.052f, t) + Mathf.Sin(t * Mathf.PI) * 0.022f;
                float by = Mathf.Lerp(boreY - 0.098f, boreY - 0.002f, t);
                g.AddCylinder($"BeltRound_{i}", new Vector3(bx, by, 0.030f), new Vector3(bx, by, 0.078f), 0.0052f, 0.0042f, 8, 0.0006f, LR2SpecialGunGeo.MatBrass);
            }

            // the feed gate on the upper left of the housing (hinge along its right edge), rounds under it
            var gate = new LR2SpecialGunGeo();
            gate.AddBeveledBox("FeedGatePlate", new Vector3(-0.024f, 0.002f, 0f), new Vector3(0.048f, 0.005f, 0.092f), 0.0015f, LR2SpecialGunGeo.MatAlloy);
            gate.AddBeveledBox("FeedGateLip", new Vector3(-0.046f, 0.005f, 0f), new Vector3(0.006f, 0.010f, 0.056f), 0.0015f, LR2SpecialGunGeo.MatAccent);
            gate.AddCylinder("FeedGateHinge", new Vector3(0f, 0f, -0.048f), new Vector3(0f, 0f, 0.048f), 0.0042f, 0.0042f, 8, 0.0006f, LR2SpecialGunGeo.MatGunmetal);
            g.AddBeveledBox("FeedTray", new Vector3(-0.030f, boreY + 0.032f, 0.020f), new Vector3(0.044f, 0.012f, 0.090f), 0.001f, LR2SpecialGunGeo.MatSoot);
            for (int i = 0; i < 3; i++)
                g.AddCylinder($"TrayRound_{i}", new Vector3(-0.043f + i * 0.0125f, boreY + 0.0400f, -0.010f), new Vector3(-0.043f + i * 0.0125f, boreY + 0.0400f, 0.050f), 0.0045f, 0.0036f, 8, 0.0006f, LR2SpecialGunGeo.MatBrass);

            // Forward blast shield, heat rails, ejection chute, side rail
            g.AddTube("BlastShield", new Vector3(0f, boreY, 0.145f), new Vector3(0f, boreY, 0.163f), 0.044f, 0.038f, 24, LR2SpecialGunGeo.MatSoot);
            g.AddBeveledBox("EjectionChute", new Vector3(-0.072f, boreY - 0.012f, 0.048f), new Vector3(0.028f, 0.042f, 0.074f), 0.003f, LR2SpecialGunGeo.MatGunmetal);

            // Power & control cables with ferrules
            g.AddCable("MotorPowerCable", new[]
            {
                new Vector3(-0.048f, boreY - 0.056f, -0.150f),
                new Vector3(-0.072f, boreY - 0.042f, -0.175f),
                new Vector3(-0.062f, boreY - 0.010f, -0.188f),
                new Vector3(-0.040f, boreY, -0.182f),
            }, 0.0046f, 8, LR2SpecialGunGeo.MatRubber, LR2SpecialGunGeo.MatCopper);

            g.AddCable("TriggerControlCable", new[]
            {
                new Vector3(-0.020f, boreY + 0.042f, -0.155f),
                new Vector3(-0.058f, boreY + 0.036f, -0.125f),
                new Vector3(-0.064f, boreY + 0.010f, -0.078f),
                new Vector3(-0.052f, boreY, -0.040f),
            }, 0.0032f, 8, LR2SpecialGunGeo.MatRubber, LR2SpecialGunGeo.MatAlloy);

            // 10 flanged hex bolts
            for (int i = 0; i < 5; i++)
            {
                float z = -0.020f + i * 0.038f;
                g.AddHexBolt($"HousingBoltL_{i}", new Vector3(-0.046f, boreY + 0.012f, z), Vector3.left, 0.0032f, 0.003f, LR2SpecialGunGeo.MatAlloy);
                g.AddHexBolt($"HousingBoltR_{i}", new Vector3(0.046f, boreY + 0.012f, z), Vector3.right, 0.0032f, 0.003f, LR2SpecialGunGeo.MatAlloy);
            }

            // Moving RotatingBarrels sub-mesh (origin at (0, boreY, 0.145) so local Z spin rotates cleanly)
            const float clusterR = 0.047f;
            const float barrelLen = 0.600f;
            m.AddCylinder("RotorSpindle", new Vector3(0f, 0f, -0.020f), new Vector3(0f, 0f, barrelLen - 0.030f), 0.014f, 0.012f, 12, 0.001f, LR2SpecialGunGeo.MatAlloy);
            m.AddCylinder("RotorClampRear", new Vector3(0f, 0f, 0.005f), new Vector3(0f, 0f, 0.028f), 0.060f, 0.060f, 24, 0.002f, LR2SpecialGunGeo.MatSoot);
            // thin open rings, not discs: the barrels are seen through them and are seen to go round
            m.AddTube("RotorClampMid", new Vector3(0f, 0f, 0.292f), new Vector3(0f, 0f, 0.304f), 0.060f, 0.052f, 24, LR2SpecialGunGeo.MatSoot);
            m.AddTube("MuzzleStabilizer", new Vector3(0f, 0f, 0.556f), new Vector3(0f, 0f, 0.576f), 0.062f, 0.052f, 24, LR2SpecialGunGeo.MatGunmetal);

            for (int i = 0; i < 6; i++)
            {
                float a = i * 60f * Mathf.Deg2Rad;
                Vector3 off = new Vector3(Mathf.Cos(a) * clusterR, Mathf.Sin(a) * clusterR, 0f);
                m.AddCylinder($"Barrel_{i}", off, off + new Vector3(0f, 0f, barrelLen), 0.0122f, 0.0112f, 14, 0.001f, LR2SpecialGunGeo.MatGunmetal);
                // two of the six carry a brass band: the turning reads from behind
                if (i % 3 == 0) m.AddTube($"BarrelBand_{i}", off + new Vector3(0f, 0f, 0.340f), off + new Vector3(0f, 0f, 0.385f), 0.0136f, 0.0120f, 14, LR2SpecialGunGeo.MatBrass);
                m.AddTube($"MuzzleCrown_{i}", off + new Vector3(0f, 0f, barrelLen - 0.012f), off + new Vector3(0f, 0f, barrelLen + 0.010f), 0.0128f, 0.0064f, 12, LR2SpecialGunGeo.MatAlloy);
                e.AddTube($"BarrelHotTip_{i}", off + new Vector3(0f, 0f, 0.390f), off + new Vector3(0f, 0f, barrelLen), 0.0123f, 0.0100f, 12, LR2SpecialGunGeo.MatEmissiveAmber);
            }
            for (int i = 0; i < 3; i++)
            {
                float a = (i * 120f + 30f) * Mathf.Deg2Rad;
                Vector3 off = new Vector3(Mathf.Cos(a) * 0.022f, Mathf.Sin(a) * 0.022f, 0f);
                m.AddCylinder($"TorqueTieRod_{i}", off + new Vector3(0f, 0f, 0.020f), off + new Vector3(0f, 0f, 0.510f), 0.0042f, 0.0042f, 8, 0f, LR2SpecialGunGeo.MatCopper);
            }

            var built = new BuiltGun
            {
                kind = SpecialWeaponKind.Gatling,
                bodyMesh = g.ToMesh("LR2_MillstoneMG6_Body", out var bodySlots),
                bodyMatSlots = bodySlots,
                movingMesh = m.ToMesh("LR2_MillstoneMG6_Barrels", out var movSlots),
                movingMatSlots = movSlots,
                movingOffset = new Vector3(0f, boreY, 0.145f),
                emissiveMesh = e.ToMesh("LR2_MillstoneMG6_Heat", out var emSlots),
                emissiveMatSlots = emSlots,
                magMesh = mag.ToMesh("LR2_MillstoneMG6_AmmoDrum", out var magSlots),
                magMatSlots = magSlots,
                partCount = g.PartCount + m.PartCount,
                gripPoint = new Vector3(0f, boreY + 0.020f, -0.180f),
                triggerPoint = new Vector3(0f, boreY + 0.006f, -0.145f),
                foreEndPoint = new Vector3(-0.102f, boreY + 0.038f, 0.045f),
                sightPoint = new Vector3(0f, boreY + 0.175f, -0.160f),
                muzzle = new Vector3(0f, boreY + clusterR, 0.145f + barrelLen + 0.02f),
                ejectionPort = new Vector3(-0.088f, boreY - 0.012f, 0.048f),
                laserEmitter = new Vector3(0f, boreY + 0.072f, 0.180f),
            };
            Add(built, "FeedGate", gate, new Vector3(-0.006f, boreY + 0.0475f, 0.020f));
            return built;
        }

        // ================================================================== 3. SPIRE KR-1 (Rail Rifle, ~36 parts)
        private static BuiltGun BuildRailRifle()
        {
            var g = new LR2SpecialGunGeo();
            var e = new LR2SpecialGunGeo();

            g.AddBeveledBox("BreechReceiver", new Vector3(0f, 0.016f, -0.040f), new Vector3(0.050f, 0.058f, 0.255f), 0.005f, LR2SpecialGunGeo.MatGunmetal);
            g.AddBeveledBox("StockBeam", new Vector3(0f, 0.010f, -0.250f), new Vector3(0.032f, 0.042f, 0.195f), 0.004f, LR2SpecialGunGeo.MatPolymer);
            g.AddBeveledBox("CheekPad", new Vector3(0f, 0.036f, -0.240f), new Vector3(0.038f, 0.014f, 0.125f), 0.004f, LR2SpecialGunGeo.MatRubber);
            g.AddBeveledBox("ButtPad", new Vector3(0f, -0.006f, -0.352f), new Vector3(0.042f, 0.126f, 0.016f), 0.004f, LR2SpecialGunGeo.MatRubber);
            g.AddCylinder("StockMonopod", new Vector3(0f, -0.016f, -0.310f), new Vector3(0f, -0.072f, -0.310f), 0.008f, 0.007f, 10, 0.001f, LR2SpecialGunGeo.MatAlloy);

            Vector2[] grip = { new Vector2(-0.088f, -0.016f), new Vector2(-0.052f, -0.016f), new Vector2(-0.078f, -0.116f), new Vector2(-0.116f, -0.114f) };
            g.AddBeveledProfile("PistolGrip", grip, 0, -0.016f, 0.016f, 0.004f, LR2SpecialGunGeo.MatPolymer);
            g.AddTrigger("Trigger", new Vector3(0f, -0.022f, -0.035f), 0.026f, 0.007f, LR2SpecialGunGeo.MatAlloy);

            // a flat box of slugs under the receiver, where the hand of the reload takes it
            var mag = new LR2SpecialGunGeo();
            g.AddBeveledBox("SlugWell", new Vector3(0f, -0.022f, 0.012f), new Vector3(0.046f, 0.022f, 0.112f), 0.003f, LR2SpecialGunGeo.MatGunmetal);
            mag.AddBeveledBox("SlugBox", new Vector3(0f, -0.066f, 0.012f), new Vector3(0.036f, 0.080f, 0.096f), 0.004f, LR2SpecialGunGeo.MatPolymer);
            mag.AddBeveledBox("SlugBoxFoot", new Vector3(0f, -0.108f, 0.012f), new Vector3(0.041f, 0.010f, 0.102f), 0.0025f, LR2SpecialGunGeo.MatAlloy);
            mag.AddVentArray("SlugRib", new Vector3(0f, -0.050f, 0.012f), new Vector3(0f, -0.016f, 0f), 3, new Vector3(0.039f, 0.005f, 0.080f), 0f, LR2SpecialGunGeo.MatGunmetal);
            mag.AddBeveledBox("SlugWindowL", new Vector3(-0.0185f, -0.066f, 0.046f), new Vector3(0.003f, 0.056f, 0.010f), 0.0005f, LR2SpecialGunGeo.MatEmissiveAmber);
            mag.AddBeveledBox("SlugWindowR", new Vector3(0.0185f, -0.066f, 0.046f), new Vector3(0.003f, 0.056f, 0.010f), 0.0005f, LR2SpecialGunGeo.MatEmissiveAmber);

            // Twin parallel magnetic accelerator rails with open air gap
            g.AddBeveledBox("AccelRailTop", new Vector3(0f, 0.036f, 0.370f), new Vector3(0.022f, 0.018f, 0.590f), 0.003f, LR2SpecialGunGeo.MatAlloy);
            g.AddBeveledBox("AccelRailBot", new Vector3(0f, -0.004f, 0.370f), new Vector3(0.022f, 0.018f, 0.590f), 0.003f, LR2SpecialGunGeo.MatAlloy);
            for (int i = 0; i < 6; i++)
            {
                float z = 0.125f + i * 0.092f;
                g.AddBeveledBox($"CoilBridge_{i}", new Vector3(0f, 0.016f, z), new Vector3(0.048f, 0.054f, 0.018f), 0.003f, LR2SpecialGunGeo.MatCopper);
                e.AddBeveledBox($"CoilGlow_{i}", new Vector3(0f, 0.016f, z), new Vector3(0.012f, 0.026f, 0.022f), 0.001f, LR2SpecialGunGeo.MatEmissiveAmber);
            }

            g.AddPicatinnyRail("TopRail", -0.140f, 0.210f, 0.052f, LR2SpecialGunGeo.MatGunmetal);
            const float sightY = 0.108f;
            g.AddBeveledBox("OpticPostRear", new Vector3(0f, 0.071f, -0.040f), new Vector3(0.012f, 0.030f, 0.010f), 0.0015f, LR2SpecialGunGeo.MatSoot);
            g.AddBeveledBox("OpticPostFront", new Vector3(0f, 0.071f, 0.038f), new Vector3(0.012f, 0.030f, 0.010f), 0.0015f, LR2SpecialGunGeo.MatSoot);
            g.AddTube("OpticHood", new Vector3(0f, sightY, -0.040f), new Vector3(0f, sightY, 0.038f), 0.0225f, 0.0200f, 32, LR2SpecialGunGeo.MatRubber);
            g.AddTube("OpticRingRear", new Vector3(0f, sightY, -0.046f), new Vector3(0f, sightY, -0.034f), 0.0245f, 0.0212f, 32, LR2SpecialGunGeo.MatSoot);
            g.AddTube("OpticRingFront", new Vector3(0f, sightY, 0.032f), new Vector3(0f, sightY, 0.044f), 0.0245f, 0.0212f, 32, LR2SpecialGunGeo.MatSoot);
            // the reticle: four hairlines that stop short of the middle, and a small lit point (a bevel of nought drops the end faces)
            for (int i = 0; i < 4; i++)
            {
                Vector3 d = Quaternion.Euler(0f, 0f, i * 90f) * Vector3.right;
                Vector3 size = i % 2 == 0 ? new Vector3(0.0130f, 0.0017f, 0.0004f) : new Vector3(0.0017f, 0.0130f, 0.0004f);
                g.AddBeveledBox($"Reticle_{i}", new Vector3(0f, sightY, 0.034f) + d * 0.0122f, size, 0.0001f, LR2SpecialGunGeo.MatRubber);
            }
            g.AddBeveledBox("ReticlePoint", new Vector3(0f, sightY, 0.034f), new Vector3(0.0018f, 0.0018f, 0.0004f), 0.0001f, LR2SpecialGunGeo.MatEmissiveAmber);
            // the charge mark: three bars under the point, lit with the coils as the charge builds
            for (int i = 0; i < 3; i++)
                e.AddBeveledBox($"ChargeTick_{i}", new Vector3(0f, sightY - 0.0050f - i * 0.0028f, 0.034f), new Vector3(0.0060f - i * 0.0012f, 0.0009f, 0.0004f), 0.0001f, LR2SpecialGunGeo.MatEmissiveAmber);
            g.AddBeveledBox("SideBatterySpine", new Vector3(-0.034f, 0.008f, -0.005f), new Vector3(0.020f, 0.042f, 0.165f), 0.003f, LR2SpecialGunGeo.MatPolymer);
            g.AddBeveledBox("MuzzleVaneL", new Vector3(-0.024f, 0.006f, 0.655f), new Vector3(0.008f, 0.040f, 0.042f), 0.0015f, LR2SpecialGunGeo.MatGunmetal);
            g.AddBeveledBox("MuzzleVaneR", new Vector3(0.024f, 0.006f, 0.655f), new Vector3(0.008f, 0.040f, 0.042f), 0.0015f, LR2SpecialGunGeo.MatGunmetal);

            // the left flank, which the eye sees from the hip: a bolted side plate, a worn stripe, three charge lamps, cooling slots
            g.AddBeveledBox("SidePlate", new Vector3(-0.027f, 0.030f, 0.010f), new Vector3(0.006f, 0.026f, 0.150f), 0.0015f, LR2SpecialGunGeo.MatAlloy);
            g.AddBeveledBox("WarnStripe", new Vector3(-0.030f, 0.030f, 0.068f), new Vector3(0.003f, 0.027f, 0.012f), 0.0005f, LR2SpecialGunGeo.MatAccent);
            for (int i = 0; i < 3; i++)
                e.AddBeveledBox($"ChargeLamp_{i}", new Vector3(-0.0312f, 0.032f, -0.035f + i * 0.014f), new Vector3(0.002f, 0.006f, 0.008f), 0.0004f, LR2SpecialGunGeo.MatEmissiveAmber);
            for (int i = 0; i < 4; i++)
                g.AddBeveledBox($"PlateScrew_{i}", new Vector3(-0.0305f, i % 2 == 0 ? 0.040f : 0.020f, i < 2 ? -0.056f : 0.048f), new Vector3(0.003f, 0.006f, 0.006f), 0.001f, LR2SpecialGunGeo.MatGunmetal);
            // side plates along the rails and a housing round every coil: the front reads as one heavy body, not as a ladder
            for (int side = -1; side <= 1; side += 2)
            {
                g.AddBeveledBox($"RailPlate_{side}", new Vector3(side * 0.027f, 0.005f, 0.352f), new Vector3(0.007f, 0.040f, 0.500f), 0.002f, LR2SpecialGunGeo.MatSoot);
                g.AddBeveledBox($"RailPlateLip_{side}", new Vector3(side * 0.030f, -0.014f, 0.352f), new Vector3(0.006f, 0.006f, 0.480f), 0.0015f, LR2SpecialGunGeo.MatAlloy);
                for (int i = 0; i < 5; i++)
                    g.AddBeveledBox($"CoilHousing_{side}_{i}", new Vector3(side * 0.033f, 0.012f, 0.171f + i * 0.092f), new Vector3(0.010f, 0.034f, 0.048f), 0.003f, LR2SpecialGunGeo.MatGunmetal);
            }
            // the charging lever on the right side runs back in its slot; the right hand pulls it
            var lever = new LR2SpecialGunGeo();
            lever.AddBeveledBox("ChargeSlide", new Vector3(0.0015f, 0f, 0f), new Vector3(0.005f, 0.013f, 0.030f), 0.0012f, LR2SpecialGunGeo.MatAlloy);
            lever.AddCylinder("ChargeArm", new Vector3(0.002f, 0f, 0f), new Vector3(0.030f, 0.003f, -0.002f), 0.0052f, 0.0048f, 10, 0.0006f, LR2SpecialGunGeo.MatAlloy);
            lever.AddCylinder("ChargeGrip", new Vector3(0.026f, 0.003f, -0.002f), new Vector3(0.056f, 0.006f, -0.004f), 0.0085f, 0.0095f, 12, 0.002f, LR2SpecialGunGeo.MatAccent);
            g.AddBeveledBox("ChargeSlot", new Vector3(0.0262f, 0.012f, 0.020f), new Vector3(0.002f, 0.009f, 0.150f), 0.0005f, LR2SpecialGunGeo.MatRubber);
            g.AddCylinder("BreechKnob", new Vector3(-0.026f, 0.012f, -0.100f), new Vector3(-0.042f, 0.012f, -0.100f), 0.010f, 0.010f, 12, 0.0015f, LR2SpecialGunGeo.MatAlloy);

            g.AddCable("RailCableL", new[] { new Vector3(-0.034f, -0.010f, 0.070f), new Vector3(-0.046f, -0.012f, 0.115f), new Vector3(-0.024f, 0.002f, 0.140f) }, 0.0042f, 8, LR2SpecialGunGeo.MatRubber, LR2SpecialGunGeo.MatCopper);
            g.AddCable("RailCableR", new[] { new Vector3(0.026f, -0.010f, 0.040f), new Vector3(0.042f, -0.008f, 0.095f), new Vector3(0.024f, 0.010f, 0.140f) }, 0.0042f, 8, LR2SpecialGunGeo.MatRubber, LR2SpecialGunGeo.MatCopper);

            for (int i = 0; i < 4; i++)
            {
                float z = -0.110f + i * 0.065f;
                g.AddHexBolt($"RailBoltL_{i}", new Vector3(-0.026f, 0.032f, z), Vector3.left, 0.0028f, 0.0025f, LR2SpecialGunGeo.MatAlloy);
                g.AddHexBolt($"RailBoltR_{i}", new Vector3(0.026f, 0.032f, z), Vector3.right, 0.0028f, 0.0025f, LR2SpecialGunGeo.MatAlloy);
            }

            var built = new BuiltGun
            {
                kind = SpecialWeaponKind.RailRifle,
                bodyMesh = g.ToMesh("LR2_SpireKR1_Body", out var bodySlots),
                bodyMatSlots = bodySlots,
                emissiveMesh = e.ToMesh("LR2_SpireKR1_Coils", out var emSlots),
                emissiveMatSlots = emSlots,
                magMesh = mag.ToMesh("LR2_SpireKR1_Slugs", out var magSlots),
                magMatSlots = magSlots,
                partCount = g.PartCount + e.PartCount,
                gripPoint = new Vector3(0f, -0.048f, -0.082f),
                triggerPoint = new Vector3(0f, -0.030f, -0.035f),
                foreEndPoint = new Vector3(0f, -0.016f, 0.210f),
                sightPoint = new Vector3(0f, 0.108f, -0.235f),
                muzzle = new Vector3(0f, 0.016f, 0.680f),
                ejectionPort = new Vector3(0.028f, 0.022f, -0.020f),
                laserEmitter = new Vector3(0f, 0.016f, 0.680f),
            };
            Add(built, "ChargeLever", lever, new Vector3(0.0262f, 0.012f, 0.078f));
            return built;
        }

        // ================================================================== 4. DRUMMER GL-6 (Grenade Launcher, ~34 parts)
        private static BuiltGun BuildGrenadeLauncher()
        {
            var g = new LR2SpecialGunGeo();
            var m = new LR2SpecialGunGeo(); // DrumCylinder (rotates 60 deg per shot)

            g.AddBeveledBox("TopFrame", new Vector3(0f, 0.054f, 0.055f), new Vector3(0.026f, 0.020f, 0.210f), 0.003f, LR2SpecialGunGeo.MatGunmetal);
            g.AddBeveledBox("RearYoke", new Vector3(0f, -0.004f, -0.052f), new Vector3(0.058f, 0.118f, 0.028f), 0.004f, LR2SpecialGunGeo.MatGunmetal);
            g.AddBeveledBox("FrontYoke", new Vector3(0f, -0.004f, 0.155f), new Vector3(0.058f, 0.118f, 0.024f), 0.004f, LR2SpecialGunGeo.MatGunmetal);
            g.AddTube("WideBoreBarrel", new Vector3(0f, 0.024f, 0.155f), new Vector3(0f, 0.024f, 0.435f), 0.028f, 0.021f, 18, LR2SpecialGunGeo.MatGunmetal);
            g.AddCylinder("BarrelCollar", new Vector3(0f, 0.024f, 0.340f), new Vector3(0f, 0.024f, 0.365f), 0.032f, 0.032f, 16, 0.002f, LR2SpecialGunGeo.MatAlloy);
            // a ladder sight: a thin blade whose tip is the aim, two slim uprights, and range bars below
            g.AddBeveledBox("SightBlade", new Vector3(0f, 0.081f, 0.125f), new Vector3(0.0016f, 0.014f, 0.003f), 0.0003f, LR2SpecialGunGeo.MatSoot);
            g.AddBeveledBox("SightBladeTip", new Vector3(0f, 0.0872f, 0.124f), new Vector3(0.0022f, 0.0018f, 0.002f), 0.0002f, LR2SpecialGunGeo.MatAccent);
            for (int side = -1; side <= 1; side += 2)
                g.AddBeveledBox($"LadderUpright_{side}", new Vector3(side * 0.0085f, 0.079f, 0.125f), new Vector3(0.0016f, 0.026f, 0.003f), 0.0003f, LR2SpecialGunGeo.MatSoot);
            for (int i = 0; i < 3; i++)
                g.AddBeveledBox($"LadderBar_{i}", new Vector3(0f, 0.068f + i * 0.0062f, 0.125f), new Vector3(0.0170f, 0.0010f, 0.002f), 0.0002f, LR2SpecialGunGeo.MatSoot);

            // Stock & grips
            g.AddBeveledBox("StockStrutTop", new Vector3(0f, 0.022f, -0.175f), new Vector3(0.018f, 0.014f, 0.240f), 0.0025f, LR2SpecialGunGeo.MatAlloy);
            g.AddBeveledBox("StockStrutBot", new Vector3(0f, -0.026f, -0.175f), new Vector3(0.018f, 0.014f, 0.240f), 0.0025f, LR2SpecialGunGeo.MatAlloy);
            g.AddBeveledBox("StockPad", new Vector3(0f, -0.004f, -0.300f), new Vector3(0.038f, 0.118f, 0.018f), 0.004f, LR2SpecialGunGeo.MatRubber);
            Vector2[] grip = { new Vector2(-0.078f, -0.026f), new Vector2(-0.044f, -0.026f), new Vector2(-0.068f, -0.126f), new Vector2(-0.106f, -0.124f) };
            g.AddBeveledProfile("PistolGrip", grip, 0, -0.015f, 0.015f, 0.004f, LR2SpecialGunGeo.MatPolymer);
            g.AddTrigger("Trigger", new Vector3(0f, -0.030f, -0.025f), 0.026f, 0.008f, LR2SpecialGunGeo.MatAlloy);
            // clamped round the barrel, where the donor's support hand is, clear of the front yoke
            g.AddTube("ForegripClamp", new Vector3(0f, 0.024f, 0.184f), new Vector3(0f, 0.024f, 0.210f), 0.033f, 0.027f, 18, LR2SpecialGunGeo.MatAlloy);
            g.AddCylinder("VerticalForegrip", new Vector3(0f, -0.006f, 0.197f), new Vector3(0f, -0.114f, 0.197f), 0.016f, 0.015f, 12, 0.002f, LR2SpecialGunGeo.MatRubber);

            // Rotating 6-chamber drum (origin at drum center (0, -0.004, 0.055)); its grenades in two halves of three
            var near = new LR2SpecialGunGeo();
            var far = new LR2SpecialGunGeo();
            m.AddCylinder("DrumAxle", new Vector3(0f, 0f, -0.090f), new Vector3(0f, 0f, 0.0875f), 0.012f, 0.012f, 12, 0.001f, LR2SpecialGunGeo.MatAlloy);
            m.AddCylinder("DrumHub", new Vector3(0f, 0f, -0.0925f), new Vector3(0f, 0f, -0.076f), 0.020f, 0.020f, 8, 0.002f, LR2SpecialGunGeo.MatAccent);
            for (int i = 0; i < 6; i++)
            {
                float a = (i * 60f) * Mathf.Deg2Rad;
                Vector3 off = new Vector3(Mathf.Cos(a) * 0.044f, Mathf.Sin(a) * 0.044f, 0f);
                // an open chamber: a deep steel mouth, dark inside. The grenade in it is a piece of its own
                m.AddTube($"MouthRing_{i}", off + new Vector3(0f, 0f, -0.0915f), off + new Vector3(0f, 0f, -0.066f), 0.0225f, 0.0178f, 18, LR2SpecialGunGeo.MatAlloy);
                m.AddCylinder($"ChamberDark_{i}", off + new Vector3(0f, 0f, -0.070f), off + new Vector3(0f, 0f, -0.066f), 0.0182f, 0.0182f, 14, 0f, LR2SpecialGunGeo.MatRubber);
                Round(i < 3 ? near : far, off);
                float b = (i * 60f + 30f) * Mathf.Deg2Rad;
                Vector3 rib = new Vector3(Mathf.Cos(b) * 0.064f, Mathf.Sin(b) * 0.064f, 0f);
                m.AddCylinder($"DrumRib_{i}", rib + new Vector3(0f, 0f, -0.070f), rib + new Vector3(0f, 0f, 0.070f), 0.0055f, 0.0055f, 8, 0.001f, LR2SpecialGunGeo.MatAlloy);
            }
            m.AddCylinder("DrumRearDisk", new Vector3(0f, 0f, -0.077f), new Vector3(0f, 0f, -0.066f), 0.068f, 0.068f, 24, 0.002f, LR2SpecialGunGeo.MatGunmetal);
            m.AddCylinder("DrumFrontDisk", new Vector3(0f, 0f, 0.068f), new Vector3(0f, 0f, 0.085f), 0.068f, 0.068f, 18, 0.002f, LR2SpecialGunGeo.MatGunmetal);
            for (int i = 0; i < 6; i++)
            {
                float a = i * 60f * Mathf.Deg2Rad;
                Vector3 off = new Vector3(Mathf.Cos(a) * 0.044f, Mathf.Sin(a) * 0.044f, 0f);
                m.AddCylinder($"ChamberTube_{i}", off + new Vector3(0f, 0f, -0.0655f), off + new Vector3(0f, 0f, 0.072f), 0.023f, 0.023f, 12, 0.002f, LR2SpecialGunGeo.MatGunmetal);
                m.AddCylinder($"ShellCap_{i}", off + new Vector3(0f, 0f, 0.058f), off + new Vector3(0f, 0f, 0.070f), 0.018f, 0.014f, 12, 0.001f, LR2SpecialGunGeo.MatAccent);
            }

            for (int i = 0; i < 4; i++)
            {
                float z = i < 2 ? -0.045f : 0.155f;
                float y = (i % 2 == 0) ? 0.036f : -0.036f;
                g.AddHexBolt($"FrameBoltL_{i}", new Vector3(-0.030f, y, z), Vector3.left, 0.003f, 0.0028f, LR2SpecialGunGeo.MatAlloy);
                g.AddHexBolt($"FrameBoltR_{i}", new Vector3(0.030f, y, z), Vector3.right, 0.003f, 0.0028f, LR2SpecialGunGeo.MatAlloy);
            }

            // the drum hangs on a crane: it swings out to the left about a pin under the frame
            var crane = new LR2SpecialGunGeo();
            crane.AddCylinder("CranePin", new Vector3(0f, 0f, -0.0365f), new Vector3(0f, 0f, 0.1425f), 0.0055f, 0.0055f, 10, 0.0008f, LR2SpecialGunGeo.MatAlloy);
            crane.AddBeveledProfile("CraneArm", new[] { new Vector2(-0.008f, 0.004f), new Vector2(0.006f, -0.007f), new Vector2(0.044f, 0.046f), new Vector2(0.041f, 0.063f), new Vector2(0.026f, 0.063f) }, 2, 0.1400f, 0.1428f, 0.0005f, LR2SpecialGunGeo.MatAlloy);
            crane.AddBeveledBox("CraneThumb", new Vector3(-0.006f, 0.004f, -0.026f), new Vector3(0.012f, 0.016f, 0.018f), 0.002f, LR2SpecialGunGeo.MatAccent);

            // an empty case, as it falls out; the frames that hold three and six grenades by their rims, with a grip across
            var spent = new LR2SpecialGunGeo();
            spent.AddTube("SpentCase", new Vector3(0f, 0f, -0.088f), new Vector3(0f, 0f, -0.038f), 0.0172f, 0.0155f, 16, LR2SpecialGunGeo.MatBrass);
            spent.AddCylinder("SpentBase", new Vector3(0f, 0f, -0.0915f), new Vector3(0f, 0f, -0.086f), 0.0185f, 0.0185f, 16, 0.0008f, LR2SpecialGunGeo.MatBrass);
            spent.AddCylinder("SpentPrimer", new Vector3(0f, 0f, -0.0925f), new Vector3(0f, 0f, -0.089f), 0.0055f, 0.0055f, 10, 0.0004f, LR2SpecialGunGeo.MatRubber);
            LR2SpecialGunGeo Loader(int count, Vector3 middle)
            {
                var l = new LR2SpecialGunGeo();
                for (int i = 0; i < count; i++)
                {
                    float a = i * 60f * Mathf.Deg2Rad;
                    Vector3 off = new Vector3(Mathf.Cos(a) * 0.044f, Mathf.Sin(a) * 0.044f, 0f);
                    l.AddTube($"LoaderRing_{i}", off + new Vector3(0f, 0f, -0.0985f), off + new Vector3(0f, 0f, -0.0885f), 0.0222f, 0.0188f, 16, LR2SpecialGunGeo.MatTan);
                    l.AddCylinder($"LoaderArm_{i}", new Vector3(middle.x, middle.y, -0.0965f), off + new Vector3(0f, 0f, -0.0965f), 0.007f, 0.006f, 8, 0.0006f, LR2SpecialGunGeo.MatTan);
                    l.AddCylinder($"LoaderSeat_{i}", off + new Vector3(0f, 0f, -0.0985f), off + new Vector3(0f, 0f, -0.0945f), 0.0110f, 0.0110f, 12, 0.0008f, LR2SpecialGunGeo.MatTan);
                }
                // upright once the drum is out: it has turned by 122 degrees then
                Vector3 up = new Vector3(Mathf.Cos(-32f * Mathf.Deg2Rad), Mathf.Sin(-32f * Mathf.Deg2Rad), 0f) * 0.046f, back = middle + new Vector3(0f, 0f, -0.146f);
                l.AddCylinder("LoaderStem", middle + new Vector3(0f, 0f, -0.144f), middle + new Vector3(0f, 0f, -0.094f), 0.0075f, 0.0095f, 10, 0.0008f, LR2SpecialGunGeo.MatTan);
                l.AddCylinder("LoaderGrip", back - up, back + up, 0.0105f, 0.0105f, 12, 0.003f, LR2SpecialGunGeo.MatRubber);
                return l;
            }

            var built = new BuiltGun
            {
                kind = SpecialWeaponKind.GrenadeLauncher,
                bodyMesh = g.ToMesh("LR2_DrummerGL6_Body", out var bodySlots),
                bodyMatSlots = bodySlots,
                movingMesh = m.ToMesh("LR2_DrummerGL6_Drum", out var movSlots),
                movingMatSlots = movSlots,
                movingOffset = new Vector3(0f, -0.004f, 0.055f),
                partCount = g.PartCount + m.PartCount,
                gripPoint = new Vector3(0f, -0.052f, -0.070f),
                triggerPoint = new Vector3(0f, -0.038f, -0.025f),
                foreEndPoint = new Vector3(0f, -0.070f, 0.197f),
                sightPoint = new Vector3(0f, 0.088f, -0.145f),
                muzzle = new Vector3(0f, 0.024f, 0.450f),
                ejectionPort = new Vector3(0.075f, 0.005f, 0.055f),
                laserEmitter = new Vector3(0f, 0.054f, 0.340f),
            };
            Add(built, "DrumCrane", crane, new Vector3(-0.034f, -0.058f, 0f));
            Add(built, "RoundsNear", near, Vector3.zero, onDrum: true);
            Add(built, "RoundsFar", far, Vector3.zero, onDrum: true);
            for (int i = 0; i < 6; i++)
                built.pieces.Add(new Piece { name = "Spent" + i, at = new Vector3(Mathf.Cos(i * 60f * Mathf.Deg2Rad) * 0.044f, Mathf.Sin(i * 60f * Mathf.Deg2Rad) * 0.044f, 0f), onDrum = true, spare = true });
            var shell = spent.ToMesh("LR2_GrenadeLauncher_Spent", out var shellSlots);
            foreach (var p in built.pieces) if (p.mesh == null) { p.mesh = shell; p.slots = shellSlots; }
            Add(built, "LoaderFull", Loader(6, Vector3.zero), Vector3.zero, onDrum: true, spare: true);
            Add(built, "LoaderHalf", Loader(3, new Vector3(Mathf.Cos(60f * Mathf.Deg2Rad), Mathf.Sin(60f * Mathf.Deg2Rad), 0f) * 0.022f), Vector3.zero, onDrum: true, spare: true);
            return built;
        }

        /// <summary>A 40 mm grenade lying in its chamber: base and case of brass, a dull body, a gold nose.</summary>
        private static void Round(LR2SpecialGunGeo g, Vector3 off)
        {
            g.AddCylinder("GrenadeBase", off + new Vector3(0f, 0f, -0.0910f), off + new Vector3(0f, 0f, -0.0850f), 0.0185f, 0.0185f, 16, 0.0008f, LR2SpecialGunGeo.MatBrass);
            g.AddCylinder("GrenadeCase", off + new Vector3(0f, 0f, -0.0850f), off + new Vector3(0f, 0f, -0.0400f), 0.0170f, 0.0170f, 16, 0f, LR2SpecialGunGeo.MatBrass);
            g.AddCylinder("GrenadePrimer", off + new Vector3(0f, 0f, -0.0922f), off + new Vector3(0f, 0f, -0.0890f), 0.0055f, 0.0055f, 10, 0.0004f, LR2SpecialGunGeo.MatRubber);
            g.AddCylinder("GrenadeBody", off + new Vector3(0f, 0f, -0.0400f), off + new Vector3(0f, 0f, -0.0120f), 0.0168f, 0.0160f, 16, 0.0006f, LR2SpecialGunGeo.MatPolymer);
            g.AddCylinder("GrenadeNose", off + new Vector3(0f, 0f, -0.0120f), off + new Vector3(0f, 0f, 0.0080f), 0.0160f, 0.0070f, 16, 0.0020f, LR2SpecialGunGeo.MatAccent);
        }

        // ================================================================== 5. SPARK-9 ARC (Short-Range Arc Gun, ~36 parts)
        private static BuiltGun BuildArcGun()
        {
            var g = new LR2SpecialGunGeo();
            var e = new LR2SpecialGunGeo();

            g.AddBeveledBox("ChassisCore", new Vector3(0f, 0.012f, 0.030f), new Vector3(0.052f, 0.064f, 0.285f), 0.006f, LR2SpecialGunGeo.MatPolymer);
            g.AddBeveledBox("TopShroud", new Vector3(0f, 0.044f, 0.075f), new Vector3(0.042f, 0.016f, 0.220f), 0.003f, LR2SpecialGunGeo.MatGunmetal);
            g.AddBeveledBox("RearButt", new Vector3(0f, 0.008f, -0.195f), new Vector3(0.032f, 0.078f, 0.165f), 0.005f, LR2SpecialGunGeo.MatPolymer);
            g.AddBeveledBox("RearPad", new Vector3(0f, 0.008f, -0.282f), new Vector3(0.036f, 0.092f, 0.012f), 0.003f, LR2SpecialGunGeo.MatRubber);
            g.AddPicatinnyRail("TopRail", -0.060f, 0.165f, 0.056f, LR2SpecialGunGeo.MatGunmetal);
            g.AddTube("RearIronRing", new Vector3(0f, 0.068f, -0.052f), new Vector3(0f, 0.068f, -0.047f), 0.0074f, 0.0063f, 32, LR2SpecialGunGeo.MatSoot);

            Vector2[] grip = { new Vector2(-0.068f, -0.022f), new Vector2(-0.034f, -0.022f), new Vector2(-0.058f, -0.118f), new Vector2(-0.098f, -0.115f) };
            g.AddBeveledProfile("PistolGrip", grip, 0, -0.015f, 0.015f, 0.004f, LR2SpecialGunGeo.MatRubber);
            g.AddTrigger("Trigger", new Vector3(0f, -0.028f, -0.014f), 0.024f, 0.007f, LR2SpecialGunGeo.MatAlloy);
            g.AddBeveledBox("ForegripShroud", new Vector3(0f, -0.030f, 0.145f), new Vector3(0.038f, 0.032f, 0.098f), 0.004f, LR2SpecialGunGeo.MatRubber);

            // the cell before the trigger: in the hand during a reload
            var mag = new LR2SpecialGunGeo();
            g.AddBeveledBox("CellWell", new Vector3(0f, -0.026f, 0.024f), new Vector3(0.042f, 0.020f, 0.060f), 0.003f, LR2SpecialGunGeo.MatGunmetal);
            mag.AddBeveledBox("ArcCell", new Vector3(0f, -0.078f, 0.024f), new Vector3(0.033f, 0.096f, 0.048f), 0.005f, LR2SpecialGunGeo.MatAlloy);
            mag.AddBeveledBox("ArcCellFoot", new Vector3(0f, -0.128f, 0.024f), new Vector3(0.038f, 0.012f, 0.054f), 0.003f, LR2SpecialGunGeo.MatRubber);
            for (int i = 0; i < 3; i++)
                mag.AddBeveledBox($"ArcCellBand_{i}", new Vector3(0f, -0.058f - i * 0.020f, 0.024f), new Vector3(0.0345f, 0.005f, 0.0495f), 0.0005f, LR2SpecialGunGeo.MatEmissiveCyan);

            for (int i = -1; i <= 1; i += 2)
                mag.AddCylinder($"ArcCellPole_{i}", new Vector3(0f, -0.032f, 0.024f + i * 0.013f), new Vector3(0f, -0.022f, 0.024f + i * 0.013f), 0.0060f, 0.0048f, 10, 0.0006f, LR2SpecialGunGeo.MatCopper);

            // the breaker on the left flank: it trips when the gun has run dry and is thrown again at the end of the reload
            var breaker = new LR2SpecialGunGeo();
            breaker.AddCylinder("BreakerHub", new Vector3(0.006f, 0f, 0f), new Vector3(-0.008f, 0f, 0f), 0.0085f, 0.0085f, 14, 0.001f, LR2SpecialGunGeo.MatGunmetal);
            breaker.AddBeveledBox("BreakerArm", new Vector3(-0.0055f, 0f, 0.026f), new Vector3(0.0045f, 0.010f, 0.052f), 0.001f, LR2SpecialGunGeo.MatCopper);
            breaker.AddCylinder("BreakerKnob", new Vector3(0f, 0f, 0.054f), new Vector3(-0.030f, 0f, 0.054f), 0.0080f, 0.0090f, 12, 0.002f, LR2SpecialGunGeo.MatAccent);
            g.AddBeveledBox("BreakerPlate", new Vector3(-0.0275f, 0.032f, 0.008f), new Vector3(0.004f, 0.030f, 0.086f), 0.001f, LR2SpecialGunGeo.MatAlloy);
            for (int i = -1; i <= 1; i += 2)
                g.AddBeveledBox($"BreakerJaw_{i}", new Vector3(-0.0325f, 0.032f + i * 0.0085f, 0.034f), new Vector3(0.008f, 0.004f, 0.012f), 0.0008f, LR2SpecialGunGeo.MatCopper);

            // Ribbed ceramic insulator rings + core discharge chamber
            g.AddCylinder("DischargeTube", new Vector3(0f, 0.016f, 0.170f), new Vector3(0f, 0.016f, 0.345f), 0.022f, 0.020f, 14, 0.002f, LR2SpecialGunGeo.MatGunmetal);
            for (int i = 0; i < 4; i++)
            {
                float z = 0.195f + i * 0.038f;
                g.AddCylinder($"CeramicRing_{i}", new Vector3(0f, 0.016f, z), new Vector3(0f, 0.016f, z + 0.018f), 0.030f, 0.030f, 16, 0.0025f, LR2SpecialGunGeo.MatAlloy);
            }

            // 3 copper-tipped arc prongs around recessed glowing plasma core
            e.AddCylinder("PlasmaCore", new Vector3(0f, 0.016f, 0.335f), new Vector3(0f, 0.016f, 0.365f), 0.015f, 0.012f, 14, 0f, LR2SpecialGunGeo.MatEmissiveCyan);
            for (int i = 0; i < 3; i++)
            {
                float a = (i * 120f + 90f) * Mathf.Deg2Rad;
                Vector3 off = new Vector3(Mathf.Cos(a) * 0.024f, Mathf.Sin(a) * 0.024f, 0f);
                g.AddBeveledBox($"ArcProngBase_{i}", new Vector3(0f, 0.016f, 0.365f) + off, new Vector3(0.010f, 0.010f, 0.056f), 0.0018f, LR2SpecialGunGeo.MatGunmetal);
                g.AddCylinder($"ArcProngTip_{i}", new Vector3(0f, 0.016f, 0.392f) + off, new Vector3(0f, 0.016f, 0.432f) + off * 0.65f, 0.0055f, 0.0022f, 8, 0f, LR2SpecialGunGeo.MatCopper);
            }

            // Twin HV capacitor tubes + emissive bands + looped HV cables
            g.AddCylinder("HVCapL", new Vector3(-0.036f, -0.006f, -0.010f), new Vector3(-0.036f, -0.006f, 0.140f), 0.014f, 0.014f, 12, 0.002f, LR2SpecialGunGeo.MatAlloy);
            g.AddCylinder("HVCapR", new Vector3(0.036f, -0.006f, -0.010f), new Vector3(0.036f, -0.006f, 0.140f), 0.014f, 0.014f, 12, 0.002f, LR2SpecialGunGeo.MatAlloy);
            e.AddCylinder("HVBandL", new Vector3(-0.036f, -0.006f, 0.055f), new Vector3(-0.036f, -0.006f, 0.090f), 0.0148f, 0.0148f, 12, 0f, LR2SpecialGunGeo.MatEmissiveCyan);
            e.AddCylinder("HVBandR", new Vector3(0.036f, -0.006f, 0.055f), new Vector3(0.036f, -0.006f, 0.090f), 0.0148f, 0.0148f, 12, 0f, LR2SpecialGunGeo.MatEmissiveCyan);

            g.AddCable("HVCableL", new[] { new Vector3(-0.036f, -0.006f, 0.140f), new Vector3(-0.054f, 0.012f, 0.185f), new Vector3(-0.026f, 0.016f, 0.225f) }, 0.0042f, 8, LR2SpecialGunGeo.MatRubber, LR2SpecialGunGeo.MatCopper);
            g.AddCable("HVCableR", new[] { new Vector3(0.036f, -0.006f, 0.140f), new Vector3(0.054f, 0.012f, 0.185f), new Vector3(0.026f, 0.016f, 0.225f) }, 0.0042f, 8, LR2SpecialGunGeo.MatRubber, LR2SpecialGunGeo.MatCopper);

            for (int i = 0; i < 3; i++)
            {
                float z = -0.045f + i * 0.072f;
                g.AddHexBolt($"ArcBoltL_{i}", new Vector3(-0.027f, 0.030f, z), Vector3.left, 0.0026f, 0.0025f, LR2SpecialGunGeo.MatAlloy);
                g.AddHexBolt($"ArcBoltR_{i}", new Vector3(0.027f, 0.030f, z), Vector3.right, 0.0026f, 0.0025f, LR2SpecialGunGeo.MatAlloy);
            }

            var built = new BuiltGun
            {
                kind = SpecialWeaponKind.ArcGun,
                bodyMesh = g.ToMesh("LR2_Spark9Arc_Body", out var bodySlots),
                bodyMatSlots = bodySlots,
                emissiveMesh = e.ToMesh("LR2_Spark9Arc_Emissive", out var emSlots),
                emissiveMatSlots = emSlots,
                magMesh = mag.ToMesh("LR2_Spark9Arc_Cell", out var magSlots),
                magMatSlots = magSlots,
                partCount = g.PartCount + e.PartCount,
                gripPoint = new Vector3(0f, -0.045f, -0.056f),
                triggerPoint = new Vector3(0f, -0.036f, -0.014f),
                foreEndPoint = new Vector3(0f, -0.030f, 0.145f),
                sightPoint = new Vector3(0f, 0.068f, -0.170f),
                muzzle = new Vector3(0f, 0.016f, 0.430f),
                ejectionPort = new Vector3(0.030f, 0.016f, 0.040f),
                laserEmitter = new Vector3(0f, 0.016f, 0.430f),
            };
            Add(built, "Breaker", breaker, new Vector3(-0.0320f, 0.032f, -0.022f));
            return built;
        }

        // ================================================================== 6. Weapon Pickup Case
        private static BuiltCase BuildPickupCase()
        {
            var b = new LR2SpecialGunGeo();
            var l = new LR2SpecialGunGeo();

            // Base frame / steel legs lifting case to convenient waist/knee height (0.42 m top lip)
            b.AddBeveledBox("StandFootFL", new Vector3(-0.42f, 0.03f, -0.18f), new Vector3(0.10f, 0.06f, 0.09f), 0.008f, LR2SpecialGunGeo.MatRubber);
            b.AddBeveledBox("StandFootFR", new Vector3(0.42f, 0.03f, -0.18f), new Vector3(0.10f, 0.06f, 0.09f), 0.008f, LR2SpecialGunGeo.MatRubber);
            b.AddBeveledBox("StandFootRL", new Vector3(-0.42f, 0.03f, 0.18f), new Vector3(0.10f, 0.06f, 0.09f), 0.008f, LR2SpecialGunGeo.MatRubber);
            b.AddBeveledBox("StandFootRR", new Vector3(0.42f, 0.03f, 0.18f), new Vector3(0.10f, 0.06f, 0.09f), 0.008f, LR2SpecialGunGeo.MatRubber);
            b.AddBeveledBox("StandFrame", new Vector3(0f, 0.12f, 0f), new Vector3(0.90f, 0.14f, 0.38f), 0.012f, LR2SpecialGunGeo.MatGunmetal);

            // Case tub (walls around hollow foam bed)
            b.AddBeveledBox("CaseFloor", new Vector3(0f, 0.22f, 0f), new Vector3(0.98f, 0.06f, 0.46f), 0.010f, LR2SpecialGunGeo.MatPolymer);
            b.AddBeveledBox("CaseWallFront", new Vector3(0f, 0.32f, -0.21f), new Vector3(0.98f, 0.18f, 0.04f), 0.008f, LR2SpecialGunGeo.MatPolymer);
            b.AddBeveledBox("CaseWallBack", new Vector3(0f, 0.32f, 0.21f), new Vector3(0.98f, 0.18f, 0.04f), 0.008f, LR2SpecialGunGeo.MatPolymer);
            b.AddBeveledBox("CaseWallLeft", new Vector3(-0.47f, 0.32f, 0f), new Vector3(0.04f, 0.18f, 0.42f), 0.008f, LR2SpecialGunGeo.MatPolymer);
            b.AddBeveledBox("CaseWallRight", new Vector3(0.47f, 0.32f, 0f), new Vector3(0.04f, 0.18f, 0.42f), 0.008f, LR2SpecialGunGeo.MatPolymer);
            b.AddBeveledBox("FoamBed", new Vector3(0f, 0.265f, 0f), new Vector3(0.88f, 0.045f, 0.36f), 0.006f, LR2SpecialGunGeo.MatRubber);
            b.AddBeveledBox("CradleL", new Vector3(-0.22f, 0.31f, 0f), new Vector3(0.05f, 0.06f, 0.18f), 0.006f, LR2SpecialGunGeo.MatRubber);
            b.AddBeveledBox("CradleR", new Vector3(0.22f, 0.31f, 0f), new Vector3(0.05f, 0.06f, 0.18f), 0.006f, LR2SpecialGunGeo.MatRubber);

            // Corner bumpers, latches, handles
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    b.AddBeveledBox($"Corner_{sx}_{sz}", new Vector3(sx * 0.485f, 0.32f, sz * 0.225f), new Vector3(0.055f, 0.20f, 0.055f), 0.008f, LR2SpecialGunGeo.MatAccent);
            b.AddBeveledBox("FrontLatchL", new Vector3(-0.26f, 0.38f, -0.238f), new Vector3(0.075f, 0.07f, 0.024f), 0.004f, LR2SpecialGunGeo.MatAlloy);
            b.AddBeveledBox("FrontLatchR", new Vector3(0.26f, 0.38f, -0.238f), new Vector3(0.075f, 0.07f, 0.024f), 0.004f, LR2SpecialGunGeo.MatAlloy);
            b.AddCylinder("SideHandleL", new Vector3(-0.51f, 0.32f, -0.09f), new Vector3(-0.51f, 0.32f, 0.09f), 0.012f, 0.012f, 10, 0.002f, LR2SpecialGunGeo.MatAlloy);
            b.AddCylinder("SideHandleR", new Vector3(0.51f, 0.32f, -0.09f), new Vector3(0.51f, 0.32f, 0.09f), 0.012f, 0.012f, 10, 0.002f, LR2SpecialGunGeo.MatAlloy);

            // Hinged lid (local origin at rear hinge line (0, 0.41, 0.22))
            l.AddBeveledBox("LidShell", new Vector3(0f, 0.036f, -0.22f), new Vector3(0.98f, 0.072f, 0.46f), 0.012f, LR2SpecialGunGeo.MatPolymer);
            l.AddBeveledBox("LidRibA", new Vector3(-0.28f, 0.078f, -0.22f), new Vector3(0.08f, 0.016f, 0.38f), 0.004f, LR2SpecialGunGeo.MatGunmetal);
            l.AddBeveledBox("LidRibB", new Vector3(0f, 0.078f, -0.22f), new Vector3(0.08f, 0.016f, 0.38f), 0.004f, LR2SpecialGunGeo.MatGunmetal);
            l.AddBeveledBox("LidRibC", new Vector3(0.28f, 0.078f, -0.22f), new Vector3(0.08f, 0.016f, 0.38f), 0.004f, LR2SpecialGunGeo.MatGunmetal);
            l.AddBeveledBox("LidAccentStripe", new Vector3(0f, 0.076f, -0.40f), new Vector3(0.76f, 0.010f, 0.045f), 0.003f, LR2SpecialGunGeo.MatAccent);
            l.AddCylinder("HingeL", new Vector3(-0.30f, 0f, 0f), new Vector3(-0.18f, 0f, 0f), 0.014f, 0.014f, 10, 0.002f, LR2SpecialGunGeo.MatAlloy);
            l.AddCylinder("HingeR", new Vector3(0.18f, 0f, 0f), new Vector3(0.30f, 0f, 0f), 0.014f, 0.014f, 10, 0.002f, LR2SpecialGunGeo.MatAlloy);

            return new BuiltCase
            {
                baseMesh = b.ToMesh("LR2_PickupCase_Base", out var baseSlots),
                baseMatSlots = baseSlots,
                lidMesh = l.ToMesh("LR2_PickupCase_Lid", out var lidSlots),
                lidMatSlots = lidSlots,
                lidPivot = new Vector3(0f, 0.41f, 0.22f),
                gunMountPos = new Vector3(0f, 0.39f, 0f),
                ledPos = new Vector3(0f, 0.39f, -0.236f),
            };
        }
    }
}
