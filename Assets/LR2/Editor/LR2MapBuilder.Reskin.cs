using System.Collections.Generic;
using System.IO;
using LR2.Combat;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using LR2.Rendering;
using static LR2.EditorTools.LR2EditorUtil;

namespace LR2.EditorTools
{
    /// <summary>
    /// B214 map overhaul (user 12-13: "some props and buildings are not fitting, either make textures or find objects that
    /// are more fitting and regen all maps"). A visual-only pass, run on each map after its cover points and before its
    /// minimap:
    /// - the hand-painted pirate-pack props (wooden barrels, crates, tables, chairs, lanterns, lantern posts, wooden cranes,
    ///   boats) become realistic AbandonedFactory drums or procedural builds (steel desk, lockers, workbench, AC unit,
    ///   generators, console, pallet loads, lamp posts, lattice cranes, barges) fitted to the old visual bounds;
    /// - generated tileable textures (high-rise facades, painted render over brick, brick, concrete block, paving slabs,
    ///   floor planks, painted crate boards, hazard stripes) and better pack textures replace misfit surfaces.
    /// The maps are also the HLI research bench, so nothing a player or bot touches may change: no collider, collider
    /// layer, object name, NavMesh, nav obstacle, destructible, spawn, cover or tactical value, and no draw from the build
    /// RNG _rnd. New geometry has no colliders; a collider whose impact surface came from a replaced material or renderer
    /// gets that surface pinned first. LR2MapGameplayFingerprint before/after must show 0 differences.
    /// </summary>
    public static partial class LR2MapBuilder
    {
        private enum RsMap { Saltworks, Deadsector, Foundry, TestRange, Menu }

        private const string GenTexDir = "Assets/LR2/Materials/Environment/Generated";
        private const string AFTexDir = "Assets/LeartesStudios/AbandonedFactory/HDRP/Art/Textures/";
        private const float SaltworksWaterY = -1.3f;
        private static RsMats _rm;
        private static Mesh _cubeMesh, _cylMesh;

        private sealed class RsMats
        {
            public Material planks, crateBody, crateFrame, stencil, palletWood, steelGrey, steelBlue, steelOlive, acPaint, grille,
                deskTop, toolRed, rubber, lens, lampBody, cardboard, tape, sack, craneYellow, cabWhite, hullPaint, glassDark, hazard,
                dsAsphalt, dsPaving, dsRenderWhite, dsRenderOchre, dsRenderGrey, dsBrick, dsPlinth, dsFacadeA, dsFacadeB,
                fdFloor, fdTrench, trCourt, trConcrete, trLine, trBlock, paintGrey, paintBlue, paintOlive, paintYellow, paintGreen;
        }

        // ============================================================================================ entry

        /// <summary>B214 reskin of one map (or the menu set). Call after GenerateCoverPoints and before BuildMinimap.</summary>
        private static void ReskinMap(RsMap map, Transform root)
        {
            if (root == null || _m == null) return;
            EnsureReskinAssets();
            int props = ReskinProps(root, map);
            int surf = SwapMaterialUnder(root, _m.wood, _rm.planks);
            switch (map)
            {
                case RsMap.Saltworks: surf += WearMap("Saltworks", 5501); break;                                  // B255
                case RsMap.Deadsector: surf += ReskinDeadsector(); surf += WearMap("Deadsector", 5502); break;
                case RsMap.Foundry: surf += ReskinFoundry(); surf += WearMap("Foundry", 5503); break;
                case RsMap.TestRange: surf += ReskinTestRange(); break;
            }
            Debug.Log($"[LR2] B214 reskin {map}: {props} props re-dressed, {surf} surfaces re-textured (visual only)");
        }

        private static void EnsureReskinAssets()
        {
            if (_cubeMesh == null) _cubeMesh = PrimitiveMesh(PrimitiveType.Cube);
            if (_cylMesh == null) _cylMesh = PrimitiveMesh(PrimitiveType.Cylinder);
            if (_rm != null && _rm.planks != null && _rm.trBlock != null) return;

            // Generated tileable sets (cached as PNG; change a name to regenerate it).
            var planks = GenTextureSet("T_LR2_Gen1_FloorPlanks", 1024, 1.2f, 0.8f, g => FillPlanks(g, 1.2f, 8, 11, false, default));
            var crate = GenTextureSet("T_LR2_Gen1_CrateBoards", 512, 0.6f, 0.8f, g => FillPlanks(g, 0.6f, 4, 23, true, new Color(0.3f, 0.33f, 0.22f)));
            var facA = GenTextureSet("T_LR2_Gen1_FacadeA", 1024, 12f, 0.35f, g => FillFacade(g, 101));
            var facB = GenTextureSet("T_LR2_Gen1_FacadeB", 1024, 12f, 0.35f, g => FillFacade(g, 202));
            var brick = GenTextureSet("T_LR2_Gen1_Brick", 1024, 0.9f, 0.7f, g => FillMasonry(g, 0.9f, 4, 12, 0.01f,
                new Color(0.47f, 0.27f, 0.2f), new Color(0.38f, 0.22f, 0.17f), new Color(0.5f, 0.48f, 0.45f), 0.12f, 31, 0.012f, 0.22f, true, 0f));
            var block = GenTextureSet("T_LR2_Gen1_ConcreteBlock", 1024, 1.2f, 0.7f, g => FillMasonry(g, 1.2f, 3, 6, 0.01f,
                new Color(0.62f, 0.62f, 0.6f), new Color(0.54f, 0.54f, 0.52f), new Color(0.5f, 0.49f, 0.46f), 0f, 37, 0.012f, 0.25f, true, 0f));
            var paving = GenTextureSet("T_LR2_Gen1_Paving", 1024, 2.4f, 0.7f, g => FillMasonry(g, 2.4f, 4, 4, 0.008f,
                new Color(0.63f, 0.62f, 0.59f), new Color(0.55f, 0.54f, 0.52f), new Color(0.26f, 0.25f, 0.24f), 0f, 43, 0.006f, 0.3f, false, 0.3f));
            var rWhite = GenTextureSet("T_LR2_Gen1_RenderWhite", 1024, 3.6f, 0.7f, g => FillRender(g, new Color(0.8f, 0.78f, 0.72f), 51));
            var rOchre = GenTextureSet("T_LR2_Gen1_RenderOchre", 1024, 3.6f, 0.7f, g => FillRender(g, new Color(0.74f, 0.63f, 0.46f), 52));
            var rGrey = GenTextureSet("T_LR2_Gen1_RenderGrey", 1024, 3.6f, 0.7f, g => FillRender(g, new Color(0.57f, 0.62f, 0.65f), 53));
            var hazard = GenTextureSet("T_LR2_Gen1_Hazard", 512, 0.5f, 0.6f, g => FillHazard(g, 61));
            var paint = GenTextureSet("T_LR2_Gen1_PaintedMetal", 1024, 1.5f, 0.4f, g => FillPaintedMetal(g, 1.5f, 71));

            var r = new RsMats
            {
                planks = GenMat("M_LR2_RS_FloorPlanks", planks, 1.2f, Color.white),
                // small yawed props map the texture per face (UV0): world-space triplanar would run the boards diagonally
                crateBody = GenMat("M_LR2_RS_CrateBoards", crate, 0.6f, Color.white, false),
                crateFrame = GenMat("M_LR2_RS_CrateFrame", crate, 0.6f, new Color(0.7f, 0.7f, 0.68f), false),
                palletWood = GenMat("M_LR2_RS_PalletWood", planks, 0.6f, new Color(0.9f, 0.84f, 0.74f), false),
                hazard = GenMat("M_LR2_RS_Hazard", hazard, 0.5f, Color.white, false),
                dsFacadeA = GenMat("M_LR2_DS_FacadeA", facA, 12f, Color.white),
                dsFacadeB = GenMat("M_LR2_DS_FacadeB", facB, 12f, new Color(0.9f, 0.88f, 0.84f)),
                dsBrick = GenMat("M_LR2_DS_Brick", brick, 0.9f, Color.white),
                dsPaving = GenMat("M_LR2_DS_Paving", paving, 2.4f, Color.white),
                dsRenderWhite = GenMat("M_LR2_DS_RenderWhite", rWhite, 3.6f, Color.white),
                dsRenderOchre = GenMat("M_LR2_DS_RenderOchre", rOchre, 3.6f, Color.white),
                dsRenderGrey = GenMat("M_LR2_DS_RenderGrey", rGrey, 3.6f, Color.white),
                trBlock = GenMat("M_LR2_TR_ConcreteBlock", block, 1.2f, Color.white),
                // Smooth painted sheet metal for furniture and machine housings. Its streaks run down in world space, so
                // triplanar mapping stays correct at any yaw. (The Tilemetal sets carry corrugation in their normal maps.)
                paintGrey = GenMat("M_LR2_RS_PaintGrey", paint, 1.5f, new Color(0.66f, 0.68f, 0.67f)),
                paintBlue = GenMat("M_LR2_RS_PaintBlue", paint, 1.5f, new Color(0.4f, 0.5f, 0.62f)),
                paintOlive = GenMat("M_LR2_RS_PaintOlive", paint, 1.5f, new Color(0.4f, 0.45f, 0.3f)),
                paintYellow = GenMat("M_LR2_RS_PaintYellow", paint, 1.5f, new Color(0.88f, 0.66f, 0.18f)),
                paintGreen = GenMat("M_LR2_RS_PaintGreen", paint, 1.5f, new Color(0.38f, 0.52f, 0.45f)),

                // Unused AbandonedFactory sets (Tilemetal2-7 share file names, so they load by folder).
                steelGrey = PhotoMatAF("M_LR2_RS_SteelGrey", "Tilemetal2", "T_Tilemetal_BC", "T_Tilemetal_N", "T_Tilemetal_ORM", false, 0.8f, new Color(0.72f, 0.74f, 0.76f)),
                steelBlue = PhotoMatAF("M_LR2_RS_SteelBlue", "Tilemetal6", "T_Tilemetal_BC", "T_Tilemetal_N", "T_Tilemetal_ORM", false, 0.8f, new Color(0.52f, 0.62f, 0.72f)),
                steelOlive = PhotoMatAF("M_LR2_RS_SteelOlive", "Tilemetal3", "T_Tilemetal_BC", "T_Tilemetal_N", "T_Tilemetal_ORM", false, 0.8f, new Color(0.56f, 0.64f, 0.42f)),
                acPaint = PhotoMatAF("M_LR2_RS_ACPaint", "Tilemetal7", "T_Tilemetal_BC", "T_Tilemetal_N", "T_Tilemetal_ORM", false, 0.8f, new Color(0.9f, 0.89f, 0.84f)),
                dsAsphalt = PhotoMatAF("M_LR2_DS_Asphalt", "Asphalt", "T_Asphalt_BC", "T_Asphalt_N", "T_Asphalt_ORM", false, 0.2f, new Color(0.82f, 0.82f, 0.8f)),
                fdTrench = PhotoMatAF("M_LR2_FD_TrenchFloor", "Asphalt", "T_Asphalt_BC", "T_Asphalt_N", "T_Asphalt_ORM", false, 0.25f, new Color(0.62f, 0.62f, 0.6f)),
                trCourt = PhotoMatAF("M_LR2_TR_Court", "Asphalt2", "T_Asphalt2_BC", "T_Asphalt2_N", "T_Asphalt2_ARD", true, 0.33f, new Color(0.92f, 0.92f, 0.9f)),
                craneYellow = PhotoMat("M_LR2_RS_CraneYellow", "T_Steel_BC", "T_Steel_N", "T_Steel_ORM", false, 0.5f, new Color(0.96f, 0.7f, 0.16f)),
                cabWhite = PhotoMat("M_LR2_RS_CabWhite", "T_Steel_BC", "T_Steel_N", "T_Steel_ORM", false, 0.5f, new Color(0.86f, 0.86f, 0.83f)),
                hullPaint = PhotoMat("M_LR2_RS_HullPaint", "T_Steel_BC", "T_Steel_N", "T_Steel_ORM", false, 0.4f, new Color(0.2f, 0.22f, 0.24f)),
                fdFloor = PhotoMat("M_LR2_FD_Floor", "T_Concrete_BC", "T_Concrete_N", "T_Concrete_ORM", false, 0.3f, new Color(0.5f, 0.51f, 0.5f)),
                trConcrete = PhotoMat("M_LR2_TR_Concrete", "T_Concrete_BC", "T_Concrete_N", "T_Concrete_ORM", false, 0.36f, new Color(0.68f, 0.69f, 0.68f)),
                dsPlinth = PhotoMat("M_LR2_DS_Plinth", "T_Concrete_BC", "T_Concrete_N", "T_Concrete_ORM", false, 0.5f, new Color(0.42f, 0.43f, 0.42f)),

                stencil = PlainMat("M_LR2_RS_Stencil", new Color(0.74f, 0.69f, 0.52f), 0.3f),
                grille = PlainMat("M_LR2_RS_Grille", new Color(0.1f, 0.1f, 0.11f), 0.35f, 0.6f),
                deskTop = PlainMat("M_LR2_RS_DeskTop", new Color(0.17f, 0.16f, 0.15f), 0.45f),
                toolRed = PlainMat("M_LR2_RS_ToolRed", new Color(0.52f, 0.08f, 0.06f), 0.45f, 0.3f),
                rubber = PlainMat("M_LR2_RS_Rubber", new Color(0.035f, 0.035f, 0.035f), 0.25f),
                lens = PlainMat("M_LR2_RS_Lens", new Color(0.78f, 0.77f, 0.7f), 0.8f),
                lampBody = PlainMat("M_LR2_RS_LampBody", new Color(0.8f, 0.6f, 0.1f), 0.4f),
                cardboard = PlainMat("M_LR2_RS_Cardboard", new Color(0.56f, 0.44f, 0.3f), 0.15f),
                tape = PlainMat("M_LR2_RS_Tape", new Color(0.64f, 0.52f, 0.36f), 0.55f),
                sack = PlainMat("M_LR2_RS_Sack", new Color(0.8f, 0.78f, 0.72f), 0.1f),
                glassDark = PlainMat("M_LR2_RS_GlassDark", new Color(0.04f, 0.05f, 0.06f), 0.92f),
                trLine = PlainMat("M_LR2_TR_LinePaint", new Color(0.86f, 0.86f, 0.82f), 0.35f),
            };
            _rm = r;
        }

