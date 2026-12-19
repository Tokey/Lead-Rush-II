#if UNITY_EDITOR
using System.Collections.Generic;
using LR2.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.EditorTools
{
    /// <summary>
    /// B255: Saltworks, Deadsector, Foundry and Aim Lab after the fighting. User 12-15 ~19:26: "modify the other maps the similar
    /// way. i dont wanna see any perfect walls, in my game. also maybe add some debris on the ground too.... near where the walls
    /// are most broken". Uses the broken walls and surfaces of B253 and the decal with depth of B254:
    /// - outer walls and parapets lose their straight tops (BreakWall);
    /// - the wall pieces of buildings carry a roof, so their tops stay. Every edge that is free (doors, windows, outer corners) is
    ///   chipped and bitten; an edge that touches another wall, the floor or the roof stays closed (ChippedWallMesh asks the
    ///   colliders which is which);
    /// - large damage with depth on the faces, and under each of them a heap of what fell out of the wall;
    /// - worn surfaces, soil along the walls, soot and mud.
    /// Visual only: no collider, layer, name, NavMesh, spawn, cover or tactical value changes, and _rnd is not used.
    /// </summary>
    public static partial class LR2MapBuilder
    {
        private enum Wear { Render, Brick, Concrete, Sheet, Target }

        private sealed class WarMats
        {
            public Material renderGrey, renderWhite, renderOchre, renderGreen, renderWarm, brick, brickDark, block, sheet, floor;
            public Material redRubble, greyRubble, coatRubble;
            public Material dRender, dBreak, dBrick, dBurst, dSheet, dSpall, dBurstDark;
        }

        private static WarMats _war;

        private static bool EnsureWarMats()
        {
            if (_war != null && _war.dBreak != null && _war.sheet != null) return true;
            if (!EnsureWornMats()) return false;
            GenSet render = WornSet("WornRender"), brick = WornSet("WornBrick"), sheet = WornSet("WornSheet"), block = WornSet("WornBlock"), ground = WornSet("WornGround"), concrete = WornSet("WornConcrete");
            if (render.bc == null || brick.bc == null || sheet.bc == null) return false;
            _war = new WarMats
            {
                renderGrey = GenMat("M_LR2_WT_RenderGrey", render, 4.8f, new Color(0.70f, 0.76f, 0.80f)),
                renderWhite = GenMat("M_LR2_WT_RenderWhite", render, 4.8f, new Color(0.96f, 0.94f, 0.90f)),
                renderOchre = GenMat("M_LR2_WT_RenderOchre", render, 4.8f, new Color(0.98f, 0.79f, 0.52f)),
                renderGreen = GenMat("M_LR2_WT_RenderGreen", render, 4.8f, new Color(0.62f, 0.68f, 0.56f)),
                renderWarm = GenMat("M_LR2_WT_RenderWarm", render, 4.8f, new Color(0.78f, 0.69f, 0.57f)),
                brick = GenMat("M_LR2_WT_Brick", brick, 3.84f, new Color(0.96f, 0.95f, 0.94f)),
                brickDark = GenMat("M_LR2_WT_BrickDark", brick, 3.84f, new Color(0.72f, 0.70f, 0.70f)),
                block = GenMat("M_LR2_WT_Block", block, 4.8f, new Color(0.74f, 0.75f, 0.72f)),
                sheet = GenMat("M_LR2_WT_Sheet", sheet, 3.6f, Color.white),
                floor = GenMat("M_LR2_WT_Floor", ground, 6f, new Color(0.52f, 0.51f, 0.49f)),
                redRubble = GenMat("M_LR2_WT_RubbleRed", concrete, 1.2f, new Color(0.62f, 0.35f, 0.275f)),
                greyRubble = GenMat("M_LR2_WT_RubbleGrey", concrete, 1.8f, new Color(0.98f, 0.95f, 0.88f)),
                coatRubble = GenMat("M_LR2_WT_RubbleCoat", concrete, 1.8f, new Color(0.95f, 0.92f, 0.84f)),
                dRender = LR2BulletHoleBuilder.WallDamage("WallRender", "", Color.white),
                dBreak = LR2BulletHoleBuilder.WallDamage("WallBreak", "", Color.white),
                dBrick = LR2BulletHoleBuilder.WallDamage("WallBrick", "", Color.white),
                dBurst = LR2BulletHoleBuilder.WallDamage("WallBurst", "", Color.white),
                dSheet = LR2BulletHoleBuilder.WallDamage("WallSheet", "", Color.white),
                dSpall = LR2BulletHoleBuilder.WallDamage("Spall", "", Color.white),
                dBurstDark = LR2BulletHoleBuilder.WallDamage("WallBurst", "_Dark", new Color(0.34f, 0.35f, 0.38f)),
            };
            if (_war.dBreak != null && _war.dRender != null && _war.dBrick != null && _war.dSheet != null) return true;
            Debug.LogError("[LR2] B255: wall damage textures are missing. Run Tools/gen_bullet_holes.py.");
            return false;
        }

        // ============================================================================================ one map

        /// <summary>One side of a wall that can show damage.</summary>
        private sealed class WallFace
        {
            public Collider box;
            public Vector3 middle, along, normal;
            public float length, height;
            public Wear kind;
        }

        private static int WearMap(string map, int seed)
        {
            if (_structures == null || !EnsureWarMats()) return 0;
            Physics.SyncTransforms();
            var rnd = new System.Random(seed);
            int n = WornSurfaces(map);
            var ground = _structures.Find("Ground");
            var flags = GameObjectUtility.GetStaticEditorFlags(ground != null ? ground.gameObject : _structures.gameObject);

            var pb = new Pb();
            var dirt = new DirtStrips();
            var faces = new List<WallFace>();
            var breaks = new List<(Vector3 at, Vector3 n, float width, float amount, Wear kind)>();
            int chipped = 0, broken = 0;
            foreach (var box in _structures.GetComponentsInChildren<BoxCollider>(true))
            {
                var t = box.transform;
                var mf = t.GetComponent<MeshFilter>();
                var mr = t.GetComponent<MeshRenderer>();
                if (mf == null || mr == null || box.isTrigger || t.parent == null) continue;
                string own = t.name, parent = t.parent.name;
                bool seg = own.StartsWith("Seg") && parent.StartsWith("Wall");
                bool outer = parent == "Boundary" && !own.StartsWith("Wall_Edge") && (own.StartsWith("Wall") || own == "BackWall" || own == "TargetBackdropWall");
                bool parapet = own.StartsWith("Parapet");
                bool low = own.StartsWith("Ret") || own.StartsWith("CatwalkOccluder") || own.StartsWith("BoothWing");
                if (!seg && !outer && !parapet && !low) continue;
                if (own.StartsWith("EastWall")) continue;                                  // containers
                var kind = KindOf(mr.sharedMaterial);
                if (own == "TargetBackdropWall") kind = Wear.Target;
                Vector3 size = t.lossyScale;
                bool turned = size.z > size.x;
                Vector3 along = turned ? t.forward : t.right, across = turned ? t.right : t.forward;
                float len = turned ? size.z : size.x, thick = turned ? size.x : size.z, top = t.position.y + size.y * 0.5f;
                float toMiddle = Vector3.Dot(across, (parapet ? Middle(t.parent) : Vector3.zero) - t.position) >= 0f ? 1f : -1f;

                if (outer && kind != Wear.Target)
                {
                    // the top of an outer wall: deep enough to change the skyline, never down to where a soldier could see over it
                    float bite = Mathf.Min(map == "AimLab" ? 0.9f : 1.6f, top - 2.75f);
                    var notches = new List<Vector3>();
                    if (kind == Wear.Sheet) BreakWall(t, rnd, Mathf.Min(0.75f, bite), 4.2f, false, null, mr.sharedMaterial, toMiddle, notches);
                    else BreakWall(t, rnd, bite, 5.2f, kind != Wear.Brick, null, mr.sharedMaterial, toMiddle, notches);
                    foreach (var c in notches)
                    {
                        if (c.z < 0.2f) continue;
                        Vector3 at = t.position + along * c.x + across * toMiddle * thick * 0.5f;
                        at.y = top - c.z;
                        if (kind != Wear.Sheet) Steel(pb, rnd, at - across * toMiddle * thick * 0.5f, along, across, c.y, thick, rnd.Next(1, 5));
                        breaks.Add((at, across * toMiddle, Mathf.Clamp(c.y * 1.6f, 0.7f, 2.6f), Mathf.Clamp01(0.30f + c.z * 0.6f), kind));
                    }
                    broken++;
                }
                else if (parapet)
                {
                    var notches = new List<Vector3>();
                    BreakWall(t, rnd, 0.18f, 1.2f, false, null, mr.sharedMaterial, toMiddle, notches);
                    foreach (var c in notches)
                    {
                        if (c.z < 0.11f) continue;
                        Vector3 at = t.position + along * c.x;
                        at.y = top - c.z;
                        Steel(pb, rnd, at, along, across, c.y, thick, rnd.Next(0, 3));
                        breaks.Add((at + across * toMiddle * thick * 0.5f, across * toMiddle, 0.7f, 0.16f, kind));                             // on the roof
                        if (rnd.Next(2) == 0) breaks.Add((at - across * toMiddle * thick * 0.5f, -across * toMiddle, 0.9f, 0.28f, kind));      // and down in the street
                    }
                    broken++;
                }
                else
                {
                    bool edge = kind != Wear.Sheet;
                    mf.sharedMesh = ChippedWallMesh("SM_LR2_WarSeg_" + parent + own, t, rnd, edge ? 0.13f : 0.05f, edge ? (seg ? 0.10f : 0.05f) : 0.02f, breaks, kind);
                    chipped++;
                }
                n++;

                for (int side = -1; side <= 1; side += 2)
                {
                    if (outer && side != (int)toMiddle) continue;
                    Vector3 nrm = across * side;
                    if (!parapet) faces.Add(new WallFace { box = box, middle = t.position + nrm * thick * 0.5f, along = along, normal = nrm, length = len, height = size.y, kind = kind });
                    // soil lies along every wall that stands on the ground
                    Vector3 probe = t.position + nrm * (thick * 0.5f + 0.25f);
                    if (parapet || !Floor(new Vector3(probe.x, Mathf.Min(top, t.position.y + 0.4f), probe.z), 8f, out var foot) || foot.y < t.position.y - size.y * 0.5f - 0.35f) continue;
                    dirt.Follow(new Vector3(t.position.x, foot.y, t.position.z), along, nrm, len, thick, rnd, outer ? 0.85f : 0.45f);
                }
            }
            // the old bent bars stood on the straight tops; they would hang in the air now
            foreach (var r in _structures.GetComponentsInChildren<MeshRenderer>(true)) if (r.name == "Rebar") r.enabled = false;

            int marks = DamageFaces(map, rnd, faces, breaks);
            foreach (var b in breaks) Heap(pb, dirt, rnd, b.at, b.n, b.width, b.amount, b.kind);
            Grit(pb, rnd, faces, map == "AimLab" ? 70 : 340);
            int stains = GroundMarks(rnd, map == "AimLab" ? 6 : 46);

            pb.BuildCells("RS_WarDebris", _structures, LR2Layers.Debris, flags, 13f, 0.10f, 26f, 70f);
            dirt.Build("RS_DirtDrifts", _structures, _wm.dirt, flags);
            Debug.Log($"[LR2] B255 war-torn {map}: {n} walls ({broken} tops broken, {chipped} with chipped edges), {marks} wall damages, {breaks.Count} breaks with rubble, {pb.Count} pieces, {dirt.Count} drifts, {stains} ground marks (visual only)");
            return n;
        }

        private static Vector3 Middle(Transform building)
        {
            Vector3 sum = Vector3.zero;
            int n = 0;
            foreach (var c in building.GetComponentsInChildren<BoxCollider>(true))
                if (c.name.StartsWith("Parapet") || c.name.StartsWith("Roof") || c.name.StartsWith("Floor")) { sum += c.transform.position; n++; }
            return n > 0 ? sum / n : building.position;
        }

        private static Wear KindOf(Material m)
        {
            if (m == _war.sheet) return Wear.Sheet;
            if (m == _war.brick || m == _war.brickDark) return Wear.Brick;
            if (m == _war.renderGrey || m == _war.renderWhite || m == _war.renderOchre || m == _war.renderGreen || m == _war.renderWarm) return Wear.Render;
            return Wear.Concrete;
        }

        /// <summary>Which worn surface each wall and floor gets. The walls of the halls always answered bullets like concrete, so they
        /// are masonry now; the yard wall of Foundry answers like metal and stays sheet steel.</summary>
        private static int WornSurfaces(string map)
        {
            int n = 0;
            Transform S(string child) => _structures.Find(child);
            switch (map)
            {
                case "Saltworks":
                    n += SwapMaterialUnder(S("Warehouse"), _m.corrugated, _war.renderWarm);
                    n += SwapMaterialUnder(S("Workshop"), _m.corrugated, _war.brick);
                    n += SwapMaterialUnder(S("ControlHouse"), _m.wallPlaster, _war.renderGreen);
                    n += SwapMaterialUnder(S("Boundary"), _m.wallPlaster, _war.block);
                    n += SwapMaterialUnder(S("Ground"), _m.concrete, _wm.ground, t => t.name == "QuaySlab");
                    n += SwapMaterialUnder(_structures, _m.concrete, _war.floor, t => t.name == "Floor" || t.name == "Platform" || t.name == "Ramp");
                    break;
                case "Deadsector":
                    n += SwapMaterialUnder(_structures, _rm.dsRenderGrey, _war.renderGrey);
                    n += SwapMaterialUnder(_structures, _rm.dsRenderWhite, _war.renderWhite);
                    n += SwapMaterialUnder(_structures, _rm.dsRenderOchre, _war.renderOchre);
                    n += SwapMaterialUnder(_structures, _rm.dsBrick, _war.brick);
                    n += SwapMaterialUnder(_structures, _rm.dsPaving, _wm.ground);
                    n += SwapMaterialUnder(_structures, _rm.fdFloor, _war.floor, t => t.name == "Floor");
                    n += SwapMaterialUnder(_structures, _rm.fdFloor, _wm.concrete);
                    // the painted base strip had ruler-straight edges and stood over the broken door corners
                    foreach (Transform b in _structures)
                    {
                        var strip = b.Find("RS_Plinth");
                        if (strip != null) Object.DestroyImmediate(strip.gameObject);
                    }
                    break;
                case "Foundry":
                    n += SwapMaterialUnder(S("NorthPumpHall"), _m.corrugated, _war.brickDark);
                    n += SwapMaterialUnder(S("SouthTurbineShed"), _m.corrugated, _war.block);
                    n += SwapMaterialUnder(_structures, _m.corrugated, _war.sheet);
                    n += SwapMaterialUnder(_structures, _rm.fdFloor, _war.floor);
                    n += SwapMaterialUnder(_structures, _m.wallPlaster, _wm.concrete);
                    n += SwapMaterialUnder(_structures, _m.steelGrate, _wm.plate);
                    n += SwapMaterialUnder(_structures, _m.darkMetal, _wm.paint);
                    break;
                case "AimLab":
                    n += SwapMaterialUnder(S("Boundary"), _m.wallPlaster, _war.renderGrey);
                    n += SwapMaterialUnder(_structures, _m.darkMetal, _wm.paint);
                    break;
            }
            n += SwapMaterialUnder(_structures, _m.wallPlaster, _war.renderGrey);
            n += SwapMaterialUnder(_structures, _m.concrete, _wm.concrete);
            return n;
        }

        // ============================================================================================ damage on the faces

        /// <summary>Large damage on the walls: not two close together, not behind a shelf, lower ones more often. Each one that breaks
        /// stone out of the wall leaves a heap below it.</summary>
        private static int DamageFaces(string map, System.Random rnd, List<WallFace> faces, List<(Vector3 at, Vector3 n, float width, float amount, Wear kind)> breaks)
        {
            if (_decals == null || faces.Count == 0) return 0;
            var root = Child(_decals, "RS_WallDamage");
            var weight = new float[faces.Count];
            float area = 0f;
            for (int i = 0; i < faces.Count; i++)
            {
                weight[i] = faces[i].length * Mathf.Min(faces[i].height, 4.4f);
                area += weight[i];
            }
            int want = Mathf.Clamp(Mathf.RoundToInt(area / 15f), 8, 130), made = 0;
            var placed = new List<(Vector3 p, Vector3 n, float s)>();
            for (int tries = 0; tries < want * 40 && made < want; tries++)
            {
                float pick = F(rnd, 0f, area);
                int k = 0;
                while (k < faces.Count - 1 && (pick -= weight[k]) > 0f) k++;
                var f = faces[k];
                if (f.length < 0.9f || f.height < 0.7f) continue;
                Vector3 p = f.middle + f.along * F(rnd, -0.5f, 0.5f) * Mathf.Max(0.1f, f.length - 0.8f);
                float foot = f.middle.y - f.height * 0.5f;
                if (!Floor(p + f.normal * 0.35f + Vector3.up * 0.2f, 9f, out var ground)) continue;
                foot = Mathf.Max(foot, ground.y);
                float room = f.middle.y + f.height * 0.5f - foot;
                if (room < 0.7f) continue;
                float y = Mathf.Min(foot + 0.45f + 3.6f * Mathf.Pow((float)rnd.NextDouble(), 1.35f), foot + room - 0.35f);
                p.y = y;

                Material mat;
                float s, roll, stone;
                int dice = rnd.Next(100);
                switch (f.kind)
                {
                    case Wear.Render:
                        if (dice < 62) { mat = _war.dRender; s = F(rnd, 1.7f, 3.1f); roll = rnd.Next(2) * 180f + F(rnd, -1.5f, 1.5f); stone = 0.8f; }
                        else if (dice < 88) { mat = _war.dBurst; s = F(rnd, 1.4f, 2.1f); roll = F(rnd, -32f, 32f); stone = 0.18f; }
                        else { mat = _war.dSpall; s = F(rnd, 0.8f, 1.2f); roll = F(rnd, 0f, 360f); stone = 0.25f; }
                        break;
                    case Wear.Brick:
                        if (dice < 60) { mat = _war.dBrick; s = F(rnd, 1.5f, 2.8f); roll = rnd.Next(2) * 180f + F(rnd, -1.2f, 1.2f); stone = 1f; }      // upside down the rows still lie level
                        else if (dice < 90) { mat = _war.dBurst; s = F(rnd, 1.4f, 2.0f); roll = F(rnd, -32f, 32f); stone = 0.18f; }
                        else { mat = _war.dSpall; s = F(rnd, 0.8f, 1.1f); roll = F(rnd, 0f, 360f); stone = 0.25f; }
                        break;
                    case Wear.Sheet:
                        mat = _war.dSheet;
                        s = dice < 65 ? F(rnd, 1.6f, 2.5f) : F(rnd, 0.8f, 1.3f);
                        roll = F(rnd, -4f, 4f);
                        stone = dice < 65 ? 0.4f : 0.1f;
                        break;
                    case Wear.Target:
                        mat = _war.dBurstDark;
                        s = F(rnd, 1.4f, 2.4f);
                        roll = F(rnd, -35f, 35f);
                        stone = 0.1f;
                        break;
                    default:
                        if (dice < 56) { mat = _war.dBreak; s = F(rnd, 1.6f, 2.6f); roll = rnd.Next(4) * 90f + F(rnd, -8f, 8f); stone = 1f; }
                        else if (dice < 86) { mat = _war.dBurst; s = F(rnd, 1.4f, 2.0f); roll = F(rnd, -32f, 32f); stone = 0.18f; }
                        else { mat = _war.dSpall; s = F(rnd, 0.8f, 1.3f); roll = F(rnd, 0f, 360f); stone = 0.3f; }
                        break;
                }
                // a low wall or a narrow piece gets a smaller one
                s = Mathf.Min(s, Mathf.Max(0.7f, Mathf.Min(room * 1.5f, f.length * 1.6f)));

                bool near = false;
                foreach (var o in placed)
                    if (Vector3.Dot(o.n, f.normal) > 0.9f && (o.p - p).sqrMagnitude < Mathf.Pow((o.s + s) * 0.46f, 2f)) { near = true; break; }
                if (near) continue;
                // the wall must be what you see there
                if (!Physics.Raycast(p + f.normal * 0.6f, -f.normal, out var hit, 0.8f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) || hit.collider != f.box) continue;
                if (Physics.CheckBox(p + f.normal * 0.45f, new Vector3(0.25f, 0.25f, 0.25f), Quaternion.LookRotation(f.normal), LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;

                int variant = rnd.Next(4);
                var go = new GameObject("WallDamage");
                go.transform.SetParent(root, false);
                go.transform.SetPositionAndRotation(p + f.normal * 0.02f, Quaternion.LookRotation(-f.normal, Vector3.up) * Quaternion.Euler(0f, 0f, roll));
                var dp = go.AddComponent<DecalProjector>();
                dp.material = mat;
                dp.size = new Vector3(s, s, 0.24f);
                dp.pivot = new Vector3(0f, 0f, 0.09f);                  // 5 cm in front of the wall to 19 cm into it
                dp.uvScale = new Vector2(0.5f, 0.5f);
                dp.uvBias = new Vector2((variant & 1) * 0.5f, (variant >> 1) * 0.5f);
                dp.drawDistance = 80f;
                dp.fadeScale = 0.9f;
                dp.fadeFactor = 1f;
                placed.Add((p, f.normal, s));
                if (p.y - ground.y < 3.8f) breaks.Add((p, f.normal, s * 0.62f, Mathf.Clamp01(stone * s / 2.4f), f.kind));
                made++;
            }
            return made;
        }

        // ============================================================================================ rubble

        /// <summary>The floor or the terrain below a point. Tops of crates, shelves and cars do not count.</summary>
        private static bool Floor(Vector3 from, float down, out Vector3 at)
        {
            at = default;
            if (!Physics.Raycast(from, Vector3.down, out var h, down, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) || h.normal.y < 0.72f) return false;
            at = h.point;
            if (h.collider is TerrainCollider) return true;
            var b = h.collider.bounds.size;
            return b.x * b.z > 12f;
        }

        private static void Steel(Pb pb, System.Random rnd, Vector3 at, Vector3 along, Vector3 across, float half, float thick, int rods)
        {
            for (int i = 0; i < rods; i++)
            {
                Vector3 a = at + along * F(rnd, -0.7f, 0.7f) * half + across * F(rnd, -0.28f, 0.28f) * thick - Vector3.up * 0.06f;
                Vector3 b = a + Vector3.up * F(rnd, 0.12f, 0.36f) + along * F(rnd, -0.08f, 0.08f) + across * F(rnd, -0.07f, 0.07f);
                Vector3 e = b + Vector3.up * F(rnd, -0.03f, 0.16f) + along * F(rnd, -0.22f, 0.22f) + across * F(rnd, -0.16f, 0.16f);
                pb.Bar(a, b, 0.015f, _wm.rebar);
                pb.Bar(b, e, 0.014f, _wm.rebar);
            }
        }

        /// <summary>What fell out of a wall, below the place where it is missing: a low pile of dust with the pieces in it, fewer and
        /// smaller with the distance. Every wall drops what it is made of.</summary>
        private static void Heap(Pb pb, DirtStrips dirt, System.Random rnd, Vector3 wallPoint, Vector3 n, float width, float amount, Wear kind)
        {
            if (!Floor(wallPoint + n * 0.30f, 9f, out var foot)) return;
            Vector3 along = Vector3.Cross(Vector3.up, n).normalized;
            Vector3 line = new Vector3(wallPoint.x, foot.y, wallPoint.z);
            float depth = 0.35f + 0.85f * amount;
            if (kind != Wear.Sheet && kind != Wear.Target && amount > 0.22f) dirt.Mound(line, along, n, width * 1.25f, depth, 0.03f + 0.13f * amount, rnd);
            int pieces = Mathf.RoundToInt((5f + 52f * amount) * Mathf.Clamp(width, 0.6f, 2.0f));
            for (int i = 0; i < pieces; i++)
            {
                float far = Mathf.Pow((float)rnd.NextDouble(), 1.8f) * depth * 1.5f;
                float x = ((float)rnd.NextDouble() + (float)rnd.NextDouble() - 1f) * width * (0.62f + 0.35f * far);
                float big = Mathf.Lerp(0.035f, 0.11f + 0.15f * amount, Mathf.Pow((float)rnd.NextDouble(), 2.1f)) * (1f - 0.35f * Mathf.Clamp01(far));
                Vector3 p = line + along * x + n * (0.05f + big * 0.5f + far);
                if (!Floor(p + Vector3.up * 0.6f, 1.3f, out var f)) continue;
                float lift = 0.07f * amount * Mathf.Clamp01(1f - far / depth) * Mathf.Clamp01(1f - Mathf.Abs(x) / (width * 0.6f));      // on the pile
                Quaternion lie = Quaternion.Euler(F(rnd, -9f, 9f), F(rnd, 0f, 360f), F(rnd, -9f, 9f));
                int dice = rnd.Next(100);
                if (kind == Wear.Sheet || kind == Wear.Target)
                {
                    if (kind == Wear.Target) { Lump(pb, rnd, f, big * 0.5f, 0f, _war.greyRubble); continue; }
                    if (dice < 45) { if (dice < 15) Lump(pb, rnd, f, big * 0.7f, 0f, _war.greyRubble); continue; }       // few torn plates, not a carpet of slats
                    float w = F(rnd, 0.14f, 0.5f), l = F(rnd, 0.18f, 0.75f);
                    pb.Box(f + Vector3.up * (0.012f + 0.06f * w), new Vector3(w, 0.006f, l), _war.sheet, Quaternion.Euler(F(rnd, -14f, 14f), F(rnd, 0f, 360f), F(rnd, -14f, 14f)));
                }
                else if ((kind == Wear.Brick && dice < 52) || (kind == Wear.Render && dice < 30))
                {
                    // whole and half bricks
                    float l = rnd.Next(3) == 0 ? 0.225f : F(rnd, 0.08f, 0.15f);
                    Quaternion r = rnd.Next(4) == 0 ? Spin(rnd) : lie * Quaternion.Euler(rnd.Next(3) == 0 ? 90f : 0f, 0f, 0f);
                    pb.Part(l > 0.2f ? BrickMesh(rnd.Next(5)) : ChunkMesh(rnd.Next(6)), f + Vector3.up * (0.036f + lift), r, new Vector3(l, 0.07f, 0.108f), _war.redRubble);
                }
                else if (kind == Wear.Render && dice < 70)
                {
                    // plates of the coat
                    float w = F(rnd, 0.06f, 0.24f);
                    pb.Part(w < 0.12f ? PebbleMesh(rnd.Next(5)) : ChunkMesh(rnd.Next(6)), f + Vector3.up * (0.012f + lift), lie, new Vector3(w, 0.022f, w * F(rnd, 0.5f, 0.95f)), _war.coatRubble);
                }
                else Lump(pb, rnd, f, big, lift, kind == Wear.Brick && dice < 80 ? _war.redRubble : _war.greyRubble);
            }
            // whole lumps of the wall, against its foot: nobody walks that close to a wall
            if (kind != Wear.Sheet && kind != Wear.Target && amount > 0.42f)
            {
                var wall = kind == Wear.Concrete ? _war.block : _war.brick;
                for (int i = Mathf.RoundToInt(width * (1.8f + 2.4f * amount)); i > 0; i--)
                {
                    float big = F(rnd, 0.17f, 0.27f + 0.16f * amount);
                    Vector3 p = line + along * F(rnd, -0.62f, 0.62f) * width + n * (big * F(rnd, 0.42f, 0.62f));
                    if (!Floor(p + Vector3.up * 0.6f, 1.3f, out var f) || Physics.CheckSphere(f + Vector3.up * (big * 0.5f + 0.05f) + n * 0.12f, big * 0.3f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                    pb.Part(ChunkMesh(rnd.Next(6)), f + Vector3.up * (big * 0.24f), Quaternion.Euler(F(rnd, -24f, 24f), F(rnd, 0f, 360f), F(rnd, -24f, 24f)), new Vector3(big * F(rnd, 1.0f, 1.6f), big * F(rnd, 0.6f, 0.9f), big * F(rnd, 0.8f, 1.1f)), wall);
                }
            }
            // a few bent bars in what fell out of concrete
            if (kind == Wear.Concrete && amount > 0.5f)
                for (int i = rnd.Next(1, 4); i > 0; i--)
                {
                    Vector3 a = line + along * F(rnd, -0.5f, 0.5f) * width + n * F(rnd, 0.15f, 0.8f);
                    if (!Floor(a + Vector3.up * 0.6f, 1.3f, out var f)) continue;
                    Vector3 d = Quaternion.Euler(0f, F(rnd, 0f, 360f), 0f) * Vector3.forward * F(rnd, 0.16f, 0.36f);
                    Vector3 b = f + d + Vector3.up * F(rnd, 0.03f, 0.10f), e = b + Quaternion.Euler(0f, F(rnd, -50f, 50f), 0f) * d + Vector3.up * F(rnd, -0.02f, 0.14f);
                    pb.Bar(f + Vector3.up * 0.015f, b, 0.014f, _wm.rebar);
                    pb.Bar(b, e, 0.013f, _wm.rebar);
                }
        }

        private static void Lump(Pb pb, System.Random rnd, Vector3 floor, float big, float lift, Material mat)
            => pb.Part(big < 0.07f ? PebbleMesh(rnd.Next(5)) : ChunkMesh(rnd.Next(6)), floor + Vector3.up * (big * F(rnd, 0.20f, 0.34f) + lift), Spin(rnd), new Vector3(big * F(rnd, 0.85f, 1.45f), big * F(rnd, 0.6f, 0.95f), big * F(rnd, 0.8f, 1.2f)), mat);

        /// <summary>Small broken bits on the floor: along the walls, thinner towards the middle of a room or street.</summary>
        private static void Grit(Pb pb, System.Random rnd, List<WallFace> faces, int count)
        {
            if (faces.Count == 0) return;
            for (int i = 0; i < count; i++)
            {
                var f = faces[rnd.Next(faces.Count)];
                if (f.length < 1f) continue;
                Vector3 p = f.middle + f.along * F(rnd, -0.5f, 0.5f) * f.length + f.normal * (0.05f + 3.2f * Mathf.Pow((float)rnd.NextDouble(), 2.4f));
                p.y = f.middle.y - f.height * 0.5f + 1.2f;
                if (!Floor(p, 4f, out var at)) continue;
                Lump(pb, rnd, at, Mathf.Lerp(0.018f, 0.075f, Mathf.Pow((float)rnd.NextDouble(), 2.4f)), 0f, f.kind == Wear.Brick && (i & 1) == 0 ? _war.redRubble : _war.greyRubble);
            }
        }

        /// <summary>Soot, dried mud and oil on the ground.</summary>
        private static int GroundMarks(System.Random rnd, int count)
        {
            if (_decals == null) return 0;
            var root = Child(_decals, "RS_Stains");
            int n = 0;
            for (int i = 0; i < count * 3 && n < count; i++)
            {
                Vector3 p = new Vector3(F(rnd, -26f, 26f), 2.4f, F(rnd, -26f, 26f));
                if (!Floor(p, 5f, out var at)) continue;
                var mat = n % 5 == 0 ? _wm.oil : n % 5 < 3 ? _wm.soil : _wm.soot;
                float size = mat == _wm.oil ? F(rnd, 1.2f, 2.6f) : mat == _wm.soot ? F(rnd, 2.2f, 4.6f) : F(rnd, 3f, 7f);
                var go = new GameObject("Stain_" + mat.name);
                go.transform.SetParent(root, false);
                go.transform.SetPositionAndRotation(at + Vector3.up * 0.05f, Quaternion.LookRotation(Vector3.down, Vector3.forward) * Quaternion.Euler(0f, 0f, F(rnd, 0f, 360f)));
                var dp = go.AddComponent<DecalProjector>();
                dp.material = mat;
                dp.size = new Vector3(size, size * F(rnd, 0.75f, 1.2f), 0.5f);
                dp.pivot = new Vector3(0f, 0f, 0.15f);
                dp.drawDistance = 80f;
                dp.fadeScale = 0.8f;
                dp.fadeFactor = F(rnd, 0.6f, 0.95f);
                n++;
            }
            return n;
        }

        // ============================================================================================ a wall piece with broken edges

        /// <summary>
        /// The same box with its free edges chipped. Built from rings around each face: the outer rings are cut back where a chip is
        /// missing, the rest of the face stays flat. Along each of the four sides the colliders around the edge are asked whether
        /// something joins there; if so the edge stays sharp and closed, so no light comes through between two pieces.
        /// Deep bites are reported in <paramref name="breaks"/>, so rubble lies below them.
        /// </summary>
        private static Mesh ChippedWallMesh(string name, Transform wall, System.Random rnd, float chip, float bite,
            List<(Vector3 at, Vector3 n, float width, float amount, Wear kind)> breaks, Wear kind)
        {
            Vector3 size = wall.lossyScale, centre = wall.position;
            Quaternion rot = wall.rotation;
            bool turned = size.z > size.x;                                  // built along x, the box runs along z
            Vector3 s = turned ? new Vector3(size.z, size.y, size.x) : size;
            float hx = s.x * 0.5f, hy = s.y * 0.5f, hz = s.z * 0.5f, seed = (float)rnd.NextDouble() * 900f;
            Vector3 Local(Vector3 v) => turned ? new Vector3(-v.z, v.y, v.x) : v;
            Vector3 World(Vector3 v) => centre + rot * Local(v);

            // rings from the edge inward
            float small = Mathf.Min(1f, Mathf.Min(s.x, s.y) * 0.45f / 0.24f);
            var ring = new[] { 0f, 0.035f * small, 0.085f * small, 0.15f * small, 0.24f * small };
            float reach = 0.30f * small;
            bite = Mathf.Min(bite, reach * 0.42f);
            chip = Mathf.Min(chip, Mathf.Min(hz * 0.85f, ring[4]));

            // sides: 0 = +x, 1 = +y, 2 = -x, 3 = -y. Values along each side at a fixed spacing.
            const float Step = 0.13f;
            var cut = new float[4][][];                                     // [side][face 0 = -z, 1 = +z][sample]
            var bit = new float[4][];
            var used = new List<int>[4];
            float SideLength(int k) => (k & 1) == 0 ? s.y : s.x;
            Vector2 Edge(int k, float t, float inset)                       // a point of the side, moved inward
            {
                switch (k)
                {
                    case 0: return new Vector2(hx - inset, t);
                    case 1: return new Vector2(t, hy - inset);
                    case 2: return new Vector2(-hx + inset, t);
                    default: return new Vector2(t, -hy + inset);
                }
            }
            bool Touched(Vector3 v, float r) => Physics.CheckSphere(World(v), r, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
            bool stands = Floor(centre + Vector3.up * Mathf.Min(0f, 0.3f - hy) + rot * (turned ? Vector3.right : Vector3.forward) * (hz + 0.2f), 1.2f, out _)
                || Floor(centre + Vector3.up * Mathf.Min(0f, 0.3f - hy) - rot * (turned ? Vector3.right : Vector3.forward) * (hz + 0.2f), 1.2f, out _);

            for (int k = 0; k < 4; k++)
            {
                float len = SideLength(k), half = len * 0.5f;
                int count = Mathf.Max(2, Mathf.CeilToInt(len / Step));
                var free = new[] { new bool[count + 1], new bool[count + 1] };
                var pane = new bool[count + 1];
                for (int i = 0; i <= count; i++)
                {
                    float t = Mathf.Clamp(-half + len * i / count, -half + 0.05f, half - 0.05f);
                    Vector2 o = Edge(k, t, -0.03f), e = Edge(k, t, 0.03f);
                    for (int f = 0; f < 2; f++)
                    {
                        float z = f == 0 ? -1f : 1f;
                        free[f][i] = !(k == 3 && stands)
                            && !Touched(new Vector3(o.x, o.y, z * (hz - 0.04f)), 0.02f)
                            && !Touched(new Vector3(o.x, o.y, z * (hz + 0.03f)), 0.02f)
                            && !Touched(new Vector3(e.x, e.y, z * (hz + 0.03f)), 0.02f);
                    }
                    // a pane stands in this opening: its edge must stay in the wall
                    Vector2 g = Edge(k, t, -0.06f);
                    foreach (var c in Physics.OverlapSphere(World(new Vector3(g.x, g.y, 0f)), 0.09f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                        if (c.transform != wall && c.name.StartsWith("Glass")) pane[i] = true;
                }

                float Along(int i) => -half + len * i / count;
                List<Vector3> Places(float every, float lo, float hi, float depth)  // x = where, y = half width, z = depth
                {
                    var list = new List<Vector3>();
                    int m = Mathf.RoundToInt(len / every * F(rnd, 0.6f, 1.3f));
                    for (int i = 0; i < m; i++)
                        list.Add(new Vector3(F(rnd, -half, half), F(rnd, lo, hi), depth * Mathf.Lerp(0.22f, 1f, Mathf.Pow((float)rnd.NextDouble(), 1.5f))));
                    return list;
                }
                float Value(List<Vector3> places, float t, float salt)
                {
                    float v = 0f;
                    foreach (var c in places)
                        v = Mathf.Max(v, c.z * Mathf.Clamp01((c.y - Mathf.Abs(t - c.x)) / (c.y * 0.62f)) * (0.72f + 0.5f * Mathf.PerlinNoise(t * 8.3f + salt, seed)));
                    return v;
                }
                var big = Places(1.5f, 0.10f, 0.38f, bite);
                bit[k] = new float[count + 1];
                cut[k] = new[] { new float[count + 1], new float[count + 1] };
                for (int f = 0; f < 2; f++)
                {
                    var chips = Places(0.55f, 0.06f, 0.34f, chip);
                    for (int i = 0; i <= count; i++)
                    {
                        bool open = free[f][i] && free[f][Mathf.Max(0, i - 1)] && free[f][Mathf.Min(count, i + 1)];
                        if (!open) continue;
                        float t = Along(i), v = 0.008f + 0.020f * Mathf.PerlinNoise(t * 3.3f + seed, k * 7.7f + f * 3.1f) + Value(chips, t, k * 5f + f);
                        cut[k][f][i] = Mathf.Min(chip, v) * (pane[i] ? 0.35f : 1f);
                    }
                }
                for (int i = 0; i <= count; i++)
                    if (cut[k][0][i] > 0f && cut[k][1][i] > 0f && !pane[i]) bit[k][i] = Mathf.Min(bite, 0.4f * bite * Mathf.PerlinNoise(Along(i) * 1.9f + seed, k * 3.3f) + Value(big, Along(i), k * 9f));
                used[k] = new List<int>();
                for (int i = 0; i <= count; i++)
                {
                    bool open = false;
                    for (int j = Mathf.Max(0, i - 1); j <= Mathf.Min(count, i + 1); j++) open |= cut[k][0][j] > 0f || cut[k][1][j] > 0f;
                    if (open || i == 0 || i == count || i % 8 == 0) used[k].Add(i);
                }
                if (breaks != null && (k & 1) == 0)
                    foreach (var c in big)
                        if (c.z > bite * 0.7f && bite > 0.08f && Read(bit[k], c.x, half) > bite * 0.5f)
                            breaks.Add((World(new Vector3(k == 0 ? hx : -hx, c.x, (rnd.Next(2) * 2 - 1) * hz)), rot * Local(new Vector3(0f, 0f, 1f)) * (rnd.Next(2) * 2 - 1), 0.5f, 0.24f, kind));
            }

            float Read(float[] a, float t, float half)
            {
                float u = Mathf.Clamp01((t + half) / (2f * half)) * (a.Length - 1);
                int i = Mathf.Min((int)u, a.Length - 2);
                return Mathf.Lerp(a[i], a[i + 1], u - i);
            }
            float Fall(float d) => d >= reach ? 0f : (1f - d / reach) * (1f - d / reach);
            Vector3 Point(Vector2 q, int f)
            {
                float r = hx - q.x, u = hy - q.y, l = q.x + hx, d = q.y + hy;
                float x = q.x - Read(bit[0], q.y, hy) * Fall(r) + Read(bit[2], q.y, hy) * Fall(l);
                float y = q.y - Read(bit[1], q.x, hx) * Fall(u) + Read(bit[3], q.x, hx) * Fall(d);
                float c = Mathf.Max(Read(cut[0][f], q.y, hy) - r, Read(cut[1][f], q.x, hx) - u, Read(cut[2][f], q.y, hy) - l, Read(cut[3][f], q.x, hx) - d);
                if (c > 0.012f) c = Mathf.Max(0.004f, c + (Mathf.PerlinNoise(q.x * 21f + seed, q.y * 21f + f * 9f) - 0.5f) * 0.022f);
                return new Vector3(x, y, (f == 0 ? -1f : 1f) * (hz - Mathf.Clamp(c, 0f, hz * 0.88f)));
            }

            var v3 = new List<Vector3>();
            var tri = new List<int>();
            var known = new Dictionary<(int, int, int, int, int, int), int>();
            void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
            {
                Vector3 m = Vector3.Cross(b - a, c - a);
                if (m.sqrMagnitude < 1e-12f) return;
                if (Vector3.Dot(m, outward) < 0f) { (b, c) = (c, b); m = -m; }
                m.Normalize();
                foreach (var p in new[] { a, b, c })                        // corners with the same direction are shared: the flat part stays small
                {
                    var key = (Mathf.RoundToInt(p.x * 5000f), Mathf.RoundToInt(p.y * 5000f), Mathf.RoundToInt(p.z * 5000f), Mathf.RoundToInt(m.x * 60f), Mathf.RoundToInt(m.y * 60f), Mathf.RoundToInt(m.z * 60f));
                    if (!known.TryGetValue(key, out int at)) { at = v3.Count; v3.Add(p); known[key] = at; }
                    tri.Add(at);
                }
            }
            Vector3[] outs = { Vector3.right, Vector3.up, Vector3.left, Vector3.down };
            for (int k = 0; k < 4; k++)
            {
                float half = SideLength(k) * 0.5f;
                int last = bit[k].Length - 1;
                Vector2 At(int i, int r)
                {
                    float t = -half + 2f * half * i / last;
                    return Edge(k, t * (half - ring[r]) / half, ring[r]);
                }
                for (int q = 0; q + 1 < used[k].Count; q++)
                {
                    int i = used[k][q], j = used[k][q + 1];
                    for (int f = 0; f < 2; f++)
                    {
                        Vector3 face = new Vector3(0f, 0f, f == 0 ? -1f : 1f), hint = face + outs[k] * 0.4f;
                        for (int r = 0; r < 4; r++)
                        {
                            Vector3 a = Point(At(i, r), f), b = Point(At(j, r), f), c = Point(At(j, r + 1), f), d = Point(At(i, r + 1), f);
                            Tri(a, b, c, hint);
                            Tri(a, c, d, hint);
                        }
                        Tri(Point(At(i, 4), f), Point(At(j, 4), f), Point(Vector2.zero, f), face);
                    }
                    // through the thickness: rough where stone is missing
                    Vector3 Core(int at, int m)
                    {
                        Vector3 a = Point(At(at, 0), 0), b = Point(At(at, 0), 1), p = Vector3.Lerp(a, b, m / 3f);
                        float lost = bit[k][at] + 0.5f * Mathf.Max(cut[k][0][at], cut[k][1][at]);
                        if (m == 0 || m == 3 || at == 0 || at == last || lost < 0.015f) return p;
                        return p - outs[k] * Mathf.Min(0.035f, lost) * Mathf.PerlinNoise(at * 1.7f + seed, m * 3.1f + k);
                    }
                    for (int m = 0; m < 3; m++)
                    {
                        Vector3 a = Core(i, m), b = Core(j, m), c = Core(j, m + 1), d = Core(i, m + 1);
                        Tri(a, b, c, outs[k]);
                        Tri(a, c, d, outs[k]);
                    }
                }
            }
            for (int i = 0; i < v3.Count; i++) v3[i] = Local(v3[i]);
            return UnitMesh(name, v3, tri, size);
        }
    }
}
#endif
