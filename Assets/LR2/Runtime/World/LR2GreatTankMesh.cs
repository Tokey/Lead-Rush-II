using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// B440: Procedural real-measure meshes and weathered steel materials for each map's great tank:
    /// HarbourShip (56 m tanker vessel off the Saltworks quay), RefineryHorizontal (Foundry),
    /// RoadTanker (Deadsector), and BulkVertical (TestRange). Neutral numeric markings only.
    /// </summary>
    internal static class LR2GreatTankMesh
    {
        public enum TankKind : byte
        {
            HarbourShip = 0,
            RefineryHorizontal = 1,
            RoadTanker = 2,
            BulkVertical = 3
        }

        // Submesh material slots
        private const int HullPaint = 0;
        private const int LowerRed = 1;
        private const int DarkSteel = 2;
        private const int Concrete = 3;
        private const int WhiteTrim = 4;
        private const int Glass = 5;
        private const int Hazard = 6;
        private const int PartCount = 7;

        public sealed class BuiltTank
        {
            public Mesh intactMesh;
            public Mesh wreckMesh;
            public Material[] intactMats;
            public Material[] wreckMats;
            public List<BoxColliderSpec> intactColliders = new List<BoxColliderSpec>();
            public List<BoxColliderSpec> wreckColliders = new List<BoxColliderSpec>();
            public Vector3 fireAnchor;
            public Vector3 blastAnchor;
            public Vector3 beaconAnchor;
            public float blastScale;
        }

        public struct BoxColliderSpec
        {
            public Vector3 center;
            public Vector3 size;
            public BoxColliderSpec(Vector3 c, Vector3 s) { center = c; size = s; }
        }

        public static BuiltTank Build(GameObject owner, TankKind kind, int seed)
        {
            var result = new BuiltTank();
            var mats = MakeMaterials(owner, kind, seed);
            var wMats = MakeWreckMaterials(mats);

            var intact = new LR2SteelShape(PartCount);
            var wreck = new LR2SteelShape(PartCount);

            switch (kind)
            {
                case TankKind.HarbourShip:
                    BuildHarbourShip(intact, false, result.intactColliders);
                    BuildHarbourShip(wreck, true, result.wreckColliders);
                    result.fireAnchor = new Vector3(0f, 5.2f, 0f);
                    result.blastAnchor = new Vector3(0f, 4.0f, 0f);
                    result.beaconAnchor = new Vector3(-20f, 15.6f, 0f);
                    result.blastScale = 1.65f;
                    break;
                case TankKind.RefineryHorizontal:
                    BuildRefineryTank(intact, false, result.intactColliders);
                    BuildRefineryTank(wreck, true, result.wreckColliders);
                    result.fireAnchor = new Vector3(0f, 3.3f, 0f);
                    result.blastAnchor = new Vector3(0f, 2.2f, 0f);
                    result.beaconAnchor = new Vector3(0f, 4.8f, 0f);
                    result.blastScale = 1.15f;
                    break;
                case TankKind.RoadTanker:
                    BuildRoadTanker(intact, false, result.intactColliders);
                    BuildRoadTanker(wreck, true, result.wreckColliders);
                    result.fireAnchor = new Vector3(-1.2f, 2.8f, 0f);
                    result.blastAnchor = new Vector3(-1.2f, 1.9f, 0f);
                    result.beaconAnchor = new Vector3(3.9f, 3.2f, 0f);
                    result.blastScale = 1.2f;
                    break;
                default:
                    BuildBulkVertical(intact, false, result.intactColliders);
                    BuildBulkVertical(wreck, true, result.wreckColliders);
                    result.fireAnchor = new Vector3(0f, 5.8f, 0f);
                    result.blastAnchor = new Vector3(0f, 2.6f, 0f);
                    result.beaconAnchor = new Vector3(0f, 7.6f, 0f);
                    result.blastScale = 1.2f;
                    break;
            }

            var usedIntact = new List<int>();
            result.intactMesh = intact.ToMesh("LR2_GreatTank_" + kind, Vector3.zero, usedIntact);
            result.intactMats = new Material[usedIntact.Count];
            for (int i = 0; i < usedIntact.Count; i++) result.intactMats[i] = mats[usedIntact[i]];

            var usedWreck = new List<int>();
            result.wreckMesh = wreck.ToMesh("LR2_GreatTankWreck_" + kind, Vector3.zero, usedWreck);
            result.wreckMats = new Material[usedWreck.Count];
            for (int i = 0; i < usedWreck.Count; i++) result.wreckMats[i] = wMats[usedWreck[i]];

            return result;
        }

        // ------------------------------------------------------------------------------------------------ Harbour Tanker Ship (56 m)

        private static void BuildHarbourShip(LR2SteelShape s, bool wrecked, List<BoxColliderSpec> cols)
        {
            const float halfLen = 28f;     // 56 m overall
            const float halfBeam = 5.25f;  // 10.5 m beam
            const float deckY = 4.2f;
            const float keelY = -2.4f;
            const float bootY = 0.8f;

            // Lower anti-fouling red hull (keel to waterline boot)
            if (!wrecked)
            {
                s.Box(LowerRed, new Vector3(-2f, (keelY + bootY) * 0.5f, 0f), new Vector3(44f, bootY - keelY, halfBeam * 2f));
                // Upper slate-blue/grey hull sides (waterline to cargo deck)
                s.Box(HullPaint, new Vector3(-2f, (bootY + deckY) * 0.5f, 0f), new Vector3(44f, deckY - bootY, halfBeam * 2f));
                // Hull weld seams / strake ribs
                for (float x = -22f; x <= 18f; x += 4.5f)
                {
                    s.Box(DarkSteel, new Vector3(x, (bootY + deckY) * 0.5f, halfBeam + 0.04f), new Vector3(0.14f, deckY - bootY, 0.08f));
                    s.Box(DarkSteel, new Vector3(x, (bootY + deckY) * 0.5f, -halfBeam - 0.04f), new Vector3(0.14f, deckY - bootY, 0.08f));
                }
            }
            else
            {
                // Blasted midships opening: fore & aft hull halves remain charred
                s.Box(LowerRed, new Vector3(-16f, (keelY + bootY) * 0.5f, 0f), new Vector3(20f, bootY - keelY, halfBeam * 2f));
                s.Box(DarkSteel, new Vector3(-16f, (bootY + deckY) * 0.5f, 0f), new Vector3(20f, deckY - bootY, halfBeam * 2f));
                s.Box(LowerRed, new Vector3(14f, (keelY + bootY) * 0.5f, 0f), new Vector3(18f, bootY - keelY, halfBeam * 2f));
                s.Box(DarkSteel, new Vector3(14f, (bootY + deckY) * 0.5f, 0f), new Vector3(18f, deckY - bootY, halfBeam * 2f));
                // Torn jagged midships hull plates bent outward
                for (int side = -1; side <= 1; side += 2)
                {
                    s.Box(DarkSteel, new Vector3(-3.5f, 2.2f, side * (halfBeam + 0.9f)), new Vector3(5.5f, 3.2f, 0.25f), Quaternion.Euler(side * 28f, side * 14f, 0f));
                    s.Box(LowerRed, new Vector3(2.8f, 1.8f, side * (halfBeam + 0.7f)), new Vector3(4.8f, 2.8f, 0.25f), Quaternion.Euler(side * 34f, -side * 18f, 8f));
                }
            }

            // Flared bow (+X)
            for (int seg = 0; seg < 4; seg++)
            {
                float t0 = seg / 4f;
                float x = 20f + seg * 2.1f;
                float w = Mathf.Lerp(halfBeam * 2f, 1.4f, t0);
                s.Box(LowerRed, new Vector3(x, (keelY + bootY) * 0.5f, 0f), new Vector3(2.3f, bootY - keelY, w));
                s.Box(wrecked ? DarkSteel : HullPaint, new Vector3(x, (bootY + deckY + t0 * 1.4f) * 0.5f, 0f), new Vector3(2.3f, deckY + t0 * 1.4f - bootY, w + t0 * 0.5f));
            }
            // Forecastle deck & anchor hawse pipes
            s.Box(DarkSteel, new Vector3(23f, deckY + 1.0f, 0f), new Vector3(7.5f, 0.28f, 6.2f));
            s.Box(DarkSteel, new Vector3(25.2f, deckY + 1.6f, 0f), new Vector3(1.1f, 1.1f, 2.4f));

            // Transom stern (-X)
            s.Box(LowerRed, new Vector3(-25.8f, (keelY + bootY) * 0.5f, 0f), new Vector3(4.2f, bootY - keelY, halfBeam * 1.9f));
            s.Box(wrecked ? DarkSteel : HullPaint, new Vector3(-25.8f, (bootY + deckY + 0.3f) * 0.5f, 0f), new Vector3(4.2f, deckY + 0.3f - bootY, halfBeam * 1.9f));

            // Main cargo deck plating & bulwark coaming
            if (!wrecked)
            {
                s.Box(DarkSteel, new Vector3(-2f, deckY + 0.12f, 0f), new Vector3(44f, 0.24f, halfBeam * 2f));
                for (int side = -1; side <= 1; side += 2)
                {
                    s.Box(Hazard, new Vector3(-2f, deckY + 0.45f, side * (halfBeam - 0.12f)), new Vector3(42f, 0.48f, 0.18f));
                    LR2BigDetail.Rails(s, WhiteTrim,
                        new Vector3(-16f, deckY + 0.65f, side * (halfBeam - 0.12f)),
                        new Vector3(19f, deckY + 0.65f, side * (halfBeam - 0.12f)));
                }
            }

            // Six cylindrical cargo tank domes along the deck
            for (int i = 0; i < 6; i++)
            {
                if (wrecked && (i == 2 || i == 3)) continue; // blasted open!
                float x = -11f + i * 5.2f;
                float z = (i & 1) == 0 ? -2.2f : 2.2f;
                s.Tube(wrecked ? DarkSteel : HullPaint, new Vector3(x, deckY + 0.2f, z), Vector3.up * 1.6f, 1.55f, 1.55f, 16, 1, true);
                s.Tube(DarkSteel, new Vector3(x, deckY + 1.8f, z), Vector3.up * 0.3f, 0.55f, 0.55f, 12, 1, true);
            }

            // Longitudinal transfer pipes with flanged joints & central catwalk
            for (int p = -1; p <= 1; p += 2)
            {
                float z = p * 0.9f;
                if (!wrecked)
                {
                    s.Rod(WhiteTrim, new Vector3(-15f, deckY + 0.95f, z), new Vector3(18.5f, deckY + 0.95f, z), 0.22f, 10);
                    for (float x = -12f; x <= 16f; x += 6f)
                        s.Tube(DarkSteel, new Vector3(x, deckY + 0.95f, z), Vector3.right * 0.14f, 0.34f, 0.34f, 10, 1, true);
                }
                else
                {
                    s.Rod(DarkSteel, new Vector3(-15f, deckY + 0.95f, z), new Vector3(-6.2f, deckY + 1.8f, z + p * 0.8f), 0.22f, 10);
                    s.Rod(DarkSteel, new Vector3(6.5f, deckY + 1.3f, z - p * 0.5f), new Vector3(18.5f, deckY + 0.95f, z), 0.22f, 10);
                }
            }
            if (!wrecked)
            {
                s.Box(DarkSteel, new Vector3(2f, deckY + 2.35f, 0f), new Vector3(31f, 0.10f, 1.1f));
                LR2BigDetail.Rails(s, WhiteTrim, new Vector3(-13.5f, deckY + 2.4f, 0.5f), new Vector3(17.5f, deckY + 2.4f, 0.5f));
                LR2BigDetail.Rails(s, WhiteTrim, new Vector3(-13.5f, deckY + 2.4f, -0.5f), new Vector3(17.5f, deckY + 2.4f, -0.5f));
                // Deck manifold valves midships
                for (int side = -1; side <= 1; side += 2)
                {
                    s.Rod(Hazard, new Vector3(0f, deckY + 0.95f, 0f), new Vector3(0f, deckY + 0.95f, side * (halfBeam - 0.6f)), 0.18f, 8);
                    s.Tube(DarkSteel, new Vector3(0f, deckY + 0.95f, side * (halfBeam - 0.6f)), Vector3.up * 0.45f, 0.36f, 0.36f, 10, 1, true);
                }
            }

            // Deck mooring bollards
            for (int side = -1; side <= 1; side += 2)
            {
                foreach (float x in new[] { -22f, -12f, 8f, 18f })
                {
                    s.Rod(DarkSteel, new Vector3(x, deckY + 0.2f, side * (halfBeam - 0.55f)), new Vector3(x, deckY + 0.9f, side * (halfBeam - 0.55f)), 0.18f, 8);
                }
            }

            // Aft 3-tier bridge superstructure (-X)
            int superMat = wrecked ? DarkSteel : WhiteTrim;
            s.Box(superMat, new Vector3(-20.5f, deckY + 1.8f, 0f), new Vector3(8.5f, 3.2f, 8.6f));
            s.Box(superMat, new Vector3(-20.8f, deckY + 4.8f, 0f), new Vector3(6.8f, 2.8f, 7.6f));
            s.Box(superMat, new Vector3(-20.6f, deckY + 7.4f, 0f), new Vector3(5.2f, 2.4f, 9.6f)); // bridge deck + wings
            // Recessed dark bridge windows
            s.Box(Glass, new Vector3(-17.95f, deckY + 7.65f, 0f), new Vector3(0.08f, 1.05f, 7.4f));
            s.Box(Glass, new Vector3(-17.35f, deckY + 5.1f, 0f), new Vector3(0.08f, 0.85f, 5.2f));
            for (int side = -1; side <= 1; side += 2)
                s.Box(Glass, new Vector3(-20.6f, deckY + 7.65f, side * 4.82f), new Vector3(2.8f, 0.95f, 0.08f));

            // Superstructure caged ladder
            BuildLadder(s, DarkSteel, new Vector3(-16.1f, deckY + 0.2f, 2.4f), deckY + 6.2f, Vector3.right);

            // Funnel stack & radar mast
            Quaternion funnelTilt = wrecked ? Quaternion.Euler(14f, 0f, -18f) : Quaternion.identity;
            s.Box(wrecked ? DarkSteel : Hazard, new Vector3(-23.2f, deckY + 9.4f, 0f), new Vector3(2.8f, 4.2f, 1.8f), funnelTilt);
            s.Box(DarkSteel, new Vector3(-23.2f, deckY + 11.4f, 0f), new Vector3(2.85f, 0.65f, 1.85f), funnelTilt);
            s.Rod(DarkSteel, new Vector3(-20.5f, deckY + 8.6f, 0f), new Vector3(-20.5f, deckY + 14.5f, 0f), 0.14f, 8);
            s.Rod(DarkSteel, new Vector3(-20.5f, deckY + 12.2f, -2.2f), new Vector3(-20.5f, deckY + 12.2f, 2.2f), 0.08f, 6);

            // Colliders (rough hull & superstructure boxes)
            cols.Add(new BoxColliderSpec(new Vector3(-1f, 1.2f, 0f), new Vector3(54f, 6.2f, halfBeam * 2f)));
            cols.Add(new BoxColliderSpec(new Vector3(-20.6f, deckY + 4.4f, 0f), new Vector3(8.5f, 8.6f, 8.8f)));
        }

        // ------------------------------------------------------------------------------------------------ Foundry: Refinery Horizontal Tank (8.4 m)

        private static void BuildRefineryTank(LR2SteelShape s, bool wrecked, List<BoxColliderSpec> cols)
        {
            const float radius = 1.4f;
            const float cylLen = 6.2f;
            const float centerY = 2.25f;

            // 3 concrete cradles
            foreach (float x in new[] { -2.4f, 0f, 2.4f })
                s.Box(Concrete, new Vector3(x, 0.62f, 0f), new Vector3(0.55f, 1.24f, 2.35f));

            if (!wrecked)
            {
                s.Tube(HullPaint, new Vector3(-cylLen * 0.5f, centerY, 0f), Vector3.right * cylLen, radius, radius, 24, 2, true);
                // Domed end caps & stiffening rings
                for (int e = -1; e <= 1; e += 2)
                    s.Tube(Hazard, new Vector3(e * (cylLen * 0.5f - 0.12f), centerY, 0f), Vector3.right * (e * 0.68f), radius, radius * 0.42f, 20, 2, true);
                foreach (float x in new[] { -2.4f, 0f, 2.4f })
                    s.Tube(DarkSteel, new Vector3(x - 0.08f, centerY, 0f), Vector3.right * 0.16f, radius + 0.07f, radius + 0.07f, 24, 1, false);
                // Top catwalk, rails, relief pipes & side ladder
                s.Box(DarkSteel, new Vector3(0f, centerY + radius + 0.12f, 0f), new Vector3(5.6f, 0.08f, 0.9f));
                LR2BigDetail.Rails(s, Hazard, new Vector3(-2.8f, centerY + radius + 0.16f, 0.44f), new Vector3(2.8f, centerY + radius + 0.16f, 0.44f));
                LR2BigDetail.Rails(s, Hazard, new Vector3(-2.8f, centerY + radius + 0.16f, -0.44f), new Vector3(2.8f, centerY + radius + 0.16f, -0.44f));
                s.Rod(WhiteTrim, new Vector3(-1.4f, centerY + radius + 0.1f, 0f), new Vector3(-1.4f, centerY + radius + 1.25f, 0f), 0.12f, 8);
                s.Rod(WhiteTrim, new Vector3(1.8f, centerY + radius + 0.1f, 0f), new Vector3(1.8f, centerY + radius + 1.0f, 0f), 0.14f, 8);
                BuildLadder(s, DarkSteel, new Vector3(-1.8f, 0f, radius + 0.12f), centerY + radius + 0.16f, Vector3.forward);
                // Ground manifold pipe
                s.Rod(DarkSteel, new Vector3(-4.1f, 0.55f, 1.35f), new Vector3(4.1f, 0.55f, 1.35f), 0.13f, 8);
                s.Rod(DarkSteel, new Vector3(3.1f, 0.55f, 1.35f), new Vector3(3.1f, centerY - 0.5f, 0.6f), 0.12f, 8);
                cols.Add(new BoxColliderSpec(new Vector3(0f, 1.9f, 0f), new Vector3(7.6f, 3.8f, 2.85f)));
            }
            else
            {
                // Split blackened ends tilted apart
                s.Tube(DarkSteel, new Vector3(-3.8f, 1.65f, -0.15f), new Vector3(2.1f, -0.35f, 0.15f), radius * 0.95f, radius * 0.85f, 18, 1, true);
                s.Tube(DarkSteel, new Vector3(1.6f, 1.75f, 0.2f), new Vector3(2.2f, -0.25f, -0.2f), radius * 0.85f, radius * 0.95f, 18, 1, true);
                s.Box(DarkSteel, new Vector3(0f, 0.55f, 1.2f), new Vector3(4.2f, 0.14f, 0.9f), Quaternion.Euler(14f, 18f, -11f));
                cols.Add(new BoxColliderSpec(new Vector3(0f, 1.15f, 0f), new Vector3(7.4f, 2.3f, 2.9f)));
            }
        }

        // ------------------------------------------------------------------------------------------------ Deadsector: Road Tanker Truck (11.2 m)

        private static void BuildRoadTanker(LR2SteelShape s, bool wrecked, List<BoxColliderSpec> cols)
        {
            // Chassis frame rails
            for (int side = -1; side <= 1; side += 2)
                s.Box(DarkSteel, new Vector3(-0.2f, 0.95f, side * 0.52f), new Vector3(10.6f, 0.28f, 0.16f));

            // 6 wheels (front steer + dual rear axles)
            foreach (float x in new[] { 3.7f, -2.5f, -4.1f })
            {
                for (int side = -1; side <= 1; side += 2)
                    s.Tube(DarkSteel, new Vector3(x, 0.52f, side * 1.05f - 0.18f), Vector3.forward * 0.36f, 0.52f, 0.52f, 16, 1, true);
            }

            // Cab-over tractor unit (+X)
            Quaternion cabRot = wrecked ? Quaternion.Euler(0f, -6f, -14f) : Quaternion.identity;
            Vector3 cabPos = wrecked ? new Vector3(4.1f, 1.85f, 0.1f) : new Vector3(3.9f, 2.0f, 0f);
            s.Box(wrecked ? DarkSteel : Hazard, cabPos, new Vector3(2.45f, 2.05f, 2.4f), cabRot);
            s.Box(Glass, cabPos + cabRot * new Vector3(1.24f, 0.35f, 0f), new Vector3(0.06f, 0.85f, 2.05f), cabRot);
            s.Box(DarkSteel, new Vector3(5.2f, 0.92f, 0f), new Vector3(0.32f, 0.36f, 2.5f)); // bumper

            if (!wrecked)
            {
                // 7.8 m cylindrical fuel tank
                s.Tube(HullPaint, new Vector3(-5.1f, 2.15f, 0f), Vector3.right * 7.6f, 1.12f, 1.12f, 22, 2, true);
                s.Tube(LowerRed, new Vector3(-2.6f, 2.15f, 0f), Vector3.right * 2.5f, 1.14f, 1.14f, 22, 1, false);
                // 3 top dome hatches & safety rail
                foreach (float x in new[] { -3.8f, -1.3f, 1.2f })
                    s.Tube(DarkSteel, new Vector3(x, 3.22f, 0f), Vector3.up * 0.22f, 0.34f, 0.34f, 12, 1, true);
                LR2BigDetail.Rails(s, WhiteTrim, new Vector3(-4.6f, 3.18f, 0.55f), new Vector3(2.0f, 3.18f, 0.55f));
                // Rear valve cabinet & side ladder
                s.Box(DarkSteel, new Vector3(-5.25f, 1.45f, 0f), new Vector3(0.45f, 0.85f, 1.85f));
                BuildLadder(s, DarkSteel, new Vector3(-4.5f, 0.9f, 1.18f), 3.2f, Vector3.forward);
                cols.Add(new BoxColliderSpec(new Vector3(-0.1f, 1.75f, 0f), new Vector3(11.0f, 3.3f, 2.5f)));
            }
            else
            {
                // Ruptured flattened tank halves
                s.Tube(DarkSteel, new Vector3(-5.1f, 1.7f, 0.1f), new Vector3(2.8f, -0.3f, 0.1f), 1.0f, 0.85f, 14, 1, true);
                s.Box(DarkSteel, new Vector3(-0.8f, 1.3f, 0.9f), new Vector3(3.4f, 0.15f, 1.5f), Quaternion.Euler(35f, 12f, -10f));
                s.Box(DarkSteel, new Vector3(-0.6f, 1.2f, -0.95f), new Vector3(3.0f, 0.15f, 1.4f), Quaternion.Euler(-40f, -8f, 14f));
                cols.Add(new BoxColliderSpec(new Vector3(-0.1f, 1.25f, 0f), new Vector3(10.8f, 2.4f, 2.6f)));
            }
        }

        // ------------------------------------------------------------------------------------------------ TestRange: Vertical Bulk Storage Tank

        private static void BuildBulkVertical(LR2SteelShape s, bool wrecked, List<BoxColliderSpec> cols)
        {
            const float radius = 2.8f;
            const float height = 5.4f;

            // Low concrete bund wall
            for (int side = -1; side <= 1; side += 2)
            {
                s.Box(Concrete, new Vector3(0f, 0.45f, side * 3.55f), new Vector3(7.4f, 0.9f, 0.3f));
                s.Box(Concrete, new Vector3(side * 3.55f, 0.45f, 0f), new Vector3(0.3f, 0.9f, 6.8f));
            }
            s.Box(Concrete, new Vector3(0f, 0.1f, 0f), new Vector3(7.2f, 0.2f, 7.2f));

            if (!wrecked)
            {
                s.Tube(HullPaint, new Vector3(0f, 0.2f, 0f), Vector3.up * height, radius, radius, 28, 3, true);
                s.Tube(Hazard, new Vector3(0f, height * 0.55f, 0f), Vector3.up * 0.55f, radius + 0.04f, radius + 0.04f, 28, 1, false);
                // Conical roof
                s.Tube(WhiteTrim, new Vector3(0f, height + 0.2f, 0f), Vector3.up * 1.15f, radius + 0.12f, 0.22f, 28, 1, true);
                // Roof perimeter handrail ring
                for (int i = 0; i < 16; i++)
                {
                    float a0 = i * Mathf.PI / 8f;
                    float a1 = (i + 1) * Mathf.PI / 8f;
                    Vector3 p = new Vector3(Mathf.Cos(a0) * (radius - 0.1f), height + 0.2f, Mathf.Sin(a0) * (radius - 0.1f));
                    Vector3 q = new Vector3(Mathf.Cos(a1) * (radius - 0.1f), height + 0.2f, Mathf.Sin(a1) * (radius - 0.1f));
                    s.Rod(DarkSteel, p, p + Vector3.up * 1.0f, 0.025f, 5);
                    s.Rod(DarkSteel, p + Vector3.up * 1.0f, q + Vector3.up * 1.0f, 0.025f, 5);
                }
                BuildLadder(s, DarkSteel, new Vector3(0f, 0.2f, radius + 0.12f), height + 0.25f, Vector3.forward);
                // Ground intake/outlet pipes
                s.Rod(DarkSteel, new Vector3(-radius, 0.9f, 0f), new Vector3(-radius - 1.2f, 0.9f, 0f), 0.16f, 8);
                s.Rod(DarkSteel, new Vector3(radius, 0.9f, 0f), new Vector3(radius + 1.2f, 0.9f, 0f), 0.16f, 8);
                cols.Add(new BoxColliderSpec(new Vector3(0f, 3.0f, 0f), new Vector3(5.6f, 6.0f, 5.6f)));
            }
            else
            {
                // Torn jagged blackened shell + blown-off roof leaning beside it
                s.Tube(DarkSteel, new Vector3(0f, 0.2f, 0f), Vector3.up * 2.1f, radius, radius * 0.94f, 20, 1, false);
                s.Box(DarkSteel, new Vector3(1.2f, 1.8f, 1.4f), new Vector3(2.4f, 2.2f, 0.2f), Quaternion.Euler(22f, 35f, -15f));
                s.Tube(DarkSteel, new Vector3(-3.8f, 0.55f, 2.2f), new Vector3(0.4f, 0.85f, -0.3f), radius * 0.85f, 0.22f, 16, 1, true);
                cols.Add(new BoxColliderSpec(new Vector3(0f, 1.1f, 0f), new Vector3(5.6f, 2.2f, 5.6f)));
            }
        }

        private static void BuildLadder(LR2SteelShape s, int mat, Vector3 foot, float topY, Vector3 outDir)
        {
            Vector3 side = Vector3.Cross(Vector3.up, outDir).normalized;
            Vector3 top = new Vector3(foot.x, topY, foot.z);
            s.Rod(mat, foot - side * 0.24f, top - side * 0.24f, 0.03f, 5);
            s.Rod(mat, foot + side * 0.24f, top + side * 0.24f, 0.03f, 5);
            for (float y = foot.y + 0.35f; y < topY - 0.1f; y += 0.35f)
            {
                Vector3 c = new Vector3(foot.x, y, foot.z);
                s.Rod(mat, c - side * 0.24f, c + side * 0.24f, 0.018f, 5);
            }
        }

        // ------------------------------------------------------------------------------------------------ Materials

        private static Material[] MakeMaterials(GameObject owner, TankKind kind, int seed)
        {
            var mats = new Material[PartCount];
            Color hullCol = kind == TankKind.HarbourShip ? new Color(0.24f, 0.31f, 0.37f)
                          : kind == TankKind.RefineryHorizontal ? new Color(0.56f, 0.53f, 0.46f)
                          : kind == TankKind.RoadTanker ? new Color(0.62f, 0.58f, 0.49f)
                          : new Color(0.48f, 0.50f, 0.47f);
            string stencilNum = kind == TankKind.HarbourShip ? "04"
                              : kind == TankKind.RefineryHorizontal ? "12"
                              : kind == TankKind.RoadTanker ? "08" : "03";

            if (LR2BigDetail.On)
            {
                var owned = LR2BigDetail.OwnerOn(owner);
                var rust = LR2BigDetail.Rust();
                var hullSheet = new LR2BigDetail.Sheet(512, 512, 4f, 4f);
                var paintedHull = LR2BigDetail.Painted(owned, "great_hull_" + seed, hullSheet, new Vector2(4f, 4f), hullCol * 0.7f, () =>
                {
                    LR2BigDetail.SteelTile(hullSheet, rust, hullCol, 0.34f, seed);
                    LR2BigDetail.Stencil(hullSheet, stencilNum, 2.0f, 2.0f, 0.9f, 0f, new Color(0.82f, 0.80f, 0.74f), seed + 5);
                });
                var redSheet = new LR2BigDetail.Sheet(256, 256, 3f, 3f);
                var paintedRed = LR2BigDetail.Painted(owned, "great_red_" + seed, redSheet, new Vector2(3f, 3f), new Color(0.32f, 0.11f, 0.08f), () =>
                    LR2BigDetail.SteelTile(redSheet, rust, new Color(0.42f, 0.14f, 0.09f), 0.42f, seed + 11));
                var darkSheet = new LR2BigDetail.Sheet(256, 256, 2.5f, 2.5f);
                var paintedDark = LR2BigDetail.Painted(owned, "great_dark_" + seed, darkSheet, new Vector2(2.5f, 2.5f), new Color(0.14f, 0.13f, 0.12f), () =>
                    LR2BigDetail.SteelTile(darkSheet, rust, new Color(0.18f, 0.17f, 0.16f), 0.45f, seed + 17));

                mats[HullPaint] = paintedHull ?? Lit("LR2_GreatHull", hullCol, 0.35f, 0.28f);
                mats[LowerRed] = paintedRed ?? Lit("LR2_GreatLowerRed", new Color(0.38f, 0.12f, 0.08f), 0.25f, 0.25f);
                mats[DarkSteel] = paintedDark ?? Lit("LR2_GreatDarkSteel", new Color(0.16f, 0.15f, 0.14f), 0.65f, 0.32f);
            }
            else
            {
                mats[HullPaint] = Lit("LR2_GreatHull", hullCol, 0.35f, 0.28f);
                mats[LowerRed] = Lit("LR2_GreatLowerRed", new Color(0.38f, 0.12f, 0.08f), 0.25f, 0.25f);
                mats[DarkSteel] = Lit("LR2_GreatDarkSteel", new Color(0.16f, 0.15f, 0.14f), 0.65f, 0.32f);
            }

            mats[Concrete] = Lit("LR2_GreatConcrete", new Color(0.42f, 0.41f, 0.38f), 0f, 0.16f);
            mats[WhiteTrim] = Lit("LR2_GreatWhite", new Color(0.72f, 0.70f, 0.65f), 0.15f, 0.32f);
            mats[Glass] = Lit("LR2_GreatGlass", new Color(0.06f, 0.09f, 0.12f), 0.2f, 0.85f);
            mats[Hazard] = Lit("LR2_GreatHazard", new Color(0.76f, 0.44f, 0.08f), 0.15f, 0.28f);
            return mats;
        }

        private static Material[] MakeWreckMaterials(Material[] intact)
        {
            var charred = Lit("LR2_GreatCharred", new Color(0.07f, 0.06f, 0.055f), 0.25f, 0.14f);
            var wreck = new Material[intact.Length];
            for (int i = 0; i < intact.Length; i++)
                wreck[i] = i == Concrete ? intact[i] : charred;
            return wreck;
        }

        private static Material Lit(string name, Color color, float metallic, float smoothness)
        {
            var sh = Shader.Find("HDRP/Lit");
            if (sh == null) return null;
            var m = new Material(sh) { name = name, hideFlags = HideFlags.DontSave };
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            HDMaterial.ValidateMaterial(m);
            return m;
        }
    }
}