        private static Mesh PrimitiveMesh(PrimitiveType t)
        {
            var go = GameObject.CreatePrimitive(t);
            var mesh = go.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(go);
            return mesh;
        }

        // ============================================================================================ props

        private static int ReskinProps(Transform root, RsMap map)
        {
            var insts = new List<GameObject>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject)) insts.Add(t.gameObject);
            int n = 0;
            foreach (var go in insts)
            {
                if (go == null) continue;
                string src = Path.GetFileNameWithoutExtension(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go) ?? "");
                var parent = go.transform.parent;
                // FittedPackProp: a collider root (BoxCollider + SurfaceIdentifier) with the pack mesh as its "Mesh" child
                if (go.name == "Mesh" && parent != null && parent.GetComponent<BoxCollider>() != null && parent.GetComponent<SurfaceIdentifier>() != null)
                {
                    if (ReskinFittedProp(parent, go, src)) n++;
                    continue;
                }
                bool done = false;
                switch (src)
                {
                    case "SM_Barrel_01": done = SwapToPackVisual(go, "SM_Barrel_1"); break;     // red drum: SM_Barrel_01 is the explosive one
                    case "SM_Barrel_02":
                    case "SM_Barrel_03":
                    case "SM_Barrel_04": done = SwapToPackVisual(go, "SM_Barrel"); break;
                    case "SM_Crate_01":
                    case "SM_Crate_02":
                    case "SM_Crate_03": done = ProxyInBounds(go, CrateParts); break;
                    case "SM_Chair_01":
                    case "SM_Chair_02": done = ProxyInBounds(go, ChairParts); break;
                    case "SM_Lantern_01":
                    case "SM_Lantern_02":
                    case "SM_Lantern_03":
                        done = parent != null && parent.name.StartsWith("LampPole") ? ProxyInBounds(go, LampHeadParts) : ProxyInBounds(go, LanternParts);
                        break;
                    case "SM_Lantern_Pole": done = ReskinLampPost(go); break;
                    case "SM_Crane_01": done = ReskinCrane(go, map, false); break;
                    case "SM_Crane_02": done = ReskinCrane(go, map, true); break;
                    case "SM_Boat": done = ReskinVessel(go, false); break;
                    case "SM_Ship_Part_01": done = ReskinVessel(go, true); break;
                    case "SM_Jersey":
                        if (map == RsMap.Menu || !EnsureWornMats()) break;
                        int bar = n;
                        done = ProxyInBounds(go, (pb, b) => BrokenBarrierParts(pb, b, bar));   // B253
                        break;
                    case "SM_ConcreteColumn":
                        if (map != RsMap.TestRange) break;
                        int post = n;
                        done = EnsureWornMats() ? ProxyInBounds(go, (pb, b) => BrokenColumnParts(pb, b, post)) : AddHazardBands(go);   // B253
                        break;
                }
                if (done) n++;
            }
            return n;
        }

        private static bool ReskinFittedProp(Transform root, GameObject mesh, string src)
        {
            System.Action<Pb, Bounds> parts;
            switch (root.name)
            {
                case "Desk": parts = DeskParts; break;
                case "Workbench": parts = WorkbenchParts; break;
                case "Lockers": parts = LockerParts; break;
                case "ACUnit": parts = ACParts; break;
                case "GeneratorW":
                case "GeneratorE": parts = GeneratorParts; break;
                case "ControlConsole": parts = ConsoleParts; break;
                case "Goods": parts = BoxLoadParts; break;
                case "GoodsPallet": parts = SackLoadParts; break;
                default:
                    if (!src.StartsWith("SM_Crate_")) return false;
                    parts = CrateParts;
                    break;
            }
            var bc = root.GetComponent<BoxCollider>();
            var b = new Bounds(bc.center, bc.size);
            int layer = mesh.layer;
            var flags = GameObjectUtility.GetStaticEditorFlags(mesh);
            Object.DestroyImmediate(mesh);
            var pb = new Pb();
            parts(pb, b);
            return pb.Build("RS_Visual", root, layer, flags) != null;
        }

        /// <summary>Hides a pack prop's own renderers and puts another pack prefab (colliders stripped) in the same bounds.</summary>
        private static bool SwapToPackVisual(GameObject inst, string packPrefab)
        {
            var rs = OwnPrefabRenderers(inst);
            var prefab = FindPackPrefab(packPrefab);
            if (rs.Count == 0 || prefab == null || !LocalBounds(inst.transform, rs, out var b)) return false;
            int layer = rs[0].gameObject.layer;
            var flags = GameObjectUtility.GetStaticEditorFlags(inst);
            StripVisuals(inst, rs);
            var vis = (GameObject)PrefabUtility.InstantiatePrefab(prefab, inst.transform);
            vis.name = "RS_" + packPrefab;
            foreach (var col in vis.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);
            vis.transform.localPosition = Vector3.zero;
            vis.transform.localRotation = Quaternion.identity;
            vis.transform.localScale = Vector3.one;
            var vr = new List<Renderer>(vis.GetComponentsInChildren<Renderer>(true));
            if (LocalBounds(inst.transform, vr, out var vb))
            {
                float sxz = Mathf.Min(b.size.x / Mathf.Max(0.01f, vb.size.x), b.size.z / Mathf.Max(0.01f, vb.size.z));
                vis.transform.localScale = new Vector3(sxz, b.size.y / Mathf.Max(0.01f, vb.size.y), sxz);
                LocalBounds(inst.transform, vr, out vb);
                vis.transform.localPosition = new Vector3(b.center.x - vb.center.x, b.min.y - vb.min.y, b.center.z - vb.center.z);
            }
            foreach (var t in vis.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = layer;
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, flags);
            }
            return true;
        }

        /// <summary>Hides a pack prop's own renderers and builds a procedural visual in their bounds (prop-local space).</summary>
        private static bool ProxyInBounds(GameObject inst, System.Action<Pb, Bounds> parts)
        {
            var rs = OwnPrefabRenderers(inst);
            if (rs.Count == 0 || !LocalBounds(inst.transform, rs, out var b)) return false;
            int layer = rs[0].gameObject.layer;
            var flags = GameObjectUtility.GetStaticEditorFlags(inst);
            StripVisuals(inst, rs);
            var pb = new Pb();
            parts(pb, b);
            return pb.Build("RS_Visual", inst.transform, layer, flags) != null;
        }

        private static bool ReskinLampPost(GameObject inst)
        {
            var rs = OwnPrefabRenderers(inst);
            if (rs.Count == 0 || !LocalBounds(inst.transform, rs, out var b)) return false;
            // the post stands where the tallest collider is, so it matches what players bump into
            Vector2 post = new Vector2(b.center.x, b.center.z);
            float best = -1f;
            foreach (var c in inst.GetComponentsInChildren<Collider>(true))
            {
                if (c.isTrigger || !c.enabled) continue;
                var cb = c.bounds;
                if (cb.size.y <= best) continue;
                best = cb.size.y;
                var lc = inst.transform.InverseTransformPoint(cb.center);
                post = new Vector2(lc.x, lc.z);
            }
            int layer = rs[0].gameObject.layer;
            var flags = GameObjectUtility.GetStaticEditorFlags(inst);
            StripVisuals(inst, rs);
            var pb = new Pb();
            LampPostParts(pb, b, post);
            return pb.Build("RS_Visual", inst.transform, layer, flags) != null;
        }

        private static bool ReskinCrane(GameObject inst, RsMap map, bool second)
        {
            var rs = OwnPrefabRenderers(inst);
            if (rs.Count == 0) return false;
            float baseY = float.MaxValue;
            foreach (var r in rs) baseY = Mathf.Min(baseY, r.bounds.min.y);
            int layer = rs[0].gameObject.layer;
            var flags = GameObjectUtility.GetStaticEditorFlags(inst);
            StripVisuals(inst, rs);
            var pb = new Pb();
            Vector3 pos = inst.transform.position;
            float yaw;
            if (map == RsMap.Saltworks)
            {
                // the wooden dock cranes stood in the water: a floating crane barge moored along the quay instead
                FloatingCraneParts(pb);
                pos = new Vector3(pos.x, SaltworksWaterY, Mathf.Max(pos.z, 31f));
                yaw = second ? 0f : 180f;
            }
            else
            {
                TowerCraneParts(pb);
                pos.y = baseY;
                Vector2 rad = new Vector2(pos.x, pos.z).normalized, tan = new Vector2(-rad.y, rad.x) * (second ? -1f : 1f);
                Vector2 dir = (tan * Mathf.Cos(25f * Mathf.Deg2Rad) - rad * Mathf.Sin(25f * Mathf.Deg2Rad)).normalized;
                yaw = Mathf.Atan2(-dir.y, dir.x) * Mathf.Rad2Deg;   // jib (local +X) along the boundary, angled 25 deg in
            }
            var vis = pb.Build("RS_Crane", inst.transform, layer, flags);
            if (vis == null) return false;
            PlaceWorld(vis.transform, pos, Quaternion.Euler(0f, yaw, 0f));
            return true;
        }

        private static bool ReskinVessel(GameObject inst, bool wreck)
        {
            var rs = OwnPrefabRenderers(inst);
            if (rs.Count == 0) return false;
            int layer = rs[0].gameObject.layer;
            var flags = GameObjectUtility.GetStaticEditorFlags(inst);
            StripVisuals(inst, rs);
            var pb = new Pb();
            if (wreck) BargeParts(pb, 18f, 6.5f, 1.6f, 1.0f, false, true);
            else BargeParts(pb, 9f, 3.4f, 1.0f, 0.8f, true, false);
            var vis = pb.Build("RS_Vessel", inst.transform, layer, flags);
            if (vis == null) return false;
            Vector3 p = inst.transform.position;
            float yaw = inst.transform.eulerAngles.y;
            PlaceWorld(vis.transform, new Vector3(p.x, SaltworksWaterY - (wreck ? 0.7f : 0f), p.z), Quaternion.Euler(wreck ? 4f : 0f, yaw, wreck ? 9f : 0f));
            return true;
        }

        private static bool AddHazardBands(GameObject inst)
        {
            var rs = OwnPrefabRenderers(inst);
            if (rs.Count == 0 || !LocalBounds(inst.transform, rs, out var b) || b.size.y < 1.5f) return false;
            var pb = new Pb();
            // The mesh can lean or flare, so each band is fitted to the cross-section at its own height, not to the whole bounds.
            float[] ys = { b.min.y + 0.13f, b.min.y + Mathf.Min(1.1f, b.size.y * 0.45f) };
            float[] hs = { 0.26f, 0.3f };
            for (int k = 0; k < 2; k++)
            {
                if (!SliceXZ(inst.transform, rs, ys[k] - hs[k] * 0.4f, out Vector2 lo, out Vector2 hi)) continue;
                if (SliceXZ(inst.transform, rs, ys[k] + hs[k] * 0.4f, out Vector2 lo2, out Vector2 hi2)) { lo = Vector2.Min(lo, lo2); hi = Vector2.Max(hi, hi2); }
                Vector2 size = hi - lo + new Vector2(0.03f, 0.03f);
                if (size.x > b.size.x * 0.8f + 0.05f && size.y > b.size.z * 0.8f + 0.05f && b.size.x > 1.2f) continue;   // not a shaft at this height
                pb.Box(new Vector3((lo.x + hi.x) * 0.5f, ys[k], (lo.y + hi.y) * 0.5f), new Vector3(size.x, hs[k], size.y), _rm.hazard);
            }
            if (pb.Count == 0) return false;
            return pb.Build("RS_HazardBands", inst.transform, rs[0].gameObject.layer, GameObjectUtility.GetStaticEditorFlags(inst)) != null;
        }

        /// <summary>XZ extent, in the space of <paramref name="space"/>, of the renderers' cross-section at local height y.</summary>
        private static bool SliceXZ(Transform space, List<Renderer> rs, float y, out Vector2 min, out Vector2 max)
        {
            min = new Vector2(float.MaxValue, float.MaxValue);
            max = new Vector2(float.MinValue, float.MinValue);
            bool any = false;
            foreach (var r in rs)
            {
                var mf = r != null ? r.GetComponent<MeshFilter>() : null;
                if (mf == null || mf.sharedMesh == null) continue;
                Vector3[] vs;
                int[] ts;
                try { vs = mf.sharedMesh.vertices; ts = mf.sharedMesh.triangles; }
                catch (System.Exception) { continue; }
                Matrix4x4 m = space.worldToLocalMatrix * r.transform.localToWorldMatrix;
                for (int i = 0; i < vs.Length; i++) vs[i] = m.MultiplyPoint3x4(vs[i]);
                for (int t = 0; t + 2 < ts.Length; t += 3)
                for (int e = 0; e < 3; e++)
                {
                    Vector3 a = vs[ts[t + e]], c = vs[ts[t + (e + 1) % 3]];
                    if ((a.y - y) * (c.y - y) > 0f || Mathf.Abs(a.y - c.y) < 1e-6f) continue;
                    Vector3 p = Vector3.Lerp(a, c, (y - a.y) / (c.y - a.y));
                    min = Vector2.Min(min, new Vector2(p.x, p.z));
                    max = Vector2.Max(max, new Vector2(p.x, p.z));
                    any = true;
                }
            }
            return any;
        }

        private static void PlaceWorld(Transform t, Vector3 pos, Quaternion rot)
        {
            t.SetPositionAndRotation(pos, rot);
            Vector3 ps = t.parent != null ? t.parent.lossyScale : Vector3.one;
            t.localScale = new Vector3(1f / Mathf.Max(1e-4f, ps.x), 1f / Mathf.Max(1e-4f, ps.y), 1f / Mathf.Max(1e-4f, ps.z));
        }

        private static List<Renderer> OwnPrefabRenderers(GameObject inst)
        {
            var list = new List<Renderer>();
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
                if (!(r is ParticleSystemRenderer) && PrefabUtility.IsPartOfPrefabInstance(r) && PrefabUtility.GetOutermostPrefabInstanceRoot(r) == inst)
                    list.Add(r);
            return list;
        }

        /// <summary>Bounds of the renderers' meshes in <paramref name="space"/>'s local coordinates (scale included).</summary>
        private static bool LocalBounds(Transform space, List<Renderer> rs, out Bounds b)
        {
            b = default;
            bool has = false;
            Matrix4x4 inv = space.worldToLocalMatrix;
            foreach (var r in rs)
            {
                if (r == null || r is ParticleSystemRenderer) continue;
                Mesh mesh = null;
                if (r is MeshRenderer) { var mf = r.GetComponent<MeshFilter>(); if (mf != null) mesh = mf.sharedMesh; }
                else if (r is SkinnedMeshRenderer smr) mesh = smr.sharedMesh;
                Bounds src = mesh != null ? mesh.bounds : r.bounds;
                Matrix4x4 m = mesh != null ? inv * r.transform.localToWorldMatrix : inv;
                Vector3 c = src.center, e = src.extents;
                for (int i = 0; i < 8; i++)
                {
                    var p = m.MultiplyPoint3x4(c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z));
                    if (!has) { b = new Bounds(p, Vector3.zero); has = true; }
                    else b.Encapsulate(p);
                }
            }
            return has;
        }

        /// <summary>Removes a prop's own renderers (and LOD group). Its colliders, names and components stay.</summary>
        private static void StripVisuals(GameObject inst, List<Renderer> rs)
        {
            PinSurfaces(inst);
            foreach (var lod in inst.GetComponentsInChildren<LODGroup>(true))
                if (PrefabUtility.IsPartOfPrefabInstance(lod)) Object.DestroyImmediate(lod);
            foreach (var r in rs)
            {
                if (r == null) continue;
                var mf = r.GetComponent<MeshFilter>();
                Object.DestroyImmediate(r);
                if (mf != null) Object.DestroyImmediate(mf);
            }
        }

        /// <summary>
        /// Bullets and footsteps resolve a collider's surface from a SurfaceIdentifier, else from material and object-name
        /// keywords (SurfaceDetector). Before a renderer or material under <paramref name="go"/> changes, every collider there
        /// that has no SurfaceIdentifier gets one with the surface it resolves to now, so impacts sound and look the same.
        /// </summary>
        private static void PinSurfaces(GameObject go)
        {
            var pending = new List<(Collider c, SurfaceType s)>();
            foreach (var c in go.GetComponentsInChildren<Collider>(true))
                if (c.GetComponentInParent<SurfaceIdentifier>(true) == null && c.GetComponent<Hitbox>() == null)
                    pending.Add((c, SurfaceDetector.Detect(c)));
            foreach (var (c, s) in pending)
                if (c.GetComponent<SurfaceIdentifier>() == null) c.gameObject.AddComponent<SurfaceIdentifier>().surface = s;
        }

        private static int SwapMaterialUnder(Transform root, Material from, Material to, System.Func<Transform, bool> filter = null)
        {
            if (root == null || from == null || to == null) return 0;
            int n = 0;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (filter != null && !filter(r.transform)) continue;
                var mats = r.sharedMaterials;
                bool hit = false;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] == from) { mats[i] = to; hit = true; }
                if (!hit) continue;
                PinSurfaces(r.gameObject);
                r.sharedMaterials = mats;
                n++;
            }
            return n;
        }

        // ============================================================================================ per map

        private static int ReskinDeadsector()
        {
            int n = 0;
            var g = _structures.Find("Ground");
            n += SwapMaterialUnder(g, _m.asphalt, _rm.dsAsphalt, t => t.name == "AsphaltBase");      // was cobble-looking broken asphalt
            n += SwapMaterialUnder(g, _m.concrete, _rm.dsPaving, t => t.name.StartsWith("Sidewalk"));
            foreach (var (bn, wall) in new[] { ("TransitDepot_NW", _rm.dsRenderGrey), ("Pharmacy_NE", _rm.dsRenderWhite), ("Apartment_SW", _rm.dsRenderOchre), ("Garage_SE", _rm.dsBrick) })
            {
                var b = _structures.Find(bn);
                if (b == null) continue;
                n += SwapMaterialUnder(b, _m.wallPlaster, wall);   // the plain beige boxes: painted render over brick, one brick building
                AddPlinths(b, wall, _rm.dsPlinth);
                // the old stone had such deep relief that a dark ceiling looked like moving water (12-15)
                n += SwapMaterialUnder(b, _m.concrete, _rm.fdFloor, t => t.name == "Floor" || t.name.StartsWith("Roof"));
                AddParapetCorners(b, wall);
            }
            n += SwapMaterialUnder(_structures.Find("Boundary"), _m.wallPlaster, _rm.dsBrick);
            // Skyline: window-grid facades on every tower; the warped broken tops read as rock, so most become straight towers.
            int k = 0;
            foreach (Transform t in _background)
            {
                if (!t.name.StartsWith("SkyTower_")) continue;
                var mr = t.GetComponent<MeshRenderer>();
                var mf = t.GetComponent<MeshFilter>();
                if (mr == null || mf == null || t.GetComponent<Collider>() != null) continue;
                bool pent = t.name.EndsWith("_Pent");
                if (!pent) k++;
                mr.sharedMaterial = pent || (k & 1) == 0 ? _rm.dsFacadeB : _rm.dsFacadeA;
                n++;
                if (k % 3 == 0) continue;   // towers 3 and 6 (and their wings) keep the shell-damaged top
                Vector3 ts = t.localScale;
                float minD = Mathf.Min(ts.x, Mathf.Min(ts.y, ts.z));
                mf.sharedMesh = minD >= 0.12f ? GetBevelBoxMesh(ts, Mathf.Min(0.03f, 0.15f * minD), 0, 0f) : _cubeMesh;
                t.rotation = Quaternion.Euler(0f, t.eulerAngles.y, 0f);
            }
            return n;
        }

        /// <summary>A darker 0.6 m plinth along the foot of each ground-floor wall segment (visual, both faces).</summary>
        private static void AddPlinths(Transform building, Material wall, Material plinth)
        {
            var pb = new Pb();
            int seg = 0;
            foreach (var r in building.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.sharedMaterial != wall || !r.name.StartsWith("Seg")) continue;
                var t = r.transform;
                Vector3 s = t.lossyScale;
                float bottom = t.position.y - s.y * 0.5f;
                if (bottom > 0.35f || s.y < 0.8f) continue;
                pb.Sleeve(building.InverseTransformPoint(new Vector3(t.position.x, bottom + 0.3f, t.position.z)),
                    // round the end of the wall too, or the bare wall shows at the corner of the building; every other one stands
                    // out 2 mm more, so overlapping strips do not share a plane
                    new Vector3(s.x + 0.014f + (seg & 1) * 0.004f, 0.6f, s.z + 0.014f + (seg & 1) * 0.004f), plinth, Quaternion.Inverse(building.rotation) * t.rotation);
                seg++;
            }
            pb.Build("RS_Plinth", building, building.gameObject.layer, GameObjectUtility.GetStaticEditorFlags(building.gameObject));
        }

        /// <summary>The parapets of a ruin end short of the roof's corners; a block closes each corner (visual only).</summary>
        private static void AddParapetCorners(Transform building, Material wall)
        {
            Transform n = building.Find("ParapetN"), s = building.Find("ParapetS"), w = building.Find("ParapetW"), e = building.Find("ParapetE");
            if (n == null || s == null || w == null || e == null) return;
            var pb = new Pb();
            int k = Mathf.Abs(StableHash(building.name));
            var rnd = new System.Random(k);
            foreach (var z in new[] { n, s })
            foreach (var x in new[] { w, e })
            {
                float low = Mathf.Min(z.position.y - z.lossyScale.y * 0.5f, x.position.y - x.lossyScale.y * 0.5f);
                float high = 0.92f - 0.06f * (k++ % 4);
                // long enough to reach the ends of both parapets: they stop 2 and 4 % of the wall short of the corner
                float gapX = Mathf.Abs(x.position.x - z.position.x) - z.lossyScale.x * 0.5f, gapZ = Mathf.Abs(z.position.z - x.position.z) - x.lossyScale.x * 0.5f;
                float sizeX = Mathf.Max(0.36f, gapX + 0.30f), sizeZ = Mathf.Max(0.36f, gapZ + 0.30f);
                float signX = Mathf.Sign(x.position.x - z.position.x), signZ = Mathf.Sign(z.position.z - x.position.z);
                var centre = new Vector3(x.position.x + signX * (0.18f - sizeX * 0.5f), low + high * 0.5f, z.position.z + signZ * (0.18f - sizeZ * 0.5f));
                // B255: broken like the parapets beside them
                void Corner(Vector3 at, Vector3 size, bool turned)
                {
                    var along = turned ? new Vector3(size.z, size.y, size.x) : size;
                    pb.Part(BrokenWallMesh("SM_LR2_WarCorner", along, rnd, 0.20f, 0.5f, false, turned, new List<Vector3>()), building.InverseTransformPoint(at), Quaternion.identity, size, wall);
                }
                Corner(new Vector3(centre.x, centre.y, z.position.z), new Vector3(sizeX, high, 0.36f), false);
                Corner(new Vector3(x.position.x, centre.y, centre.z), new Vector3(0.36f, high, sizeZ), true);
            }
            pb.Build("RS_ParapetCorner", building, building.gameObject.layer, GameObjectUtility.GetStaticEditorFlags(building.gameObject));
        }

        private static int ReskinFoundry()
        {
            var g = _structures.Find("Ground");
            int n = SwapMaterialUnder(g, _m.concrete, _rm.fdFloor, t => t.name.StartsWith("Floor"));   // was gravel-looking damaged concrete
            n += SwapMaterialUnder(g, _m.asphalt, _rm.fdTrench, t => t.name == "TrenchFloor");
            return n;
        }

        private static int ReskinTestRange()
        {
            int worn = WearTestRange();                    // B253: broken walls and worn surfaces
            if (worn > 0) return worn;
            // without the worn textures: the clean surfaces of B214
            var g = _structures.Find("Ground");
            int n = SwapMaterialUnder(g, _m.wallPlaster, _rm.trCourt, t => t.name.StartsWith("Court"));        // greenish render -> asphalt apron
            n += SwapMaterialUnder(g, _m.concrete, _rm.trLine, t => t.name.StartsWith("RangeLine_"));          // white painted range lines
            n += SwapMaterialUnder(_structures.Find("SpawnBaffles"), _m.concrete, _rm.trConcrete);           // rough stone -> smooth concrete
            var west = _structures.Find("WestElevationLane");
            n += SwapMaterialUnder(west, _m.concrete, _rm.trConcrete, t => t.name == "DeckParapet");
            n += SwapMaterialUnder(west, _m.wallPlaster, _rm.trBlock, t => t.name == "DeckSupport");
            n += SwapMaterialUnder(_structures.Find("Boundary"), _m.wallPlaster, _rm.trBlock);               // concrete block range walls
            return n;
        }

        // ============================================================================================ procedural props
        // Every builder works in the prop's local space inside the box b (the old visual bounds), front = local -Z.

        private static void CrateParts(Pb pb, Bounds b)
        {
            Vector3 s = b.size, c = b.center, h = s * 0.5f;
            float f = Mathf.Clamp(Mathf.Min(s.x, Mathf.Min(s.y, s.z)) * 0.09f, 0.03f, 0.08f), p = Mathf.Min(0.012f, f * 0.3f);
            pb.Box(c, s - Vector3.one * (2f * p), _rm.crateBody);
            for (int i = -1; i <= 1; i += 2)
            for (int j = -1; j <= 1; j += 2)
            {
                pb.Box(c + new Vector3(i * (h.x - f * 0.5f), 0f, j * (h.z - f * 0.5f)), new Vector3(f, s.y, f), _rm.crateFrame);
                pb.Box(c + new Vector3(0f, i * (h.y - f * 0.5f), j * (h.z - f * 0.5f)), new Vector3(s.x - 2f * f, f, f), _rm.crateFrame);
                pb.Box(c + new Vector3(i * (h.x - f * 0.5f), j * (h.y - f * 0.5f), 0f), new Vector3(f, f, s.z - 2f * f), _rm.crateFrame);
            }
            // stencil plates on the long faces
            bool longX = s.x >= s.z;
            float pw = Mathf.Min((longX ? s.x : s.z) * 0.36f, 0.5f), ph = Mathf.Min(s.y * 0.22f, 0.16f);
            for (int j = -1; j <= 1; j += 2)
            {
                if (longX) pb.Box(c + new Vector3(0f, h.y * 0.25f, j * (h.z - p * 0.5f)), new Vector3(pw, ph, p * 1.2f), _rm.stencil);
                else pb.Box(c + new Vector3(j * (h.x - p * 0.5f), h.y * 0.25f, 0f), new Vector3(p * 1.2f, ph, pw), _rm.stencil);
            }
        }

        private static void ChairParts(Pb pb, Bounds b)
        {
            Vector3 s = b.size, c = b.center, mn = b.min, mx = b.max;
            float t = Mathf.Clamp(Mathf.Min(s.x, s.z) * 0.06f, 0.018f, 0.03f);
            float seatY = mn.y + Mathf.Min(0.46f, s.y * 0.5f), hx = s.x * 0.5f - t, hz = s.z * 0.5f - t;
            for (int i = -1; i <= 1; i += 2)
            for (int j = -1; j <= 1; j += 2)
                pb.Box(new Vector3(c.x + i * hx, (mn.y + seatY) * 0.5f, c.z + j * hz), new Vector3(t, seatY - mn.y, t), _m.darkMetal);
            pb.Box(new Vector3(c.x, seatY + 0.015f, c.z), new Vector3(s.x - t, 0.03f, s.z - t), _rm.paintOlive);
            if (mx.y - seatY < 0.15f) return;   // a stool
            for (int i = -1; i <= 1; i += 2)
                pb.Box(new Vector3(c.x + i * hx, (seatY + mx.y) * 0.5f, c.z + hz), new Vector3(t, mx.y - seatY, t), _m.darkMetal);
            pb.Box(new Vector3(c.x, mx.y - (mx.y - seatY) * 0.3f, c.z + hz), new Vector3(s.x - t, (mx.y - seatY) * 0.42f, t * 0.8f), _rm.paintOlive);
        }

        private static void LanternParts(Pb pb, Bounds b)
        {
            Vector3 s = b.size, c = b.center, mn = b.min;
            float d = Mathf.Min(s.x, s.z);
            pb.Box(new Vector3(c.x, mn.y + s.y * 0.06f, c.z), new Vector3(d * 0.8f, s.y * 0.12f, d * 0.8f), _rm.rubber);
            pb.Cyl(new Vector3(c.x, mn.y + s.y * 0.38f, c.z), d * 0.62f, s.y * 0.5f, _rm.lens);
            pb.Cyl(new Vector3(c.x, mn.y + s.y * 0.7f, c.z), d * 0.74f, s.y * 0.14f, _rm.lampBody);
            for (int i = -1; i <= 1; i += 2)
                pb.Box(new Vector3(c.x + i * d * 0.25f, mn.y + s.y * 0.86f, c.z), new Vector3(d * 0.06f, s.y * 0.2f, d * 0.06f), _rm.rubber);
            pb.Box(new Vector3(c.x, mn.y + s.y * 0.96f, c.z), new Vector3(d * 0.56f, s.y * 0.06f, d * 0.08f), _rm.rubber);
        }

        private static void LampHeadParts(Pb pb, Bounds b)
        {
            Vector3 s = b.size, c = b.center;
            pb.Box(new Vector3(c.x, c.y + s.y * 0.1f, c.z), new Vector3(s.x * 0.95f, s.y * 0.4f, s.z * 0.55f), _rm.paintGrey);
            pb.Box(new Vector3(c.x, c.y - s.y * 0.12f, c.z), new Vector3(s.x * 0.75f, s.y * 0.06f, s.z * 0.42f), _rm.lens);
        }

        private static void LampPostParts(Pb pb, Bounds b, Vector2 post)
        {
            float H = b.size.y, px = post.x, pz = post.y, top = b.max.y;
            pb.Box(new Vector3(px, b.min.y + 0.02f, pz), new Vector3(0.32f, 0.04f, 0.32f), _m.darkMetal);
            pb.Cyl(new Vector3(px, b.min.y + 0.3f, pz), 0.2f, 0.6f, _m.darkMetal);
            pb.Cyl(new Vector3(px, b.min.y + H * 0.5f, pz), 0.11f, H, _rm.paintGrey);
            Vector2 dir = new Vector2(b.center.x - px, b.center.z - pz);
            if (dir.sqrMagnitude < 0.01f) dir = new Vector2(1f, 0f);
            dir.Normalize();
            float L = Mathf.Clamp(Mathf.Max(b.size.x, b.size.z) * 0.7f, 0.5f, 1.4f);
            Vector3 end = new Vector3(px + dir.x * L, top - 0.06f, pz + dir.y * L);
            pb.Bar(new Vector3(px, top - 0.2f, pz), end, 0.06f, _rm.paintGrey);
            var rot = Quaternion.Euler(0f, Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg, 0f);
            pb.Box(end + Vector3.down * 0.08f, new Vector3(0.22f, 0.12f, 0.5f), _rm.paintGrey, rot);
            pb.Box(end + Vector3.down * 0.15f, new Vector3(0.16f, 0.02f, 0.38f), _rm.lens, rot);
        }

        private static void DeskParts(Pb pb, Bounds b)
        {
            Vector3 s = b.size, c = b.center, mn = b.min, mx = b.max;
            float top = 0.04f, bodyH = s.y - top;
            pb.Box(new Vector3(c.x, mx.y - top * 0.5f, c.z), new Vector3(s.x, top, s.z), _rm.deskTop);
            float pw = Mathf.Min(0.44f, s.x * 0.28f), pxc = mn.x + pw * 0.5f + 0.01f;
            pb.Box(new Vector3(pxc, mn.y + bodyH * 0.5f, c.z + 0.01f), new Vector3(pw, bodyH, s.z - 0.04f), _rm.paintGrey);
            float dh = (bodyH - 0.08f) / 3f;
            pb.Box(new Vector3(pxc, mn.y + bodyH * 0.5f, mn.z + 0.012f), new Vector3(pw - 0.02f, bodyH - 0.05f, 0.012f), _m.darkMetal);   // shadow gap behind the drawer fronts
            for (int k = 0; k < 3; k++)
            {
                float y = mn.y + 0.06f + dh * (k + 0.5f);
                pb.Box(new Vector3(pxc, y, mn.z + 0.012f), new Vector3(pw - 0.04f, dh - 0.025f, 0.024f), _rm.paintGrey);
                pb.Box(new Vector3(pxc, y + dh * 0.2f, mn.z - 0.004f), new Vector3(pw * 0.4f, 0.02f, 0.014f), _m.darkMetal);
            }
            pb.Box(new Vector3(mx.x - 0.025f, mn.y + bodyH * 0.5f, c.z + 0.01f), new Vector3(0.03f, bodyH, s.z - 0.04f), _rm.paintGrey);
            pb.Box(new Vector3(c.x + pw * 0.5f, mn.y + bodyH * 0.62f, mx.z - 0.03f), new Vector3(s.x - pw - 0.08f, bodyH * 0.6f, 0.015f), _rm.paintGrey);
        }

        private static void WorkbenchParts(Pb pb, Bounds b)
        {
            Vector3 s = b.size, c = b.center, mn = b.min, mx = b.max;
            const float top = 0.06f, leg = 0.06f;
            pb.Box(new Vector3(c.x, mx.y - top * 0.5f, c.z), new Vector3(s.x, top, s.z), _rm.planks);
            for (int i = -1; i <= 1; i += 2)
            for (int j = -1; j <= 1; j += 2)
                pb.Box(new Vector3(c.x + i * (s.x * 0.5f - leg), mn.y + (s.y - top) * 0.5f, c.z + j * (s.z * 0.5f - leg)), new Vector3(leg, s.y - top, leg), _rm.paintOlive);
            pb.Box(new Vector3(c.x, mn.y + 0.16f, c.z), new Vector3(s.x - 0.1f, 0.03f, s.z - 0.1f), _rm.paintOlive);
            for (int j = -1; j <= 1; j += 2)
                pb.Box(new Vector3(c.x, mx.y - top - 0.05f, c.z + j * (s.z * 0.5f - leg)), new Vector3(s.x - 2f * leg, 0.08f, 0.03f), _rm.paintOlive);
            pb.Box(new Vector3(c.x - s.x * 0.22f, mn.y + 0.285f, c.z), new Vector3(Mathf.Min(0.55f, s.x * 0.25f), 0.22f, Mathf.Min(0.28f, s.z * 0.4f)), _rm.toolRed);
            pb.Box(new Vector3(c.x + s.x * 0.18f, mn.y + 0.265f, c.z + s.z * 0.05f), new Vector3(Mathf.Min(0.4f, s.x * 0.2f), 0.18f, Mathf.Min(0.3f, s.z * 0.4f)), _rm.cardboard);
        }

        /// <summary>Axis frame for props whose long horizontal side may run along X or Z.</summary>
        private struct AxisFrame
        {
            public Vector3 c, W, D;   // centre, long axis, short axis (unit, positive)
            public float L, Wd;
            public AxisFrame(Bounds b)
            {
                c = b.center;
                bool longX = b.size.x >= b.size.z;
                W = longX ? Vector3.right : Vector3.forward;
                D = longX ? Vector3.forward : Vector3.right;
                L = longX ? b.size.x : b.size.z;
                Wd = longX ? b.size.z : b.size.x;
            }
            public Vector3 P(float w, float y, float d) => new Vector3(c.x, y, c.z) + W * w + D * d;
            public Vector3 S(float w, float y, float d) => W * w + D * d + Vector3.up * y;
        }

        private static void LockerParts(Pb pb, Bounds b)
        {
            var f = new AxisFrame(b);
            float mn = b.min.y, mx = b.max.y, h = b.size.y;
            pb.Box(f.P(0f, mn + 0.05f, 0f), f.S(f.L - 0.02f, 0.1f, f.Wd - 0.06f), _m.darkMetal);
            pb.Box(f.P(0f, mn + 0.1f + (h - 0.16f) * 0.5f, 0f), f.S(f.L, h - 0.16f, f.Wd - 0.02f), _rm.paintBlue);
            pb.Box(f.P(0f, mx - 0.03f, 0f), f.S(f.L, 0.06f, f.Wd), _rm.paintBlue);
            int n = Mathf.Max(2, Mathf.RoundToInt(f.L / 0.4f));
            float dw = f.L / n, y0 = mn + 0.12f, y1 = mx - 0.08f, dh = y1 - y0;
            for (int side = -1; side <= 1; side += 2)   // doors on both faces: the banks stand free in the rooms
            {
                float fd = side * (f.Wd * 0.5f - 0.005f);
                for (int k = 1; k < n; k++) pb.Box(f.P(-f.L * 0.5f + dw * k, y0 + dh * 0.5f, fd), f.S(0.012f, dh, 0.01f), _m.darkMetal);
                for (int k = 0; k < n; k++)
                {
                    float wc = -f.L * 0.5f + dw * (k + 0.5f);
                    for (int v = 0; v < 3; v++) pb.Box(f.P(wc, y1 - 0.08f - v * 0.03f, fd), f.S(dw * 0.5f, 0.012f, 0.01f), _m.darkMetal);
                    pb.Box(f.P(wc + dw * 0.3f, y0 + dh * 0.5f, fd), f.S(0.02f, 0.1f, 0.012f), _m.darkMetal);
                }
            }
        }

        private static void ACParts(Pb pb, Bounds b)
        {
            var f = new AxisFrame(b);
            float mn = b.min.y, mx = b.max.y;
            const float rail = 0.08f;
            for (int j = -1; j <= 1; j += 2) pb.Box(f.P(0f, mn + rail * 0.5f, j * f.Wd * 0.32f), f.S(f.L, rail, 0.08f), _m.darkMetal);
            float bodyH = mx - mn - rail - 0.01f, by = mn + rail + bodyH * 0.5f;
            pb.Box(f.P(0f, by, 0f), f.S(f.L - 0.02f, bodyH, f.Wd - 0.02f), _rm.acPaint);
            int nl = Mathf.Max(4, Mathf.RoundToInt(bodyH / 0.06f));
            for (int j = -1; j <= 1; j += 2)
            for (int k = 1; k < nl; k++)
                pb.Box(f.P(0f, mn + rail + bodyH * k / nl, j * (f.Wd * 0.5f - 0.006f)), f.S(f.L * 0.8f, 0.012f, 0.012f), _rm.grille);
            float d = Mathf.Min(f.L, f.Wd) * 0.72f;
            pb.Cyl(new Vector3(b.center.x, mx - 0.006f, b.center.z), d, 0.012f, _rm.grille);
            pb.Box(new Vector3(b.center.x, mx - 0.004f, b.center.z), new Vector3(d, 0.008f, 0.03f), _m.darkMetal);
            pb.Box(new Vector3(b.center.x, mx - 0.004f, b.center.z), new Vector3(0.03f, 0.008f, d), _m.darkMetal);
        }

        private static void GeneratorParts(Pb pb, Bounds b)
        {
            var f = new AxisFrame(b);
            float mn = b.min.y, mx = b.max.y, h = b.size.y;
            pb.Box(f.P(0f, mn + 0.075f, 0f), f.S(f.L, 0.15f, f.Wd), _m.darkMetal);
            float bodyH = h * 0.7f, bodyL = f.L * 0.86f, by = mn + 0.15f + bodyH * 0.5f;
            pb.Box(f.P(-f.L * 0.05f, by, 0f), f.S(bodyL, bodyH, f.Wd * 0.9f), _rm.paintYellow);
            pb.Box(f.P(f.L * 0.44f, by, 0f), f.S(f.L * 0.1f, bodyH, f.Wd * 0.9f), _rm.grille);
            int ns = Mathf.Max(6, Mathf.RoundToInt(bodyH / 0.07f));
            for (int k = 1; k < ns; k++) pb.Box(f.P(f.L * 0.5f - 0.006f, mn + 0.15f + bodyH * k / ns, 0f), f.S(0.012f, 0.018f, f.Wd * 0.8f), _m.darkMetal);
            for (int side = -1; side <= 1; side += 2)
            {
                for (int k = 1; k < 5; k++)
                    pb.Box(f.P(-f.L * 0.05f - bodyL * 0.5f + bodyL * k / 5f, by, side * (f.Wd * 0.45f + 0.004f)), f.S(0.012f, bodyH * 0.9f, 0.008f), _m.darkMetal);
                for (int k = 0; k < 5; k++)   // a latch handle on every door panel
                    pb.Box(f.P(-f.L * 0.05f - bodyL * 0.5f + bodyL * (k + 0.82f) / 5f, by, side * (f.Wd * 0.45f + 0.012f)), f.S(0.03f, 0.14f, 0.024f), _m.darkMetal);
                pb.Box(f.P(f.L * 0.2f, by + bodyH * 0.3f, side * (f.Wd * 0.45f + 0.003f)), f.S(0.28f, 0.12f, 0.006f), _rm.stencil);
            }
            float exH = Mathf.Max(0.1f, mx - (mn + 0.15f + bodyH) - 0.05f);
            Vector3 ex = f.P(-f.L * 0.25f, mn + 0.15f + bodyH + exH * 0.5f, f.Wd * 0.2f);
            pb.Cyl(ex, 0.16f, exH, _m.darkMetal);
            pb.Box(new Vector3(ex.x, mx - 0.025f, ex.z), new Vector3(0.26f, 0.05f, 0.26f), _m.darkMetal);
            Vector3 cp = f.P(-f.L * 0.35f, mn + 0.15f + bodyH * 0.55f, -(f.Wd * 0.45f + 0.04f));
            pb.Box(cp, f.S(0.4f, 0.5f, 0.08f), _rm.paintGrey);
            pb.Box(cp - f.D * 0.041f, f.S(0.32f, 0.4f, 0.006f), _rm.glassDark);
            for (int k = 0; k < 3; k++) pb.Box(cp - f.D * 0.046f + f.W * ((k - 1) * 0.1f) + Vector3.up * 0.1f, f.S(0.07f, 0.07f, 0.006f), _rm.lens);
            pb.Box(cp - f.D * 0.046f - f.W * 0.08f - Vector3.up * 0.08f, f.S(0.05f, 0.05f, 0.012f), _rm.toolRed);
            pb.Box(cp - f.D * 0.046f + f.W * 0.06f - Vector3.up * 0.08f, f.S(0.05f, 0.05f, 0.012f), _rm.paintGreen);
        }

        private static void ConsoleParts(Pb pb, Bounds b)
        {
            var f = new AxisFrame(b);
            float mn = b.min.y, h = b.size.y;
            pb.Box(f.P(0f, mn + h * 0.36f, 0f), f.S(f.L, h * 0.72f, f.Wd), _rm.paintGreen);
            pb.Box(f.P(0f, mn + 0.05f, 0f), f.S(f.L + 0.004f, 0.1f, f.Wd + 0.004f), _m.darkMetal);
            pb.Box(f.P(0f, mn + h * 0.86f, f.Wd * 0.5f - 0.07f), f.S(f.L, h * 0.28f, 0.14f), _rm.paintGreen);
            float face = f.Wd * 0.5f - 0.14f;   // front of the upright
            pb.Box(f.P(0f, mn + h * 0.87f, face - 0.003f), f.S(f.L * 0.92f, h * 0.2f, 0.006f), _rm.glassDark);
            int ng = Mathf.Clamp(Mathf.RoundToInt(f.L / 0.3f), 2, 8);
            float gs = Mathf.Min(0.11f, h * 0.13f);
            for (int k = 0; k < ng; k++)
                pb.Box(f.P(-f.L * 0.46f + f.L * 0.92f * (k + 0.5f) / ng, mn + h * 0.87f, face - 0.008f), f.S(gs, gs, 0.006f), (k % 3) == 2 ? _rm.lampBody : _rm.lens);
            // sloped control panel, low edge to the front (-D)
            var rot = Quaternion.AngleAxis(22f, Vector3.Cross(f.D, Vector3.up));   // lifts the +D (back) edge
            Vector3 pc = f.P(0f, mn + h * 0.8f, -f.Wd * 0.08f);
            pb.Box(pc, f.S(f.L * 0.98f, 0.05f, f.Wd * 0.72f), _m.darkMetal, rot);
            Material[] knobs = { _rm.toolRed, _rm.lampBody, _rm.paintBlue, _rm.lens };
            for (int k = 0; k < 8; k++)
            {
                Vector3 local = f.W * (-f.L * 0.4f + k * f.L * 0.115f) + Vector3.up * 0.03f + f.D * ((k & 1) == 0 ? -0.08f : 0.08f);
                pb.Box(pc + rot * local, new Vector3(0.06f, 0.025f, 0.06f), knobs[k % knobs.Length], rot);
            }
        }

        private static void PalletBase(Pb pb, Bounds b, float pal)
        {
            Vector3 s = b.size, c = b.center, mn = b.min;
            pb.Box(new Vector3(c.x, mn.y + pal - 0.012f, c.z), new Vector3(s.x, 0.024f, s.z), _rm.palletWood);
            for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
                pb.Box(new Vector3(c.x + i * (s.x * 0.5f - 0.05f), mn.y + (pal - 0.024f) * 0.5f, c.z + j * (s.z * 0.5f - 0.05f)), new Vector3(0.1f, pal - 0.024f, 0.1f), _rm.palletWood);
        }

        private static void BoxLoadParts(Pb pb, Bounds b)
        {
            Vector3 s = b.size, c = b.center, mn = b.min;
            float pal = Mathf.Min(0.14f, s.y * 0.2f);
            PalletBase(pb, b, pal);
            int nx = Mathf.Max(1, Mathf.RoundToInt(s.x / 0.5f)), nz = Mathf.Max(1, Mathf.RoundToInt(s.z / 0.42f)), ny = Mathf.Max(1, Mathf.RoundToInt((s.y - pal) / 0.3f));
            float cx = s.x / nx, cz = s.z / nz, cy = (s.y - pal) / ny;
            for (int iy = 0; iy < ny; iy++)
            for (int ix = 0; ix < nx; ix++)
            for (int iz = 0; iz < nz; iz++)
            {
                float hsh = GHash(ix * 7 + iz, iy, (int)(c.x * 100f) ^ (int)(c.z * 37f));
                if (iy == ny - 1 && ny > 1 && hsh < 0.22f) continue;   // a few missing from the top layer
                var p = new Vector3(mn.x + cx * (ix + 0.5f), mn.y + pal + cy * (iy + 0.5f) - 0.005f, mn.z + cz * (iz + 0.5f));
                var rot = Quaternion.Euler(0f, (hsh - 0.5f) * 5f, 0f);
                pb.Box(p, new Vector3(cx - 0.04f, cy - 0.01f, cz - 0.04f), _rm.cardboard, rot);
                pb.Box(p + Vector3.up * (cy * 0.5f - 0.005f), new Vector3(cx - 0.05f, 0.004f, 0.05f), _rm.tape, rot);
            }
        }

        private static void SackLoadParts(Pb pb, Bounds b)
        {
            Vector3 s = b.size, c = b.center, mn = b.min;
            float pal = Mathf.Min(0.14f, s.y * 0.2f);
            PalletBase(pb, b, pal);
            int ny = Mathf.Max(1, Mathf.RoundToInt((s.y - pal) / 0.15f));
            float cy = (s.y - pal) / ny;
            for (int iy = 0; iy < ny; iy++)
            {
                bool alongX = (iy & 1) == 0;   // alternate layers, like a real stack
                float sl = alongX ? s.x : s.z, sw = alongX ? s.z : s.x;
                int nl = Mathf.Max(1, Mathf.RoundToInt(sl / 0.62f)), nw = Mathf.Max(1, Mathf.RoundToInt(sw / 0.4f));
                for (int a = 0; a < nl; a++)
                for (int w = 0; w < nw; w++)
                {
                    float la = -sl * 0.5f + sl / nl * (a + 0.5f), lw = -sw * 0.5f + sw / nw * (w + 0.5f);
                    var p = new Vector3(c.x + (alongX ? la : lw), mn.y + pal + cy * (iy + 0.5f), c.z + (alongX ? lw : la));
                    var size = alongX ? new Vector3(sl / nl - 0.03f, cy * 0.72f, sw / nw - 0.03f) : new Vector3(sw / nw - 0.03f, cy * 0.72f, sl / nl - 0.03f);
                    pb.Box(p + Vector3.down * cy * 0.12f, size, _rm.sack);
                    pb.Box(p + Vector3.up * cy * 0.24f, new Vector3(size.x * 0.84f, cy * 0.26f, size.z * 0.8f), _rm.sack);
                }
            }
        }

        // ---- big background builds (local space, origin at the base / waterline)

        private static void TowerCraneParts(Pb pb)
        {
            Material y = _rm.craneYellow, d = _m.darkMetal, cc = _m.concrete;
            const float H = 26f, LJ = 24f, LC = 8f;
            pb.Box(new Vector3(0f, 0.5f, 0f), new Vector3(4.6f, 1f, 4.6f), cc);
            pb.Lattice(new Vector3(0f, 1f, 0f), new Vector3(0f, 1f + H, 0f), 1.6f, 1.6f, 10, 0.14f, 0.07f, y, Vector3.forward);
            float top = 1f + H;
            pb.Box(new Vector3(0f, top + 0.35f, 0f), new Vector3(2.2f, 0.7f, 2.2f), y);
            pb.Box(new Vector3(0.4f, top - 0.4f, 1.55f), new Vector3(1.4f, 1.8f, 1.2f), _rm.cabWhite);
            pb.Box(new Vector3(0.4f, top - 0.2f, 2.16f), new Vector3(1.2f, 0.8f, 0.02f), _rm.glassDark);
            float yJ = top + 1.4f;
            pb.Lattice(new Vector3(1.1f, yJ, 0f), new Vector3(1.1f + LJ, yJ, 0f), 1.1f, 1.2f, 12, 0.12f, 0.06f, y, Vector3.up);
            pb.Lattice(new Vector3(-1.1f, yJ, 0f), new Vector3(-1.1f - LC, yJ, 0f), 1.1f, 0.9f, 4, 0.12f, 0.06f, y, Vector3.up);
            pb.Box(new Vector3(-1.1f - LC + 1.4f, yJ - 1.2f, 0f), new Vector3(2.2f, 2.0f, 1.5f), cc);
            pb.Lattice(new Vector3(0f, top + 0.7f, 0f), new Vector3(0f, top + 6.5f, 0f), 1.0f, 1.0f, 3, 0.12f, 0.06f, y, Vector3.forward);
            Vector3 apex = new Vector3(0f, top + 6.5f, 0f);
            pb.Bar(apex, new Vector3(1.1f + LJ * 0.62f, yJ + 0.6f, 0f), 0.05f, d);
            pb.Bar(apex, new Vector3(-1.1f - LC, yJ + 0.45f, 0f), 0.05f, d);
            float tx = 1.1f + LJ * 0.5f;
            pb.Box(new Vector3(tx, yJ - 0.8f, 0f), new Vector3(0.9f, 0.35f, 1.0f), d);
            pb.Box(new Vector3(tx, yJ - 0.8f - 4.5f, 0f), new Vector3(0.03f, 8.6f, 0.03f), d);
            pb.Box(new Vector3(tx, yJ - 0.8f - 9f, 0f), new Vector3(0.32f, 0.5f, 0.26f), y);
        }

        private static void BargeParts(Pb pb, float len, float beam, float draft, float free, bool wheelhouse, bool wreck)
        {
            float hh = draft + free;
            pb.Box(new Vector3(0f, free - hh * 0.5f, 0f), new Vector3(len, hh, beam), _rm.hullPaint);
            for (int e = -1; e <= 1; e += 2)   // raked ends
                pb.Box(new Vector3(e * (len * 0.5f + 0.5f), free - 0.5f, 0f), new Vector3(1.4f, 1.0f, beam * 0.98f), _rm.hullPaint, Quaternion.Euler(0f, 0f, e * 35f));
            pb.Box(new Vector3(0f, 0.1f, 0f), new Vector3(len + 0.04f, 0.45f, beam + 0.04f), _m.rust);   // rusty boot-top at the waterline
            for (int j = -1; j <= 1; j += 2)
                pb.Box(new Vector3(0f, free + 0.3f, j * (beam * 0.5f - 0.08f)), new Vector3(len, 0.6f, 0.14f), _m.rust);
            if (!wreck) pb.Box(new Vector3(len * 0.12f, free + 0.25f, 0f), new Vector3(len * 0.42f, 0.5f, beam * 0.6f), _rm.steelOlive);
            if (!wheelhouse) return;
            float wx = -len * 0.5f + 1.9f;
            pb.Box(new Vector3(wx, free + 1.35f, 0f), new Vector3(2.8f, 2.7f, beam * 0.6f), _rm.cabWhite);
            pb.Box(new Vector3(wx + 1.41f, free + 2.0f, 0f), new Vector3(0.02f, 0.7f, beam * 0.5f), _rm.glassDark);
            pb.Box(new Vector3(wx, free + 2.76f, 0f), new Vector3(3.0f, 0.12f, beam * 0.66f), _m.darkMetal);
            pb.Cyl(new Vector3(wx - 0.6f, free + 4.1f, 0f), 0.12f, 2.6f, _m.darkMetal);
        }

        private static void FloatingCraneParts(Pb pb)
        {
            const float dk = 1.0f;
            BargeParts(pb, 16f, 8f, 1.4f, dk, false, false);
            Material y = _rm.craneYellow, d = _m.darkMetal;
            pb.Box(new Vector3(-3.5f, dk + 1.6f, 0f), new Vector3(5.2f, 3.2f, 4.6f), y);
            pb.Box(new Vector3(-1.2f, dk + 2.2f, 2.0f), new Vector3(1.4f, 1.8f, 1.2f), _rm.cabWhite);
            pb.Box(new Vector3(-1.2f, dk + 2.4f, 2.61f), new Vector3(1.2f, 0.8f, 0.02f), _rm.glassDark);
            pb.Box(new Vector3(-6.4f, dk + 1.2f, 0f), new Vector3(1.4f, 2.4f, 4.2f), _m.concrete);   // counterweight
            Vector3 aTop = new Vector3(-2.2f, dk + 13f, 0f);
            for (int j = -1; j <= 1; j += 2)
            {
                pb.Bar(new Vector3(-0.6f, dk, j * 2.6f), aTop, 0.4f, y);
                pb.Bar(new Vector3(-6.5f, dk, j * 2.8f), aTop, 0.3f, y);
            }
            const float ang = 48f * Mathf.Deg2Rad, LB = 24f;
            Vector3 piv = new Vector3(0.8f, dk + 1.2f, 0f), tip = piv + new Vector3(Mathf.Cos(ang), Mathf.Sin(ang), 0f) * LB;
            pb.Lattice(piv, tip, 1.4f, 1.1f, 12, 0.14f, 0.07f, y, Vector3.up);
            pb.Bar(aTop, tip, 0.07f, d);
            pb.Bar(aTop + new Vector3(0f, -0.5f, 0f), tip + new Vector3(-0.3f, -0.2f, 0f), 0.07f, d);
            pb.Bar(tip, new Vector3(tip.x, dk + 4f, 0f), 0.05f, d);
            pb.Box(new Vector3(tip.x, dk + 3.7f, 0f), new Vector3(0.5f, 0.7f, 0.4f), y);
        }

        // ============================================================================================ mesh combiner

        /// <summary>Collects boxes and cylinders, then bakes them into one mesh (one sub-mesh per material) with no collider.</summary>
        private sealed class Pb
        {
            private readonly List<Material> _mats = new List<Material>();
            private readonly List<List<CombineInstance>> _parts = new List<List<CombineInstance>>();
            public int Count { get; private set; }

            private void Add(Mesh mesh, Matrix4x4 m, Material mat)
            {
                if (mesh == null || mat == null) return;
                int i = _mats.IndexOf(mat);
                if (i < 0) { _mats.Add(mat); _parts.Add(new List<CombineInstance>()); i = _mats.Count - 1; }
                _parts[i].Add(new CombineInstance { mesh = mesh, transform = m });
                Count++;
            }

            public void Box(Vector3 c, Vector3 s, Material m) => Box(c, s, m, Quaternion.identity);

            private static Mesh _sleeve;

            /// <summary>A box without its top and bottom. The top of a thin board against a wall is a few millimetres wide and lies
            /// flat under the sky, so it showed as a bright dashed line along the wall.</summary>
            public void Sleeve(Vector3 c, Vector3 s, Material m, Quaternion r)
            {
                if (s.x <= 0f || s.y <= 0f || s.z <= 0f) return;
                if (_sleeve == null)
                {
                    _sleeve = Object.Instantiate(_cubeMesh);
                    _sleeve.name = "SM_LR2_Sleeve";
                    _sleeve.hideFlags = HideFlags.HideAndDontSave;
                    var tri = _sleeve.triangles;
                    var nrm = _sleeve.normals;
                    var keep = new List<int>();
                    for (int i = 0; i < tri.Length; i += 3)
                        if (Mathf.Abs(nrm[tri[i]].y) < 0.5f) { keep.Add(tri[i]); keep.Add(tri[i + 1]); keep.Add(tri[i + 2]); }
                    _sleeve.triangles = keep.ToArray();
                }
                Add(_sleeve, Matrix4x4.TRS(c, r, s), m);
            }

            /// <summary>Any mesh that fills the unit box.</summary>
            public void Part(Mesh mesh, Vector3 c, Quaternion r, Vector3 s, Material m) => Add(mesh, Matrix4x4.TRS(c, r, s), m);

            public void Box(Vector3 c, Vector3 s, Material m, Quaternion r)
            {
                if (s.x <= 0f || s.y <= 0f || s.z <= 0f) return;
                Add(_cubeMesh, Matrix4x4.TRS(c, r, s), m);
            }

            /// <summary>A box with rounded edges (B239).</summary>
            public void Bevel(Vector3 c, Vector3 s, Material m)
            {
                if (s.x <= 0f || s.y <= 0f || s.z <= 0f) return;
                Add(GetBevelBoxMesh(s, 0.03f, 0, 0f), Matrix4x4.TRS(c, Quaternion.identity, s), m);
            }

            /// <summary>Upright cylinder of diameter d and height h centred on c.</summary>
            public void Cyl(Vector3 c, float d, float h, Material m)
            {
                if (d <= 0f || h <= 0f) return;
                Add(_cylMesh, Matrix4x4.TRS(c, Quaternion.identity, new Vector3(d, h * 0.5f, d)), m);
            }

            /// <summary>Square bar of thickness t from a to b.</summary>
            public void Bar(Vector3 a, Vector3 b, float t, Material m)
            {
                Vector3 d = b - a;
                float len = d.magnitude;
                if (len < 1e-4f) return;
                d /= len;
                var rot = Quaternion.LookRotation(d, Mathf.Abs(Vector3.Dot(d, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up);
                Box((a + b) * 0.5f, new Vector3(t, t, len), m, rot);
            }

            /// <summary>Rectangular lattice girder from a to b: 4 chords, plus a ring and a diagonal per panel on every face.</summary>
            public void Lattice(Vector3 a, Vector3 b, float w, float d, int panels, float chord, float brace, Material m, Vector3 upHint)
            {
                Vector3 ax = (b - a).normalized;
                Vector3 side = Vector3.Cross(upHint, ax);
                if (side.sqrMagnitude < 1e-6f) side = Vector3.Cross(Vector3.right, ax);
                side.Normalize();
                Vector3 up = Vector3.Cross(ax, side).normalized;
                Vector3[] o =
                {
                    side * (w * 0.5f) + up * (d * 0.5f), -side * (w * 0.5f) + up * (d * 0.5f),
                    -side * (w * 0.5f) - up * (d * 0.5f), side * (w * 0.5f) - up * (d * 0.5f)
                };
                for (int k = 0; k < 4; k++) Bar(a + o[k], b + o[k], chord, m);
                for (int i = 0; i <= panels; i++)
                {
                    Vector3 p0 = Vector3.Lerp(a, b, i / (float)panels);
                    for (int k = 0; k < 4; k++) Bar(p0 + o[k], p0 + o[(k + 1) % 4], brace, m);
                    if (i == panels) break;
                    Vector3 p1 = Vector3.Lerp(a, b, (i + 1) / (float)panels);
                    for (int k = 0; k < 4; k++)
                    {
                        int k2 = (k + 1) % 4;
                        if ((i & 1) == 0) Bar(p0 + o[k], p1 + o[k2], brace, m);
                        else Bar(p0 + o[k2], p1 + o[k], brace, m);
                    }
                }
            }

            public GameObject Build(string name, Transform parent, int layer, StaticEditorFlags flags)
            {
                if (Count == 0) return null;
                var subs = new CombineInstance[_mats.Count];
                for (int i = 0; i < _mats.Count; i++)
                {
                    var part = new Mesh { indexFormat = IndexFormat.UInt32 };
                    part.CombineMeshes(_parts[i].ToArray(), true, true);
                    subs[i] = new CombineInstance { mesh = part, transform = Matrix4x4.identity };
                }
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(subs, false, false);
                foreach (var s in subs) Object.DestroyImmediate(s.mesh);
                mesh.RecalculateBounds();
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = _mats.ToArray();
                go.layer = layer;
                GameObjectUtility.SetStaticEditorFlags(go, flags);
                return go;
            }

            /// <summary>Many loose pieces over a whole map (B255): one object per square of <paramref name="cell"/> metres, so what is
            /// behind the camera or far away is not drawn. Pieces below <paramref name="small"/> metres are an object of their own
            /// without a shadow and end at <paramref name="smallFar"/>, the others at <paramref name="far"/> metres. The meshes are
            /// stored compressed: they are kept in the scene file, and GitHub takes no file over 100 MB.</summary>
            public GameObject BuildCells(string name, Transform parent, int layer, StaticEditorFlags flags, float cell, float small, float smallFar, float far)
            {
                if (Count == 0) return null;
                var cells = new SortedDictionary<(int x, int z, int s), Pb>();
                for (int i = 0; i < _mats.Count; i++)
                    foreach (var p in _parts[i])
                    {
                        var m = p.transform;
                        float size = Mathf.Max(m.GetColumn(0).magnitude, Mathf.Max(m.GetColumn(1).magnitude, m.GetColumn(2).magnitude));
                        var key = (Mathf.FloorToInt(m.m03 / cell), Mathf.FloorToInt(m.m23 / cell), size < small ? 1 : 0);
                        if (!cells.TryGetValue(key, out var pb)) cells[key] = pb = new Pb();
                        pb.Add(p.mesh, m, _mats[i]);
                    }
                var root = new GameObject(name);
                root.transform.SetParent(parent, false);
                root.layer = layer;
                GameObjectUtility.SetStaticEditorFlags(root, flags);
                foreach (var kv in cells)
                {
                    bool fine = kv.Key.s == 1;
                    var go = kv.Value.Build($"{name}_{kv.Key.x}_{kv.Key.z}{(fine ? "_small" : "")}", root.transform, layer, flags);
                    var mesh = go.GetComponent<MeshFilter>().sharedMesh;
                    MeshUtility.SetMeshCompression(mesh, ModelImporterMeshCompression.Medium);
                    var r = go.GetComponent<MeshRenderer>();
                    if (fine) r.shadowCastingMode = ShadowCastingMode.Off;
                    var b = mesh.bounds.size;
                    float wide = Mathf.Max(b.x, Mathf.Max(b.y, b.z));
                    // the share of the screen height the object covers at that distance with a 60 degree view
                    var lod = go.AddComponent<LODGroup>();
                    lod.SetLODs(new[] { new LOD(Mathf.Clamp(wide / (2f * (fine ? smallFar : far) * 0.577f), 0.005f, 0.95f), new Renderer[] { r }) });
                    lod.RecalculateBounds();
                }
                return root;
            }
        }

        // ============================================================================================ materials

        private static Material PhotoMatAF(string outName, string folder, string bc, string n, string mask, bool ard, float worldScale, Color tint)
        {
            Texture2D Load(string f) => AssetDatabase.LoadAssetAtPath<Texture2D>(AFTexDir + folder + "/" + f + ".TGA");
            var baseTex = Load(bc);
            if (baseTex == null) Debug.LogWarning($"[LR2] B214: texture not found for {outName}: {folder}/{bc}");
            return PhotoMatFromTex(outName, baseTex, Load(n), MakeMask(Load(mask), ard, $"{MatDir}/Masks/{folder}_{mask}_HDRPMask.png"), worldScale, tint);
        }

        private static Material GenMat(string matName, GenSet t, float tileMeters, Color tint, bool triplanar = true)
        {
            if (_hdrpLit == null) _hdrpLit = Shader.Find("LR2/Lit");
            var detail = GetOrBuildDetailMap();
            var m = new Material(_hdrpLit);
            m.SetColor("_BaseColor", tint);
            m.SetTexture("_BaseColorMap", t.bc);
            m.SetTexture("_NormalMap", t.n);
            m.SetFloat("_NormalScale", 1f);
            m.SetTexture("_MaskMap", t.mask);
            m.SetFloat("_MetallicRemapMin", 0f);
            m.SetFloat("_MetallicRemapMax", 1f);
            m.SetFloat("_AORemapMin", 0f);
            m.SetFloat("_AORemapMax", 1f);
            m.SetFloat("_SmoothnessRemapMin", 0f);
            m.SetFloat("_SmoothnessRemapMax", 1f);
            if (detail != null)
            {
                m.SetTexture("_DetailMap", detail);
                m.SetFloat("_UVDetail", triplanar ? 5f : 0f);
                if (!triplanar) m.SetTextureScale("_DetailMap", new Vector2(3f, 3f));
                m.SetFloat("_DetailAlbedoScale", 0.2f);
                m.SetFloat("_DetailNormalScale", 0.3f);
                m.SetFloat("_DetailSmoothnessScale", 0.2f);
            }
            if (triplanar)
            {
                m.SetFloat("_UVBase", 5f);   // triplanar world mapping, like PhotoMat
                m.SetFloat("_TexWorldScale", 1f / tileMeters);
            }
            else m.SetFloat("_UVBase", 0f);  // one tile per primitive face
            LR2Material.ValidateMaterial(m);
            return SaveMaterial(m, $"{MatDir}/{matName}.mat");
        }

        private static Material PlainMat(string name, Color c, float smooth, float metal = 0f)
        {
            var m = NewLit(c, smooth, metal);
            var detail = GetOrBuildDetailMap();
            if (detail != null)
            {
                m.SetTexture("_DetailMap", detail);
                m.SetTextureScale("_DetailMap", new Vector2(3f, 3f));
                m.SetFloat("_DetailAlbedoScale", 0.3f);
                m.SetFloat("_DetailNormalScale", 0.35f);
                m.SetFloat("_DetailSmoothnessScale", 0.25f);
                LR2Material.ValidateMaterial(m);
            }
            return SaveMaterial(m, $"{MatDir}/{name}.mat");
        }

        // ============================================================================================ generated textures

        private sealed class GenMap
        {
            public readonly int S;
            public readonly Color[] Alb;
            public readonly float[] H, Smooth, AO, Metal;

            public GenMap(int s)
            {
                S = s;
                int n = s * s;
                Alb = new Color[n];
                H = new float[n];
                Smooth = new float[n];
                AO = new float[n];
                Metal = new float[n];
                for (int i = 0; i < n; i++) AO[i] = 1f;
            }
        }

        private struct GenSet { public Texture2D bc, n, mask; }

        private delegate void GenPixel(int i, float u, float v, float wx, float wy);

        private static void EachPixel(GenMap g, float tile, GenPixel fn)
        {
            int S = g.S;
            for (int y = 0; y < S; y++)
            {
                float v = (y + 0.5f) / S;
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S;
                    fn(y * S + x, u, v, u * tile, v * tile);
                }
            }
        }

        /// <summary>Tileable PBR set: albedo, normal (from the height field), HDRP mask. Cached as PNG under GenTexDir.</summary>
        private static GenSet GenTextureSet(string name, int size, float tileMeters, float bump, System.Action<GenMap> fill)
        {
            string pb = $"{GenTexDir}/{name}_BC.png", pn = $"{GenTexDir}/{name}_N.png", pm = $"{GenTexDir}/{name}_Mask.png";
            var set = new GenSet
            {
                bc = AssetDatabase.LoadAssetAtPath<Texture2D>(pb),
                n = AssetDatabase.LoadAssetAtPath<Texture2D>(pn),
                mask = AssetDatabase.LoadAssetAtPath<Texture2D>(pm)
            };
            if (set.bc != null && set.n != null && set.mask != null) return set;
            var g = new GenMap(size);
            fill(g);
            int S = size;
            float k = bump / (2f * tileMeters / S);
            var bc = new Color32[S * S];
            var nm = new Color32[S * S];
            var mk = new Color32[S * S];
            for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                int i = y * S + x;
                var a = g.Alb[i];
                bc[i] = new Color32(B8(a.r), B8(a.g), B8(a.b), 255);
                float dx = g.H[y * S + (x + S - 1) % S] - g.H[y * S + (x + 1) % S];
                float dy = g.H[((y + S - 1) % S) * S + x] - g.H[((y + 1) % S) * S + x];
                var nv = new Vector3(dx * k, dy * k, 1f).normalized;
                nm[i] = new Color32(B8(nv.x * 0.5f + 0.5f), B8(nv.y * 0.5f + 0.5f), B8(nv.z * 0.5f + 0.5f), 255);
                mk[i] = new Color32(B8(g.Metal[i]), B8(g.AO[i]), 255, B8(g.Smooth[i]));
            }
            set.bc = WriteGenTexture(pb, S, bc, true, false);
            set.n = WriteGenTexture(pn, S, nm, false, true);
            set.mask = WriteGenTexture(pm, S, mk, false, false);
            return set;
        }

        private static byte B8(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);

        private static Texture2D WriteGenTexture(string path, int S, Color32[] px, bool srgb, bool normal)
        {
            EnsureFolder(GenTexDir);
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false, !srgb);
            t.SetPixels32(px);
            t.Apply(false, false);
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(path) is TextureImporter imp)
            {
                imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                imp.sRGBTexture = srgb;
                imp.mipmapEnabled = true;
                imp.wrapMode = TextureWrapMode.Repeat;
                imp.alphaIsTransparency = false;
                imp.maxTextureSize = 2048;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static float GHash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)x * 0x8da6b343u ^ (uint)y * 0xd8163841u ^ (uint)seed * 0xcb1ab31fu;
                h ^= h >> 15;
                h *= 0x2c1b3c6du;
                h ^= h >> 12;
                h *= 0x297a2d39u;
                h ^= h >> 15;
                return (h & 0xFFFFFFu) / 16777215f;
            }
        }

        /// <summary>Tileable value noise over the unit square with cx by cy lattice cells.</summary>
        private static float GNoise(float u, float v, int cx, int cy, int seed)
        {
            float x = u * cx, y = v * cy;
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            x0 = ((x0 % cx) + cx) % cx;
            y0 = ((y0 % cy) + cy) % cy;
            int x1 = (x0 + 1) % cx, y1 = (y0 + 1) % cy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float a = GHash(x0, y0, seed), b = GHash(x1, y0, seed), c = GHash(x0, y1, seed), d = GHash(x1, y1, seed);
            return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
        }

        private static float GFbm(float u, float v, int cx, int cy, int octaves, int seed)
        {
            float sum = 0f, amp = 1f, norm = 0f;
            for (int o = 0; o < octaves; o++)
            {
                sum += GNoise(u, v, cx << o, cy << o, seed + o * 7919) * amp;
                norm += amp;
                amp *= 0.5f;
            }
            return sum / norm;
        }

        /// <summary>Boards along X: floor planks (butt joints, nails on 40 cm joists) or painted crate boards with worn paint.</summary>
        private static void FillPlanks(GenMap g, float T, int rows, int seed, bool painted, Color paint)
        {
            float bw = T / rows;
            EachPixel(g, T, (i, u, v, wx, wy) =>
            {
                int row = Mathf.Min(rows - 1, (int)(wy / bw));
                float ly = wy - row * bw;
                float jA = GHash(row, 1, seed) * T, jB = (jA + T * (0.35f + 0.3f * GHash(row, 2, seed))) % T;
                float dA = Mathf.Abs(wx - jA), dB = Mathf.Abs(wx - jB);
                dA = Mathf.Min(dA, T - dA);
                dB = Mathf.Min(dB, T - dB);
                bool between = jA < jB ? (wx >= jA && wx < jB) : (wx >= jA || wx < jB);
                int piece = painted ? row : row * 2 + (between ? 1 : 0);
                float ph = GHash(piece, 7, seed);
                float grain = GNoise(u, v, 6, rows * 26, seed + piece * 13) * 0.65f + GNoise(u, v, 20, rows * 70, seed + piece * 17 + 3) * 0.35f;
                Color c = Color.Lerp(new Color(0.52f, 0.42f, 0.31f), new Color(0.4f, 0.32f, 0.25f), ph) * (0.78f + grain * 0.38f);
                c = Color.Lerp(c, new Color(0.47f, 0.46f, 0.43f), 0.32f);   // weathered toward grey
                float h = grain * 0.0012f, sm = 0.14f + grain * 0.08f, ao = 1f, mt = 0f;
                if (painted)
                {
                    // paint worn through mostly along the board edges, in small scuffs elsewhere (large blotches read as camouflage)
                    float wear = GFbm(u, v, 18, 18, 4, seed + 61);
                    float edge = Mathf.Clamp01(1f - Mathf.Min(ly, bw - ly) / 0.03f) * 0.3f;
                    c *= 0.8f;
                    if (wear + edge < 0.7f)
                    {
                        c = paint * (0.9f + (GFbm(u, v, 40, 40, 3, seed + 63) - 0.5f) * 0.22f);
                        sm = 0.3f;
                        h += 0.0008f;
                    }
                }
                else
                {
                    float jx = wx % 0.4f;
                    if (Mathf.Abs(jx - 0.2f) < 0.005f && (Mathf.Abs(ly - bw * 0.25f) < 0.005f || Mathf.Abs(ly - bw * 0.75f) < 0.005f))
                    {
                        c = new Color(0.16f, 0.15f, 0.14f);
                        mt = 0.6f;
                        sm = 0.35f;
                    }
                }
                if (ly > bw - 0.006f || (!painted && (dA < 0.003f || dB < 0.003f)))
                {
                    c *= 0.28f;
                    h = -0.01f;
                    ao = 0.5f;
                    sm = 0.05f;
                    mt = 0f;
                }
                g.Alb[i] = c; g.H[i] = h; g.Smooth[i] = sm; g.AO[i] = ao; g.Metal[i] = mt;
            });
        }

        /// <summary>Units in a bond (bricks, concrete blocks, paving slabs) with mortar joints, chipped edges, grime and cracks.</summary>
        private static void FillMasonry(GenMap g, float T, int cols, int rows, float joint, Color a, Color b, Color mortar,
            float burnt, int seed, float chip, float grime, bool running, float crackFrac)
        {
            float uw = T / cols, uh = T / rows;
            EachPixel(g, T, (i, u, v, wx, wy) =>
            {
                int row = Mathf.Min(rows - 1, (int)(wy / uh));
                float ly = wy - row * uh;
                float bx = (wx + (running && (row & 1) == 1 ? uw * 0.5f : 0f)) % T;
                int col = Mathf.Min(cols - 1, (int)(bx / uw));
                float lx = bx - col * uw, fw = uw - joint, fh = uh - joint;
                float n = GFbm(u, v, 128, 128, 3, seed + 3);
                Color c;
                float h, sm, ao = 1f;
                if (lx > fw || ly > fh)
                {
                    c = mortar * (0.82f + n * 0.36f);
                    h = -0.009f;
                    sm = 0.05f;
                    ao = 0.6f;
                }
                else
                {
                    float edge = Mathf.Min(Mathf.Min(lx, fw - lx), Mathf.Min(ly, fh - ly));
                    c = Color.Lerp(a, b, GHash(col, row, seed)) * (0.84f + n * 0.32f);
                    if (GHash(col, row, seed + 13) < burnt) c *= 0.6f;
                    h = (n - 0.5f) * 0.003f;
                    sm = 0.1f + (n - 0.5f) * 0.06f;
                    if (edge < chip * GNoise(u, v, 192, 192, seed + 7)) { c *= 0.8f; h -= 0.005f; ao = 0.85f; }
                    if (crackFrac > 0f && GHash(col, row, seed + 21) < crackFrac)
                    {
                        float ang = GHash(col, row, seed + 23) * Mathf.PI;
                        float px = fw * (0.3f + 0.4f * GHash(col, row, seed + 25)), py = fh * (0.3f + 0.4f * GHash(col, row, seed + 27));
                        float d = Mathf.Abs((lx - px) * Mathf.Sin(ang) - (ly - py) * Mathf.Cos(ang));
                        if (d < 0.0025f + GNoise(u, v, 96, 96, seed + 29) * 0.003f) { c *= 0.4f; h -= 0.004f; ao = 0.7f; }
                    }
                }
                c *= 1f - grime * 0.5f + grime * GFbm(u, v, 4, 4, 3, seed + 31);
                g.Alb[i] = c; g.H[i] = h; g.Smooth[i] = sm; g.AO[i] = ao; g.Metal[i] = 0f;
            });
        }

        /// <summary>Painted render over brick (3.6 m tile): stains, flaked patches showing the brick, bullet pocks.</summary>
        private static void FillRender(GenMap g, Color paint, int seed)
        {
            const float T = 3.6f, uw = 0.225f, uh = 0.075f, joint = 0.01f;
            EachPixel(g, T, (i, u, v, wx, wy) =>
            {
                int row = Mathf.Min(47, (int)(wy / uh));
                float ly = wy - row * uh;
                float bx = (wx + ((row & 1) == 1 ? uw * 0.5f : 0f)) % T;
                int col = Mathf.Min(15, (int)(bx / uw));
                float lx = bx - col * uw;
                float n = GFbm(u, v, 64, 64, 4, seed);
                bool mortar = lx > uw - joint || ly > uh - joint;
                Color brick = mortar ? new Color(0.5f, 0.48f, 0.45f) * (0.85f + n * 0.3f)
                    : Color.Lerp(new Color(0.43f, 0.27f, 0.21f), new Color(0.35f, 0.22f, 0.18f), GHash(col, row, seed + 1)) * (0.85f + n * 0.3f);
                // Flaking in clusters (a slow field says where, a finer one cuts the patch outline): paint, then a ring of the
                // grey base coat, then bare brick in the middle of the larger patches only.
                float flake = GFbm(u, v, 9, 9, 4, seed + 3) * 0.62f + GFbm(u, v, 3, 3, 2, seed + 5) * 0.38f + (n - 0.5f) * 0.08f;
                float stain = GFbm(u, v, 14, 3, 3, seed + 9);
                Color pc = paint * (0.92f + (n - 0.5f) * 0.14f) * (1f - Mathf.Clamp01((stain - 0.55f) * 2.2f) * 0.22f);
                Color c;
                float h, sm, ao = 1f;
                const float t0 = 0.66f;
                if (flake > t0 + 0.06f) { c = brick; h = mortar ? -0.016f : -0.008f; sm = 0.08f; ao = mortar ? 0.6f : 0.85f; }
                else if (flake > t0 + 0.012f) { c = new Color(0.52f, 0.5f, 0.46f) * (0.86f + n * 0.28f); h = -0.004f; sm = 0.07f; ao = 0.9f; }
                else if (flake > t0) { c = pc * 0.62f; h = -0.002f; sm = 0.08f; ao = 0.85f; }
                else { c = pc; h = (n - 0.5f) * 0.002f; sm = 0.12f; }
                float pk = GNoise(u, v, 240, 240, seed + 77);
                if (pk > 0.86f)
                {
                    float kk = (pk - 0.86f) / 0.14f;
                    c *= 1f - 0.55f * kk;
                    h -= 0.006f * kk;
                    ao = Mathf.Min(ao, 1f - 0.4f * kk);
                }
                g.Alb[i] = c; g.H[i] = h; g.Smooth[i] = sm; g.AO[i] = ao; g.Metal[i] = 0f;
            });
        }

        /// <summary>Concrete high-rise facade, 12 m tile of 4 bays by 4 floors: slab bands, panel joints, windows that are glazed,
        /// cracked, boarded or blown out (with soot above), rain streaks under the sills.</summary>
        private static void FillFacade(GenMap g, int seed)
        {
            const float T = 12f, x0 = 0.55f, x1 = 2.45f, y0 = 0.95f, y1 = 2.5f;
            EachPixel(g, T, (i, u, v, wx, wy) =>
            {
                int bay = Mathf.Min(3, (int)(wx / 3f)), fl = Mathf.Min(3, (int)(wy / 3f));
                float lx = wx - bay * 3f, ly = wy - fl * 3f;
                float n1 = GFbm(u, v, 48, 48, 4, seed), n2 = GFbm(u, v, 6, 6, 3, seed + 11);
                float tone = 0.54f + (n1 - 0.5f) * 0.1f + (n2 - 0.5f) * 0.16f;
                Color c = new Color(tone * 1.02f, tone, tone * 0.95f);
                float h = (n1 - 0.5f) * 0.004f, ao = 1f, sm = 0.16f + (n1 - 0.5f) * 0.08f, mt = 0f;
                bool band = ly < 0.36f;
                if (band) { c *= 1.07f; h += 0.03f; }
                if (lx < 0.022f || Mathf.Abs(ly - 0.36f) < 0.012f) { c *= 0.7f; h -= 0.014f; ao = 0.82f; }
                float st = GHash(bay, fl, seed + 5);
                bool blown = st < 0.38f, boarded = st >= 0.38f && st < 0.5f, cracked = st >= 0.5f && st < 0.6f;
                if (lx > x0 + 0.05f && lx < x1 - 0.05f && ly < y0 - 0.09f && !band)
                {
                    float d = (y0 - 0.09f) - ly;
                    c *= 1f - Mathf.Clamp01((GNoise(u, v, 160, 8, seed + 31) - 0.42f) * 2.4f) * Mathf.Clamp01(1f - d / 1.2f) * 0.24f;
                }
                if (blown && lx > x0 - 0.25f && lx < x1 + 0.25f && ly >= y1)
                    c *= 1f - Mathf.Clamp01(1f - (ly - y1) / 0.5f) * (0.35f + GFbm(u, v, 64, 32, 3, seed + 41) * 0.5f) * 0.8f;
                if (lx > x0 - 0.08f && lx < x1 + 0.08f && ly > y0 - 0.09f && ly <= y0)
                {
                    c = new Color(0.62f, 0.61f, 0.58f) * (0.9f + n1 * 0.2f);
                    h += 0.035f;
                    sm = 0.2f;
                }
                if (lx > x0 && lx < x1 && ly > y0 && ly < y1)
                {
                    float edge = Mathf.Min(Mathf.Min(lx - x0, x1 - lx), Mathf.Min(ly - y0, y1 - ly));
                    if (edge < 0.06f) { c *= 0.6f; h -= 0.06f; ao = 0.7f; }
                    else if (blown)
                    {
                        float shard = GNoise(u, v, 384, 384, seed + 9);
                        if (edge < 0.08f + shard * 0.1f && shard > 0.45f) { c = new Color(0.07f, 0.08f, 0.09f); h -= 0.07f; sm = 0.8f; }
                        else
                        {
                            float k = ly > y1 - 0.3f ? 0.06f : 0.025f;
                            c = new Color(k, k, k * 1.05f);
                            h -= 0.3f;
                            ao = 0.25f;
                            sm = 0.05f;
                        }
                    }
                    else if (boarded)
                    {
                        c = new Color(0.44f, 0.38f, 0.29f) * (0.78f + GNoise(u, v, 24, 192, seed + 17) * 0.3f);
                        if ((lx - x0) % 0.62f < 0.012f) c *= 0.45f;
                        h -= 0.045f;
                        sm = 0.12f;
                    }
                    else if (edge < 0.1f || Mathf.Abs(lx - 1.5f) < 0.035f || Mathf.Abs(ly - 2.05f) < 0.03f)
                    {
                        c = new Color(0.17f, 0.17f, 0.18f);
                        h -= 0.05f;
                        sm = 0.35f;
                        mt = 0.3f;
                    }
                    else
                    {
                        float gl = 0.085f + (ly - y0) / (y1 - y0) * 0.07f + (GFbm(u, v, 32, 32, 3, seed + 21) - 0.5f) * 0.05f;
                        c = new Color(gl * 0.9f, gl, gl * 1.12f);
                        h -= 0.07f;
                        sm = 0.9f;
                        if (cracked && GFbm(u, v, 96, 96, 2, seed + 51) > 0.62f) { c = new Color(0.02f, 0.02f, 0.022f); h -= 0.25f; sm = 0.05f; ao = 0.4f; }
                    }
                }
                g.Alb[i] = c; g.H[i] = h; g.Smooth[i] = sm; g.AO[i] = ao; g.Metal[i] = mt;
            });
        }

        /// <summary>Worn yellow and black 45 degree safety stripes (0.5 m tile).</summary>
        /// <summary>Light painted sheet metal to be tinted per material: soft tone variation, thin grime streaks running
        /// down, chips to dark primer and small rust blooms.</summary>
        private static void FillPaintedMetal(GenMap g, float T, int seed)
        {
            EachPixel(g, T, (i, u, v, wx, wy) =>
            {
                float cloud = GFbm(u, v, 4, 4, 4, seed);
                float streak = GNoise(u, v, 56, 3, seed + 5);
                float fine = GNoise(u, v, 180, 180, seed + 9);
                float val = 0.8f + (cloud - 0.5f) * 0.12f - Mathf.Max(0f, streak - 0.6f) * 0.4f + (fine - 0.5f) * 0.03f;
                Color c = new Color(val, val, val);
                float h = 0f, sm = 0.42f + (cloud - 0.5f) * 0.18f;
                if (GFbm(u, v, 44, 44, 3, seed + 21) > 0.8f) { c *= 0.5f; h = -0.0006f; sm = 0.25f; }   // small chips to primer
                float rust = GFbm(u, v, 9, 9, 4, seed + 33);
                if (rust > 0.76f)
                {
                    float k = Mathf.Clamp01((rust - 0.76f) / 0.07f);
                    c = Color.Lerp(c, new Color(0.46f, 0.23f, 0.12f) * (0.8f + fine * 0.4f), k);
                    sm = Mathf.Lerp(sm, 0.08f, k);
                    h -= 0.0005f * k;
                }
                g.Alb[i] = c; g.H[i] = h; g.Smooth[i] = sm; g.AO[i] = 1f; g.Metal[i] = 0f;
            });
        }

        private static void FillHazard(GenMap g, int seed)
        {
            EachPixel(g, 0.5f, (i, u, v, wx, wy) =>
            {
                bool yellow = (wx + wy) % 0.25f < 0.125f;
                float n = GFbm(u, v, 32, 32, 4, seed);
                Color c = (yellow ? new Color(0.86f, 0.66f, 0.1f) : new Color(0.06f, 0.06f, 0.06f)) * (0.88f + n * 0.24f);
                float sm = 0.42f, mt = 0f, h = 0f;
                if (GFbm(u, v, 10, 10, 4, seed + 5) > 0.68f)
                {
                    c = new Color(0.36f, 0.35f, 0.34f) * (0.8f + n * 0.4f);
                    sm = 0.3f;
                    mt = 0.7f;
                    h = -0.0006f;
                }
                g.Alb[i] = c; g.H[i] = h; g.Smooth[i] = sm; g.AO[i] = 1f; g.Metal[i] = mt;
            });
        }
    }
}
