using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Demo.Scripts.Runtime.AttachmentSystem;
using KINEMATION.FPSAnimationFramework.Runtime.Core;
using KINEMATION.FPSAnimationFramework.Runtime.Playables;
using KINEMATION.Shared.KAnimationCore.Runtime.Core;
using LR2.Weapons;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.EditorTools
{
    /// <summary>
    /// B136i, B136r &amp; 11.24.26.3: Builds and upgrades all 5 Kinemation scopes across all 4 primary rifles
    /// (<c>LR2_Mk18</c>, <c>LR2_AK12</c>, <c>LR2_AK74N</c>, <c>LR2_FAL</c>), generates clean iron-sight vs scoped flat-rail
    /// skinned mesh variants (so iron sights toggle ON when unscoped and completely OFF when a scope is fitted),
    /// boresights every <c>AimPoint</c> and PiP <c>Camera</c> to sub-millimeter precision, and upgrades <c>LR2/PipScope</c>
    /// materials and grenade throw animation.
    /// </summary>
    public static class LR2ScopeBuilder
    {
        private const string GrenadeAnimPath = "Assets/KinemationDemo/Animations/Locomotion/Curve/Actions/C_Grenade_Toss.anim";
        private const string CallEmoteTemplatePath = "Assets/KinemationDemo/Animations/Weapons/General/AA_CallEmote.asset";
        private const string OutGrenadeAssetPath = "Assets/LR2/Data/Weapons/AA_LR2_GrenadeThrow.asset";
        private const string MeshOutDir = "Assets/LR2/Data/Weapons/Meshes";

        private struct WeaponOpticMountSpec
        {
            public string prefabPath;
            public string id;
            public float railTopY;
            public Vector2 scopeZRange;
            public float mountZ;
            // Iron-sight eye point (camera position in ADS) in the weapon-root frame. Heights come from the older Lead Rush
            // project, whose iron sights lined up (rear aperture and front post centred); the AK-74N uses Kinemation's own
            // DefaultAimPoint height. A low eye looks over the hand into the bottom of the rear sight.
            public Vector3 ironAimPos;
            // Path (under the weapon root) of a rear sight to show only with iron sights, when the gun mesh has none.
            public string ironRearSightSource;
            // B246: where along the gun the modelled rear sight (LR2IronSightModel) stands, weapon-root z. Not 0 = the gun's
            // own rear sight is folded away in the iron-sight mesh and this one is shown instead. Each sits about 100 mm
            // in front of the eye point (the Mk18 121 mm: its rail ends there), so the ring covers the same angle on every gun.
            public float ironRearZ;
            // B246: box (weapon-root z range, cut height) of a rear sight that only the gun's iron-sight mesh carries, folded
            // down in that mesh. Used when the scoped mesh comes from another source that has no rear sight (Mk18).
            public float ironOwnRearZMin, ironOwnRearZMax, ironOwnRearYCut;
            // Sight post removal boxes in weapon-root rest space: (zMin, zMax, yCut) within |x| < xHalfWidth
            public float removeHalfX;
            public float frontZMin, frontZMax, frontYCut;
            public float rearZMin, rearZMax, rearYCut;
            public bool addTopRailBridge;
            public float railBridgeZMin, railBridgeZMax, railBridgeY;
        }

        // B235 SVD, measured on the model with its body 4 cm back: cover top y 0.0265 from z -0.18 to 0.08, post tip y 0.0415 at
        // z 0.690 inside a ring up to 0.0484, rear leaf z 0.096 to 0.17 up to y 0.0375.
        private const string SvdFbxPath = "Assets/Demo/Items/SVD/SVD.fbx";
        private const float SvdRailTopY = 0.0280f;
        private static readonly Vector2 SvdScopeZRange = new Vector2(-0.16f, 0.09f);
        private const float SvdMountZ = -0.030f;
        private static readonly Vector3 SvdIronAimPos = new Vector3(0f, 0.0415f, -0.226f);
        private const float SvdIronRearZ = -0.126f;
        private const float SvdRemoveHalfX = 0.022f;
        private const float SvdFrontZMin = 0.665f, SvdFrontZMax = 0.706f, SvdFrontYCut = 0.0240f;
        private const float SvdRearZMin = 0.090f, SvdRearZMax = 0.172f, SvdRearYCut = 0.0310f;   // over the sight base, so the handguard (top y 0.0358) counts as no part of the sight
        private static readonly float SvdRailBridgeZMin = LR2RailGeo.SVD.z0, SvdRailBridgeZMax = LR2RailGeo.SVD.z1, SvdRailBridgeY = LR2RailGeo.SVD.top;

        private static readonly WeaponOpticMountSpec[] WeaponSpecs =
        {
            new WeaponOpticMountSpec
            {
                id = "Mk18",
                prefabPath = "Assets/LR2/Prefabs/Weapons/LR2_Mk18.prefab",
                railTopY = 0.0400f,
                scopeZRange = new Vector2(-0.10f, 0.24f),
                mountZ = 0.015f,
                ironAimPos = new Vector3(0f, 0.0685f, -0.218f),
                ironRearSightSource = "",
                ironRearZ = -0.097f,
                // the flip-up rear sight of W_Mk18_ReloadEmpty: 120 to 160 mm from the eye, top 1.8 mm over the line of sight
                ironOwnRearZMin = -0.104f, ironOwnRearZMax = -0.052f, ironOwnRearYCut = 0.0405f,
                removeHalfX = 0.022f,
                frontZMin = 0.260f, frontZMax = 0.345f, frontYCut = 0.0385f,
                rearZMin = 0f, rearZMax = -1f, rearYCut = 9f, // Mk18_Core already omits rear flip-up sight
                addTopRailBridge = false
            },
            new WeaponOpticMountSpec
            {
                id = "AK12",
                prefabPath = "Assets/LR2/Prefabs/Weapons/LR2_AK12.prefab",
                railTopY = 0.0445f,
                scopeZRange = new Vector2(-0.08f, 0.22f),
                mountZ = 0.015f,
                // B180: the eye sat 28.5 mm behind the rear aperture (z -0.183), inside the camera's 30 mm near clip plane, so the
                // plane cut the aperture in every ADS frame and deeper when strafing, backing up or firing (measured with
                // aim-audit clip). At -0.213 the nearest surface (the receiver's rear end) was 47 mm away at rest but 32 mm going
                // into ADS while backing up and firing; at -0.228 it keeps 30 mm (near plane) + the worst motion + margin.
                ironAimPos = new Vector3(0f, 0.0570f, -0.228f),
                ironRearZ = -0.128f,
                removeHalfX = 0.022f,
                frontZMin = 0.275f, frontZMax = 0.355f, frontYCut = 0.0435f,
                rearZMin = -0.175f, rearZMax = -0.090f, rearYCut = 0.0438f,
                addTopRailBridge = false
            },
            new WeaponOpticMountSpec
            {
                id = "AK74N",
                prefabPath = "Assets/LR2/Prefabs/Weapons/LR2_AK74N.prefab",
                railTopY = 0.0455f,
                scopeZRange = new Vector2(-0.16f, 0.14f),
                mountZ = -0.020f,
                // B180: the receiver's rear top (z -0.168, 9 mm under the sight line) was 22 mm from the eye at -0.190, inside
                // the 30 mm near clip plane in every ADS frame (hidden before by the clearance audit's bake-scale bug)
                ironAimPos = new Vector3(0f, 0.0520f, -0.226f),
                ironRearZ = -0.126f,
                removeHalfX = 0.022f,
                frontZMin = 0.430f, frontZMax = 0.515f, frontYCut = 0.0260f,
                rearZMin = 0.020f, rearZMax = 0.170f, rearYCut = 0.0450f,
                addTopRailBridge = true,
                railBridgeZMin = LR2RailGeo.AK74N.z0, railBridgeZMax = LR2RailGeo.AK74N.z1, railBridgeY = LR2RailGeo.AK74N.top
            },
            new WeaponOpticMountSpec
            {
                id = "FAL",
                prefabPath = "Assets/LR2/Prefabs/Weapons/LR2_FAL.prefab",
                railTopY = 0.0325f,
                scopeZRange = new Vector2(-0.09f, 0.18f),
                mountZ = 0.020f,
                ironAimPos = new Vector3(0f, 0.0480f, -0.218f),
                ironRearZ = -0.118f,
                removeHalfX = 0.022f,
                frontZMin = 0.380f, frontZMax = 0.455f, frontYCut = 0.0335f,
                rearZMin = -0.165f, rearZMax = -0.100f, rearYCut = 0.0336f,
                addTopRailBridge = true,
                railBridgeZMin = LR2RailGeo.FAL.z0, railBridgeZMax = LR2RailGeo.FAL.z1, railBridgeY = LR2RailGeo.FAL.top
            },
            new WeaponOpticMountSpec
            {
                id = "SVD",
                prefabPath = "Assets/LR2/Prefabs/Weapons/LR2_SVD.prefab",
                railTopY = SvdRailTopY,
                scopeZRange = SvdScopeZRange,
                mountZ = SvdMountZ,
                ironAimPos = SvdIronAimPos,
                ironRearSightSource = "",
                ironRearZ = SvdIronRearZ,
                removeHalfX = SvdRemoveHalfX,
                frontZMin = SvdFrontZMin, frontZMax = SvdFrontZMax, frontYCut = SvdFrontYCut,
                rearZMin = SvdRearZMin, rearZMax = SvdRearZMax, rearYCut = SvdRearYCut,
                addTopRailBridge = true,
                railBridgeZMin = SvdRailBridgeZMin, railBridgeZMax = SvdRailBridgeZMax, railBridgeY = SvdRailBridgeY
            }
        };

        private struct OpticTemplateSpec
        {
            public string key;
            public string prefabPath;
            public float zOffset;
            public float ySink;
            public float xOffset;
            public float eyeReliefBehindRear;
            public float fovZoom;
            public float sensitivity;
            public bool isDovetail1P29;
            public bool isPip;
        }

        private static readonly OpticTemplateSpec[] OpticSpecs =
        {
            new OpticTemplateSpec
            {
                key = "HoloSight",
                prefabPath = "Assets/KinemationDemo/Meshes/Attachments/Holosight/HoloSight.prefab",
                zOffset = 0.000f, ySink = 0.0030f, xOffset = 0f,
                eyeReliefBehindRear = 0.145f, fovZoom = 0.72f, sensitivity = 0.80f,
                isDovetail1P29 = false, isPip = false
            },
            new OpticTemplateSpec
            {
                key = "RedDot",
                prefabPath = "Assets/KinemationDemo/Meshes/Attachments/Reddot/RedDot.prefab",
                zOffset = 0.015f, ySink = 0.0028f, xOffset = 0f,
                // B180: +30 mm; at 0.130 the rail behind the sight came within 21-32 mm of the eye when backing up and firing
                // (the FAL's tall mount swings its rear 24 mm toward the eye when the muzzle kicks up)
                eyeReliefBehindRear = 0.160f, fovZoom = 0.82f, sensitivity = 0.88f,
                isDovetail1P29 = false, isPip = false
            },
            new OpticTemplateSpec
            {
                key = "Trijicon",
                prefabPath = "Assets/KinemationDemo/Meshes/Attachments/Acog/Trijicon.prefab",
                zOffset = 0.005f, ySink = 0.0038f, xOffset = 0f,
                eyeReliefBehindRear = 0.085f, fovZoom = 0.50f, sensitivity = 0.50f,
                isDovetail1P29 = false, isPip = true
            },
            new OpticTemplateSpec
            {
                key = "1P29",
                prefabPath = "Assets/KinemationDemo/Meshes/Attachments/1P29/1P29.prefab",
                zOffset = -0.045f, ySink = 0.024f, xOffset = 0.0099f,
                eyeReliefBehindRear = 0.115f, fovZoom = 0.50f, sensitivity = 0.50f,
                isDovetail1P29 = true, isPip = true
            },
            new OpticTemplateSpec
            {
                key = "SniperScope",
                prefabPath = "Assets/KinemationDemo/Meshes/Attachments/LongRangeScope/SniperScope.prefab",
                zOffset = 0.025f, ySink = 0.0002f, xOffset = 0f,
                eyeReliefBehindRear = 0.120f, fovZoom = 0.30f, sensitivity = 0.30f,
                isDovetail1P29 = false, isPip = true
            }
        };

        public static void UpgradePipScopesAndGrenades()
        {
            LR2PrefabRefresh.ReimportAll();
            int scopesUpgraded = UpgradePipScopeMaterials();
            int sightMatsUpdated = UpgradeReflexReticleMaterials();
            int unifiedWeapons = BuildUnifiedWeaponScopes();
            int quadsRemoved = CleanWeaponScopePrefabs();
            int grenadesFixed = AssignGrenadeThrowClipToWeapons();
            AssetDatabase.SaveAssets();
            Debug.Log($"[LR2] LR2ScopeBuilder: upgraded {scopesUpgraded} PiP materials, {sightMatsUpdated} reflex reticles, configured {unifiedWeapons} rifles with 6 sight options (Iron+5 scopes), stripped {quadsRemoved} quad(s), updated {grenadesFixed} grenade throws.");
        }

        [MenuItem("LR2/Rebuild Unified Weapon Scopes")]
        public static void RebuildUnifiedWeaponScopesMenu()
        {
            UpgradePipScopesAndGrenades();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private static int UpgradeReflexReticleMaterials()
        {
            Shader unlit = Shader.Find("HDRP/Unlit");
            if (unlit == null) return 0;
            int updated = 0;
            string[] mats =
            {
                "Assets/KinemationDemo/Meshes/Attachments/Holosight/Reticle/sight.mat",
                "Assets/KinemationDemo/Meshes/Attachments/Reddot/Mesh/M_Reddot.mat"
            };
            foreach (var p in mats)
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(p);
                if (mat == null) continue;
                Texture tex = mat.HasProperty("_UnlitColorMap") ? mat.GetTexture("_UnlitColorMap") : null;
                if (tex == null) tex = ReadSavedTex(mat, "_BaseMap") ?? ReadSavedTex(mat, "_MainTex");
                if (tex == null)
                {
                    string dir = Path.GetDirectoryName(p).Replace('\\', '/');
                    foreach (var g in AssetDatabase.FindAssets("t:Texture2D", new[] { dir }))
                    {
                        tex = AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(g));
                        if (tex != null) break;
                    }
                }
                mat.shader = unlit;
                mat.SetFloat("_SurfaceType", 1f);
                mat.SetFloat("_BlendMode", 1f);
                mat.SetFloat("_AlphaCutoffEnable", 0f);
                if (tex != null) mat.SetTexture("_UnlitColorMap", tex);
                mat.SetColor("_UnlitColor", p.Contains("Reddot") ? new Color(4.5f, 0.25f, 0.16f, 1f) : new Color(3.4f, 0.22f, 0.14f, 1f));
                mat.SetFloat("_DoubleSidedEnable", 1f);
                HDMaterial.ValidateMaterial(mat);
                EditorUtility.SetDirty(mat);
                updated++;
            }
            return updated;
        }

        private static int StripMissingScriptsRecursive(GameObject root)
        {
            if (root == null) return 0;
            int removed = 0;
            foreach (var tf in root.GetComponentsInChildren<Transform>(true))
                if (tf != null) removed += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(tf.gameObject);
            return removed;
        }

        private static int BuildUnifiedWeaponScopes()
        {
            LR2EditorUtil.EnsureFolder(MeshOutDir);
            var opticPrefabs = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);
            foreach (var o in OpticSpecs)
            {
                var p = AssetDatabase.LoadAssetAtPath<GameObject>(o.prefabPath);
                if (p != null) opticPrefabs[o.key] = p;
                else Debug.LogWarning("[LR2ScopeBuilder] Missing scope template: " + o.prefabPath);
            }

            Material railMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/LR2/Materials/Weapons/M_AK12_Steel.mat")
                            ?? AssetDatabase.LoadAssetAtPath<Material>("Assets/LR2/Materials/Weapons/M_AK12_Polymer.mat");

            int configured = 0;
            foreach (var spec in WeaponSpecs)
            {
                var prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(spec.prefabPath);
                if (prefabAsset == null) continue;
                var contents = PrefabUtility.LoadPrefabContents(spec.prefabPath);
                if (contents == null) continue;

                try
                {
                    StripMissingScriptsRecursive(contents);

                    // Normalize prefab root transform (e.g. LR2_FAL had non-zero authoring offset)
                    contents.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    contents.transform.localScale = Vector3.one;

                    var firearm = contents.GetComponent<LR2Firearm>();
                    var entity = contents.GetComponent<FPSAnimatorEntity>();
                    if (firearm == null || entity == null) continue;

                    // Pick active primary body SkinnedMeshRenderer
                    SkinnedMeshRenderer primarySmr = PickPrimaryBodyRenderer(contents, spec.id, out SkinnedMeshRenderer secondaryMk18Smr);
                    if (primarySmr == null || primarySmr.sharedMesh == null)
                    {
                        Debug.LogWarning($"[LR2ScopeBuilder] No primary SkinnedMeshRenderer on {spec.id}");
                        continue;
                    }

                    // Build clean IronSights and ScopedNoIrons meshes + capture matching material arrays
                    Mesh ironMesh;
                    Mesh scopedMesh;
                    Material[] ironMats = primarySmr.sharedMaterials;
                    Material[] scopedMats = primarySmr.sharedMaterials;
                    if (spec.id == "Mk18")
                    {
                        Mesh coreBase = primarySmr.sharedMesh;
                        string origCorePath = "Assets/KinemationDemo/Meshes/Weapons/Mk18/Mk18_Core.fbx";
                        var loadedCore = AssetDatabase.LoadAllAssetsAtPath(origCorePath).OfType<Mesh>().FirstOrDefault(m => m.vertices.Length > 10000);
                        if (loadedCore != null) coreBase = loadedCore;

                        Mesh reloadEmptyMesh = secondaryMk18Smr != null ? secondaryMk18Smr.sharedMesh : null;
                        if (reloadEmptyMesh == null)
                        {
                            string rePath = "Assets/KinemationDemo/Meshes/Weapons/Mk18/W_Mk18_ReloadEmpty.fbx";
                            reloadEmptyMesh = AssetDatabase.LoadAllAssetsAtPath(rePath).OfType<Mesh>().FirstOrDefault(m => m.vertices.Length > 10000);
                        }

                        if (secondaryMk18Smr != null && secondaryMk18Smr.sharedMaterials != null && secondaryMk18Smr.sharedMaterials.Length > 0)
                            ironMats = secondaryMk18Smr.sharedMaterials;

                        if (reloadEmptyMesh != null && secondaryMk18Smr != null)
                            ironMesh = SaveRemappedMk18IronMesh(reloadEmptyMesh, secondaryMk18Smr.bones, primarySmr.bones, $"{MeshOutDir}/Mesh_Mk18_IronSights.asset");
                        else if (reloadEmptyMesh != null)
                            ironMesh = SaveMeshCopy(reloadEmptyMesh, $"{MeshOutDir}/Mesh_Mk18_IronSights.asset");
                        else
                            ironMesh = coreBase;

                        // B246: this iron-sight mesh carries its own flip-up rear sight (36 mm tall, a small hexagonal aperture
                        // on a 12 mm wide body) 25 mm in front of the modelled ring. It stood in the middle of the view
                        // (b246_sights3: its top 0.7 degrees over the line of sight), so it is folded onto the rail.
                        if (spec.ironRearZ != 0f && spec.ironOwnRearZMax > spec.ironOwnRearZMin)
                            ironMesh = BuildScopedNoIronsMesh(contents.transform, primarySmr, ironMesh, spec, $"{MeshOutDir}/Mesh_Mk18_IronsNewRear.asset",
                                foldFront: false, rearBox: new Vector3(spec.ironOwnRearZMin, spec.ironOwnRearZMax, spec.ironOwnRearYCut));

                        scopedMesh = BuildScopedNoIronsMesh(contents.transform, primarySmr, coreBase, spec, $"{MeshOutDir}/Mesh_Mk18_ScopedNoIrons.asset");
                        if (secondaryMk18Smr != null) secondaryMk18Smr.gameObject.SetActive(false);
                    }
                    else
                    {
                        Mesh baseOrig = FindOriginalFbxMesh(spec.id, primarySmr.sharedMesh);
                        if (primarySmr.sharedMesh != baseOrig) primarySmr.sharedMesh = baseOrig;
                        // B246: with the modelled rear sight, the iron-sight mesh is the gun with its own rear sight folded
                        // away and its front sight kept.
                        ironMesh = spec.ironRearZ != 0f && spec.rearZMax > spec.rearZMin
                            ? BuildScopedNoIronsMesh(contents.transform, primarySmr, baseOrig, spec, $"{MeshOutDir}/Mesh_{spec.id}_IronsNewRear.asset", foldFront: false)
                            : baseOrig;
                        scopedMesh = BuildScopedNoIronsMesh(contents.transform, primarySmr, baseOrig, spec, $"{MeshOutDir}/Mesh_{spec.id}_ScopedNoIrons.asset");
                    }

                    // Keep aim points and unified scopes cleanly at weapon root (scale=1, rot=identity), matching Kinemation's prefabs
                    Transform attachParent = contents.transform;

                    float ironEyeY = spec.ironAimPos.y;
                    if (spec.id == "Mk18")
                    {
                        float measuredTipY = MeasureMk18FrontSightTipY(contents.transform, primarySmr, ironMesh, ironEyeY);
                        ironEyeY = measuredTipY;
                    }

                    // Create / update IronAimPoint in weapon root frame
                    var oldIronAp = contents.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t != null && t.name == "LR2_IronAimPoint");
                    if (oldIronAp != null) UnityEngine.Object.DestroyImmediate(oldIronAp.gameObject);
                    var ironAp = new GameObject("LR2_IronAimPoint").transform;
                    ironAp.SetParent(attachParent, false);
                    ironAp.position = new Vector3(spec.ironAimPos.x, ironEyeY, spec.ironAimPos.z);
                    ironAp.rotation = Quaternion.identity;

                    // Create / update canted side-of-gun PointAim point (toggled via V while ADS, Kinemation PointAiming parity)
                    var oldPointAim = contents.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t != null && t.name == "LR2_PointAim");
                    if (oldPointAim != null) UnityEngine.Object.DestroyImmediate(oldPointAim.gameObject);
                    var pointAimTf = new GameObject("LR2_PointAim").transform;
                    pointAimTf.SetParent(attachParent, false);
                    pointAimTf.position = new Vector3(0.052f, spec.railTopY + 0.008f, -0.228f);
                    pointAimTf.rotation = Quaternion.Euler(0f, 0f, 45f);

                    // Procedural KAC/LMT-style rear peep iron sight for MK18 (replaces skewed Trijicon backup triangle)
                    var ironOnly = new List<GameObject>();
                    var oldIronRear = contents.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t != null && t.name == "LR2_IronRearSight");
                    if (oldIronRear != null) UnityEngine.Object.DestroyImmediate(oldIronRear.gameObject);
                    if (spec.ironRearZ != 0f)
                    {
                        // B246 (user 12-15: "too much stuff on the back, not clear view", "new back sight needs to be 3d
                        // modelled"): one modelled rear sight for every rifle, standing on whatever is under it.
                        Material rearMat = IronSightMaterial() ?? railMat;
                        float seatY = LR2MeshCut.TopSurface(ironMesh, SkinToRoot(contents.transform, primarySmr, ironMesh),
                                                  -0.009f, 0.009f, spec.ironRearZ - 0.0065f, spec.ironRearZ + 0.0065f, spec.railTopY - 0.012f, ironEyeY - 0.004f);
                        if (float.IsNaN(seatY)) seatY = spec.railTopY;
                        seatY = Mathf.Clamp(seatY, spec.railTopY - 0.006f, spec.railTopY + 0.004f);
                        var rear = BuildModelledRearSight(attachParent, spec.id, seatY, ironEyeY, spec.ironRearZ, spec.ironAimPos.z, rearMat);
                        if (rear != null) ironOnly.Add(rear);
                        LogIronSightView(contents, spec, primarySmr, ironMesh, ironEyeY, rear);
                    }
                    else if (!string.IsNullOrEmpty(spec.ironRearSightSource))
                    {
                        var src = contents.transform.Find(spec.ironRearSightSource);
                        if (src == null) Debug.LogError($"[LR2ScopeBuilder] {spec.id}: rear sight '{spec.ironRearSightSource}' not found; iron view has no rear aperture.");
                        else
                        {
                            var rear = UnityEngine.Object.Instantiate(src.gameObject, attachParent, true);
                            rear.name = "LR2_IronRearSight";
                            rear.SetActive(true);
                            foreach (var c in rear.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
                            var parts = rear.GetComponentsInChildren<Renderer>(true);
                            if (parts.Length > 0)
                            {
                                Bounds b = parts[0].bounds;
                                foreach (var r in parts) b.Encapsulate(r.bounds);
                                const float apertureBelowTop = 0.0026f;
                                rear.transform.position += new Vector3(-b.center.x, ironEyeY + apertureBelowTop - b.max.y, 0f);
                            }
                            ironOnly.Add(rear);
                        }
                    }

                    // Create optional Picatinny rail bridge for AK74N / FAL
                    var oldRail = contents.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t != null && t.name == "LR2_TopRailBridge");
                    if (oldRail != null) UnityEngine.Object.DestroyImmediate(oldRail.gameObject);
                    Transform topRailTf = null;
                    if (spec.addTopRailBridge)
                    {
                        var railGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        UnityEngine.Object.DestroyImmediate(railGo.GetComponent<Collider>());
                        railGo.name = "LR2_TopRailBridge";
                        railGo.layer = contents.layer;
                        railGo.transform.SetParent(contents.transform, false);
                        float len = Mathf.Max(0.08f, spec.railBridgeZMax - spec.railBridgeZMin);
                        float midZ = 0.5f * (spec.railBridgeZMin + spec.railBridgeZMax);
                        railGo.transform.position = new Vector3(0f, spec.railBridgeY - 0.004f, midZ);
                        railGo.transform.rotation = Quaternion.identity;
                        railGo.transform.localScale = new Vector3(0.021f, 0.008f, len);
                        var rr = railGo.GetComponent<MeshRenderer>();
                        if (rr != null && railMat != null) rr.sharedMaterial = railMat;
                        railGo.SetActive(false);
                        topRailTf = railGo.transform;
                    }

                    // Remove any previous unified scopes container & hide legacy standalone scopes so nothing doubles up
                    var oldUnified = contents.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t != null && t.name == "LR2_UnifiedScopes");
                    if (oldUnified != null) UnityEngine.Object.DestroyImmediate(oldUnified.gameObject);
                    foreach (var oldSa in contents.GetComponentsInChildren<ScopeAttachment>(true))
                    {
                        if (oldSa == null) continue;
                        oldSa.gameObject.SetActive(false);
                    }
                    foreach (var t in contents.GetComponentsInChildren<Transform>(true))
                    {
                        if (t == null) continue;
                        if (t.name == "RMRMount" || t.name == "SideScope" || t.name == "PointAim")
                            t.gameObject.SetActive(false);
                    }

                    var unifiedRoot = new GameObject("LR2_UnifiedScopes").transform;
                    unifiedRoot.SetParent(contents.transform, false);
                    unifiedRoot.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    unifiedRoot.localScale = Vector3.one;

                    var installedScopes = new List<ScopeAttachment>(OpticSpecs.Length);
                    foreach (var os in OpticSpecs)
                    {
                        if (!opticPrefabs.TryGetValue(os.key, out var oPrefab) || oPrefab == null) continue;
                        var inst = (GameObject)PrefabUtility.InstantiatePrefab(oPrefab, unifiedRoot);
                        PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                        inst.name = $"LR2_Scope_{os.key}";
                        SetLayerRecursive(inst, contents.layer);
                        StripMissingScriptsRecursive(inst);

                        // Strip any colliders, duplicate ReticleCamera (keep single PiP camera such as 1P29's), and Trijicon piggyback RMR
                        foreach (var col in inst.GetComponentsInChildren<Collider>(true))
                            if (col != null) UnityEngine.Object.DestroyImmediate(col);
                        var scopeCams = inst.GetComponentsInChildren<Camera>(true);
                        if (scopeCams.Length > 1)
                        {
                            bool keptPrimary = false;
                            foreach (var cam in scopeCams)
                            {
                                if (cam == null) continue;
                                bool isReticle = cam.gameObject.name.IndexOf("ReticleCamera", StringComparison.OrdinalIgnoreCase) >= 0;
                                if ((isReticle || cam.targetTexture == null) && (keptPrimary || cam.targetTexture == null))
                                    UnityEngine.Object.DestroyImmediate(cam.gameObject);
                                else
                                    keptPrimary = true;
                            }
                        }
                        foreach (var sub in inst.GetComponentsInChildren<Transform>(true))
                        {
                            if (sub == null) continue;
                            if (sub.name == "RMRMount" || sub.name == "rearsight" || sub.name == "LR2_Crosshair" ||
                                (os.key == "Trijicon" && sub.name == "Reddot" && sub.gameObject != inst))
                                sub.gameObject.SetActive(false);
                        }
                        foreach (var subSa in inst.GetComponentsInChildren<ScopeAttachment>(true))
                            if (subSa != null && subSa.gameObject != inst) UnityEngine.Object.DestroyImmediate(subSa);

                        var sa = (inst.TryGetComponent<ScopeAttachment>(out var hasScopeAttachment8) ? hasScopeAttachment8 : inst.AddComponent<ScopeAttachment>());
                        sa.aimFovZoom = os.fovZoom;
                        sa.sensitivityMultiplier = os.sensitivity;
                        sa.attachmentLayerSettings = new List<FPSAnimatorLayerSettings>(); // No weapon-specific skeletal offset override

                        // Place scope in weapon-root coordinates first
                        float targetY;
                        float targetX = os.xOffset;
                        float targetZ = Mathf.Clamp(spec.mountZ + os.zOffset, spec.scopeZRange.x, spec.scopeZRange.y);

                        if (os.isDovetail1P29)
                        {
                            if (spec.id == "AK74N")
                            {
                                // Native AK-74N side-dovetail coordinates calibrated to receiver lug
                                inst.transform.position = new Vector3(-0.0036f, -0.0019f, -0.0967f);
                            }
                            else
                            {
                                // Rail-mounted 1P29 on MK18 / AK12 / FAL: optically centered X = 0, clamp perched at railTopY
                                targetY = spec.railTopY - os.ySink;
                                inst.transform.position = new Vector3(targetX, targetY, targetZ);
                            }
                        }
                        else
                        {
                            targetY = spec.railTopY - os.ySink;
                            inst.transform.position = new Vector3(targetX, targetY, targetZ);
                        }
                        inst.transform.rotation = Quaternion.identity;

                        // If gun needs a top rail bridge (AK74N/FAL/SVD), attach a local rail bridge child. The 1P29 too (12-24): the
                        // cover under the rail is levelled by LR2RailRebuild and would show bare under it.
                        if (topRailTf != null)
                        {
                            var railCopy = UnityEngine.Object.Instantiate(topRailTf.gameObject);
                            railCopy.name = "LR2_ScopeRailBridge";
                            railCopy.SetActive(true);
                            railCopy.transform.SetPositionAndRotation(topRailTf.position, Quaternion.identity);
                            railCopy.transform.SetParent(inst.transform, true);
                        }

                        // Boresight reticle / PiP lens / Camera / AimPoint to sub-millimeter accuracy in weapon root space
                        Renderer opticWindow = FindOpticWindowRenderer(inst, os.isPip);
                        if (!os.isPip && opticWindow != null)
                        {
                            ApplyReflexMark(opticWindow, os.key);
                            BuildSightGlass(inst, opticWindow, spec.id, os.key);
                        }
                        Bounds totalBnd = MeasureRendererBounds(inst);
                        Vector3 winCenter = opticWindow != null ? opticWindow.bounds.center : (sa.aimPoint != null ? sa.aimPoint.position : totalBnd.center);
                        float scopeRearZ = opticWindow != null ? opticWindow.bounds.min.z : totalBnd.min.z;

                        Transform apTf = sa.aimPoint;
                        if (apTf == null)
                        {
                            var existingAp = inst.transform.Find("AimPoint");
                            apTf = existingAp != null ? existingAp : new GameObject("AimPoint").transform;
                            apTf.SetParent(inst.transform, false);
                            sa.aimPoint = apTf;
                        }
                        // B180: the red dot's eye never sits further forward than 13.5 cm behind the gun root (was 10 cm: three of
                        // the four red dots were clamped there with the rail behind the sight 40-45 mm from the eye, and backing up
                        // while firing brought it to 21-32 mm, through or right at the 30 mm near clip plane). The other optics keep
                        // their eye points (57-121 mm from the nearest surface in the same audit).
                        float apZMax = os.key == "RedDot" ? -0.135f : -0.10f;
                        float apZ = Mathf.Clamp(scopeRearZ - os.eyeReliefBehindRear, -0.32f, apZMax);
                        apTf.position = new Vector3(winCenter.x, winCenter.y, apZ);
                        apTf.rotation = Quaternion.identity;

                        // Align PiP Camera cleanly onto the exact same optical axis (winCenter.x, winCenter.y) ahead of hand/thumb
                        foreach (var cam in inst.GetComponentsInChildren<Camera>(true))
                        {
                            if (cam == null) continue;
                            float camZ = Mathf.Max(cam.transform.position.z, 0.28f);
                            cam.transform.position = new Vector3(winCenter.x, winCenter.y, camZ);
                            cam.transform.rotation = Quaternion.identity;
                            cam.enabled = false;
                            cam.allowHDR = true;
                            cam.nearClipPlane = 0.06f;
                            cam.farClipPlane = 450f;
                            var hd = (cam.TryGetComponent<HDAdditionalCameraData>(out var hasHDAdditionalCameraData9) ? hasHDAdditionalCameraData9 : cam.gameObject.AddComponent<HDAdditionalCameraData>());
                            hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                            hd.SMAAQuality = HDAdditionalCameraData.SMAAQualityLevel.Medium;
                            hd.stopNaNs = true;
                            var al = cam.GetComponent<AudioListener>();
                            if (al != null) UnityEngine.Object.DestroyImmediate(al);
                            EditorUtility.SetDirty(cam);
                        }

                        inst.SetActive(false);
                        installedScopes.Add(sa);
                        EditorUtility.SetDirty(sa);
                    }

                    int defaultScopeIdx = spec.id == "SVD"
                        ? installedScopes.FindIndex(s => s != null && s.name == "LR2_Scope_Trijicon")
                        : 0;
                    if (defaultScopeIdx < 0) defaultScopeIdx = 0;
                    for (int i = 0; i < installedScopes.Count; i++)
                        if (installedScopes[i] != null) installedScopes[i].gameObject.SetActive(i == defaultScopeIdx);

                    if (topRailTf != null) UnityEngine.Object.DestroyImmediate(topRailTf.gameObject);

                    // Assign LR2Firearm serialized scope & iron-sight fields
                    var fso = new SerializedObject(firearm);
                    fso.FindProperty("primaryBodyRenderer").objectReferenceValue = primarySmr;
                    fso.FindProperty("ironSightsMesh").objectReferenceValue = ironMesh;
                    fso.FindProperty("scopedNoIronsMesh").objectReferenceValue = scopedMesh;
                    void SetMatArray(string propName, Material[] arr)
                    {
                        var mp = fso.FindProperty(propName);
                        if (mp == null || arr == null) return;
                        mp.arraySize = arr.Length;
                        for (int mIdx = 0; mIdx < arr.Length; mIdx++)
                            mp.GetArrayElementAtIndex(mIdx).objectReferenceValue = arr[mIdx];
                    }
                    SetMatArray("ironSightsMaterials", ironMats);
                    SetMatArray("scopedNoIronsMaterials", scopedMats);
                    fso.FindProperty("ironAimPoint").objectReferenceValue = ironAp;
                    var pointAimProp = fso.FindProperty("pointAimPoint");
                    if (pointAimProp != null) pointAimProp.objectReferenceValue = pointAimTf;
                    var ironOnlyProp = fso.FindProperty("ironSightOnlyObjects");
                    if (ironOnlyProp != null)
                    {
                        ironOnlyProp.arraySize = ironOnly.Count;
                        for (int k = 0; k < ironOnly.Count; k++) ironOnlyProp.GetArrayElementAtIndex(k).objectReferenceValue = ironOnly[k];
                    }

                    var sgProp = fso.FindProperty("scopeGroups");
                    sgProp.ClearArray();
                    sgProp.InsertArrayElementAtIndex(0);
                    var firstGrp = sgProp.GetArrayElementAtIndex(0);
                    var attList = firstGrp.FindPropertyRelative("attachments");
                    attList.ClearArray();
                    for (int i = 0; i < installedScopes.Count; i++)
                    {
                        attList.InsertArrayElementAtIndex(i);
                        attList.GetArrayElementAtIndex(i).objectReferenceValue = installedScopes[i];
                    }
                    fso.FindProperty("kinemationAttachments").boolValue = true;
                    fso.FindProperty("gateWallTuckInAds").boolValue = true;
                    fso.ApplyModifiedPropertiesWithoutUndo();

                    // Set default active prefab look (HoloSight for rifles, ACOG 4X for SVD)
                    if (scopedMesh != null) primarySmr.sharedMesh = scopedMesh;
                    if (installedScopes.Count > 0 && installedScopes[defaultScopeIdx].aimPoint != null)
                        entity.defaultAimPoint = installedScopes[defaultScopeIdx].aimPoint;

                    if (spec.id == "Mk18")
                        LR2Mk18BarrelBuilder.ApplyToPrefab(contents);
                    // the machined rails in place of the blocks above, the cover opened under them, the red dot's riser
                    LR2RailRebuild.Apply(contents, spec.id);

                    StripMissingScriptsRecursive(contents);
                    EditorUtility.SetDirty(primarySmr);
                    EditorUtility.SetDirty(entity);
                    EditorUtility.SetDirty(firearm);
                    PrefabUtility.SaveAsPrefabAsset(contents, spec.prefabPath, out bool saved);
                    if (!saved)
                        throw new InvalidOperationException($"[LR2ScopeBuilder] Failed to save prefab: {spec.prefabPath}");
                    configured++;
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(contents);
                }
            }

            AssetDatabase.SaveAssets();
            return configured;
        }

        private static SkinnedMeshRenderer PickPrimaryBodyRenderer(GameObject root, string weaponId, out SkinnedMeshRenderer secondaryMk18)
        {
            secondaryMk18 = null;
            var all = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (weaponId == "Mk18")
            {
                SkinnedMeshRenderer activeCore = null;
                SkinnedMeshRenderer reloadEmpty = null;
                foreach (var smr in all)
                {
                    if (smr == null || smr.sharedMesh == null) continue;
                    string ap = AssetDatabase.GetAssetPath(smr.sharedMesh);
                    if (smr.sharedMesh.name.Contains("IronSights") || ap.Contains("W_Mk18_ReloadEmpty") || (!smr.gameObject.activeInHierarchy && reloadEmpty == null))
                        reloadEmpty = smr;
                    else
                        activeCore = smr;
                }
                if (activeCore == null && all.Length > 0) activeCore = all[0];
                if (reloadEmpty == activeCore && all.Length > 1) reloadEmpty = all[1];
                secondaryMk18 = reloadEmpty;
                return activeCore;
            }
            return all.OrderByDescending(s => s.sharedMesh != null ? s.sharedMesh.vertexCount : 0).FirstOrDefault();
        }

        private static Mesh FindOriginalFbxMesh(string weaponId, Mesh fallback)
        {
            string fbxPath = weaponId switch
            {
                "AK12" => "Assets/KinemationDemo/Meshes/Weapons/AK12/W_AK12_ReloadEmpty.fbx",
                "AK74N" => "Assets/KinemationDemo/Meshes/Weapons/AK74N/AKS-74N.fbx",
                "FAL" => "Assets/KinemationDemo/Animations/Weapons/FAL/W_FAL_ReloadEmpty.fbx", // the FAL body mesh lives with its animations
                "SVD" => SvdFbxPath,
                _ => null
            };
            if (!string.IsNullOrEmpty(fbxPath))
            {
                var found = AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<Mesh>()
                    .OrderByDescending(m => m.vertexCount).FirstOrDefault();
                if (found != null) return found;
                // The fallback is the renderer's current mesh, which after one build is the sight-less scoped copy:
                // using it silently stored a gun without iron sights as the iron-sight mesh (FAL, 11-24).
                Debug.LogError($"[LR2ScopeBuilder] {weaponId}: source mesh not found at {fbxPath}; iron-sight mesh left unchanged.");
            }
            return fallback;
        }

        private static Mesh SaveMeshCopy(Mesh src, string assetPath)
        {
            Mesh copy = UnityEngine.Object.Instantiate(src);
            copy.name = Path.GetFileNameWithoutExtension(assetPath);
            SaveOrReplaceMeshAsset(copy, assetPath);
            return AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        }

        private static Mesh SaveRemappedMk18IronMesh(Mesh srcMesh, Transform[] srcBones, Transform[] dstBones, string assetPath)
        {
            Mesh copy = UnityEngine.Object.Instantiate(srcMesh);
            copy.name = Path.GetFileNameWithoutExtension(assetPath);

            var dstIdxByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < dstBones.Length; i++)
                if (dstBones[i] != null) dstIdxByName[dstBones[i].name] = i;

            var remap = new int[srcBones.Length];
            for (int i = 0; i < srcBones.Length; i++)
            {
                string bName = srcBones[i] != null ? srcBones[i].name : "";
                remap[i] = dstIdxByName.TryGetValue(bName, out int mapped) ? mapped : 0;
            }

            var weights = copy.boneWeights;
            for (int i = 0; i < weights.Length; i++)
            {
                var bw = weights[i];
                if (bw.boneIndex0 >= 0 && bw.boneIndex0 < remap.Length) bw.boneIndex0 = remap[bw.boneIndex0];
                if (bw.boneIndex1 >= 0 && bw.boneIndex1 < remap.Length) bw.boneIndex1 = remap[bw.boneIndex1];
                if (bw.boneIndex2 >= 0 && bw.boneIndex2 < remap.Length) bw.boneIndex2 = remap[bw.boneIndex2];
                if (bw.boneIndex3 >= 0 && bw.boneIndex3 < remap.Length) bw.boneIndex3 = remap[bw.boneIndex3];
                weights[i] = bw;
            }
            copy.boneWeights = weights;

            var srcBps = srcMesh.bindposes;
            var newBps = new Matrix4x4[dstBones.Length];
            for (int i = 0; i < dstBones.Length; i++) newBps[i] = Matrix4x4.identity;
            for (int i = 0; i < srcBones.Length && i < srcBps.Length; i++)
            {
                int di = remap[i];
                if (di >= 0 && di < newBps.Length) newBps[di] = srcBps[i];
            }
            copy.bindposes = newBps;
            copy.RecalculateBounds();

            SaveOrReplaceMeshAsset(copy, assetPath);
            return AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        }

        /// <summary>
        /// The gun's mesh without its own sights (front and rear, or only one of them). B246: the old sights are taken off the
        /// mesh by <see cref="LR2MeshCut"/>; before, their vertices were pressed flat onto the rail and stayed there as a
        /// flickering sheet (user 12-15: "visual glitch here. fix").
        /// </summary>
        private static Mesh BuildScopedNoIronsMesh(Transform weaponRoot, SkinnedMeshRenderer smr, Mesh srcMesh, WeaponOpticMountSpec spec, string assetPath,
                                                   bool foldFront = true, bool foldRear = true, Vector3? rearBox = null)
        {
            // rearBox (z min, z max, cut height) replaces the spec's rear box for this call
            float rearZMin = rearBox.HasValue ? rearBox.Value.x : spec.rearZMin;
            float rearZMax = rearBox.HasValue ? rearBox.Value.y : spec.rearZMax;
            float rearYCut = rearBox.HasValue ? rearBox.Value.z : spec.rearYCut;
            var boxes = new List<LR2MeshCut.Box>(2);
            if (foldFront && spec.frontZMax > spec.frontZMin)
                boxes.Add(new LR2MeshCut.Box { name = "front", zMin = spec.frontZMin, zMax = spec.frontZMax, yCut = spec.frontYCut, halfX = spec.removeHalfX });
            if (foldRear && rearZMax > rearZMin)
                boxes.Add(new LR2MeshCut.Box { name = "rear", zMin = rearZMin, zMax = rearZMax, yCut = rearYCut, halfX = spec.removeHalfX });
            string report = LR2MeshCut.Cut(srcMesh, SkinToRoot(weaponRoot, smr, srcMesh), boxes, out Mesh cut);
            cut.name = Path.GetFileNameWithoutExtension(assetPath);
            string line = $"[LR2ScopeBuilder] {spec.id} {cut.name}: {report}";
            if (cut.vertexCount < 1000 || cut.subMeshCount != srcMesh.subMeshCount)
                throw new InvalidOperationException($"{line} The result has {cut.vertexCount} vertices; the gun keeps its old mesh.");
            SaveOrReplaceMeshAsset(cut, assetPath);
            if (report.Contains("OPEN CUTS")) Debug.LogWarning(line);
            else Debug.Log(line);
            return AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        }

        /// <summary>For each vertex of the mesh, the matrix from mesh space to the weapon root, in the pose the bones have now.</summary>
        private static Func<int, Matrix4x4> SkinToRoot(Transform weaponRoot, SkinnedMeshRenderer smr, Mesh mesh)
        {
            var bones = smr.bones;
            var bps = mesh.bindposes;
            var weights = mesh.boneWeights;
            var skinMats = new Matrix4x4[bones.Length];
            for (int b = 0; b < bones.Length; b++)
            {
                Transform bt = bones[b] != null ? bones[b] : smr.transform;
                Matrix4x4 bp = b < bps.Length ? bps[b] : Matrix4x4.identity;
                skinMats[b] = weaponRoot.worldToLocalMatrix * bt.localToWorldMatrix * bp;
            }
            return i =>
            {
                if (i >= weights.Length || skinMats.Length == 0) return Matrix4x4.identity;
                var bw = weights[i];
                Matrix4x4 m = ScaleMat(skinMats[bw.boneIndex0], bw.weight0);
                if (bw.weight1 > 0f && bw.boneIndex1 < skinMats.Length) AddMat(ref m, skinMats[bw.boneIndex1], bw.weight1);
                if (bw.weight2 > 0f && bw.boneIndex2 < skinMats.Length) AddMat(ref m, skinMats[bw.boneIndex2], bw.weight2);
                if (bw.weight3 > 0f && bw.boneIndex3 < skinMats.Length) AddMat(ref m, skinMats[bw.boneIndex3], bw.weight3);
                return m;
            };
        }

        internal static void SaveOrReplaceMeshAsset(Mesh mesh, string assetPath)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, assetPath);
                return;
            }
            // The content goes in as text through a new file: the old file's text is replaced, the .meta (and with it every
            // reference) stays. Not EditorUtility.CopySerialized: in Unity 6000.7 it leaves a mesh's data as it was. That went
            // unnoticed while the check behind it compared vertex counts only (12-15: the Mk18's iron-sight mesh came out as
            // torn shards; 12-17: a re-baked gun body with the same number of vertices kept its old tangents).
            string name = existing.name;   // an asset's object carries the name of its file
            int vertices = mesh.vertexCount;
            string temp = AssetDatabase.GenerateUniqueAssetPath(System.IO.Path.ChangeExtension(assetPath, null) + "_rewrite.asset");
            AssetDatabase.CreateAsset(mesh, temp);
            AssetDatabase.SaveAssetIfDirty(mesh);
            string text = System.IO.File.ReadAllText(temp);
            text = System.Text.RegularExpressions.Regex.Replace(text, @"(?m)^  m_Name: .*$", "  m_Name: " + name);
            AssetDatabase.DeleteAsset(temp);
            if (System.IO.File.ReadAllText(assetPath) == text) return;   // nothing changed: the file and its import stay
            System.IO.File.WriteAllText(assetPath, text);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (saved == null || saved.vertexCount != vertices || VertexCountInFile(assetPath) != vertices)
                throw new System.InvalidOperationException($"{assetPath} could not be saved: {(saved != null ? saved.vertexCount : 0)} of {vertices} vertices");
        }

        private static int VertexCountInFile(string assetPath)
        {
            foreach (string line in System.IO.File.ReadLines(assetPath))
            {
                int at = line.IndexOf("m_VertexCount:", System.StringComparison.Ordinal);
                if (at >= 0 && int.TryParse(line.Substring(at + 14).Trim(), out int n)) return n;
            }
            return -1;
        }

        private static Renderer FindOpticWindowRenderer(GameObject scopeRoot, bool isPip)
        {
            foreach (var r in scopeRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || !r.gameObject.activeInHierarchy) continue;
                if (isPip)
                {
                    if (r.name == "Reticle" || r.sharedMaterials.Any(IsPipLens)) return r;
                }
                else
                {
                    if (r.name == "Plane") return r;
                }
            }
            return null;
        }

        private static Bounds MeasureRendererBounds(GameObject root)
        {
            Bounds b = default;
            bool init = false;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || !r.gameObject.activeInHierarchy) continue;
                if (!init) { b = r.bounds; init = true; } else b.Encapsulate(r.bounds);
            }
            return b;
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform c in go.transform)
                if (c != null) SetLayerRecursive(c.gameObject, layer);
        }

        private static int UpgradePipScopeMaterials()
        {
            Shader pipShader = Shader.Find("LR2/PipScope");
            if (pipShader == null)
            {
                Debug.LogWarning("[LR2ScopeBuilder] Shader LR2/PipScope not found yet (first import pending?).");
                return 0;
            }

            var specs = new[]
            {
                (
                    matPath: "Assets/KinemationDemo/Meshes/Attachments/Acog/M_Acog.mat",
                    rtPath: "Assets/KinemationDemo/Meshes/Attachments/Acog/RT_Acog.renderTexture",
                    retPath: "Assets/KinemationDemo/Meshes/Attachments/Acog/T_Reticle_Acog.png",
                    crossPath: "Assets/KinemationDemo/Meshes/Attachments/Acog/T_Crosshair_Acog.png",
                    retColor: new Color(2.8f, 0.16f, 0.10f, 1.0f),
                    retSize: 0.46f,
                    lensRadius: 0.482f,
                    softness: 0.068f,
                    distortion: 0.075f,
                    brightness: 1.15f
                ),
                (
                    matPath: "Assets/KinemationDemo/Meshes/Attachments/1P29/M_1P29.mat",
                    rtPath: "Assets/KinemationDemo/Meshes/Attachments/1P29/RT_1P29.renderTexture",
                    retPath: "Assets/KinemationDemo/Meshes/Attachments/1P29/T_Reticle_1P29.png",
                    crossPath: "",
                    retColor: new Color(0.18f, 0.18f, 0.18f, 0.92f),
                    retSize: 0.86f,
                    lensRadius: 0.484f,
                    softness: 0.065f,
                    distortion: 0.065f,
                    brightness: 1.12f
                ),
                (
                    matPath: "Assets/KinemationDemo/Meshes/Attachments/LongRangeScope/Mesh/M_LongRangeScope.mat",
                    rtPath: "Assets/KinemationDemo/Meshes/Attachments/LongRangeScope/Mesh/RT_LongRangeScope.renderTexture",
                    retPath: "Assets/KinemationDemo/Meshes/Attachments/LongRangeScope/Mesh/T_LongRangeScope_Reticle.png",
                    crossPath: "",
                    retColor: new Color(0.14f, 0.14f, 0.14f, 0.94f),
                    retSize: 0.94f,
                    lensRadius: 0.486f,
                    softness: 0.062f,
                    distortion: 0.085f,
                    brightness: 1.16f
                )
            };

            int upgraded = 0;
            foreach (var sp in specs)
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(sp.matPath);
                if (mat == null) continue;

                string dir = Path.GetDirectoryName(sp.matPath).Replace('\\', '/');
                Texture rt = mat.HasProperty("_UnlitColorMap") ? mat.GetTexture("_UnlitColorMap") : null;
                if (rt == null && mat.HasProperty("_MainTex")) rt = mat.GetTexture("_MainTex");
                if (rt == null) rt = AssetDatabase.LoadAssetAtPath<RenderTexture>(sp.rtPath);
                if (rt == null)
                {
                    foreach (var g in AssetDatabase.FindAssets("t:RenderTexture", new[] { dir }))
                    {
                        var found = AssetDatabase.LoadAssetAtPath<RenderTexture>(AssetDatabase.GUIDToAssetPath(g));
                        if (found != null) { rt = found; break; }
                    }
                }

                Texture cross = ReadSavedTex(mat, "_Crosshair")
                    ?? (string.IsNullOrEmpty(sp.crossPath) ? null : AssetDatabase.LoadAssetAtPath<Texture>(sp.crossPath))
                    ?? AssetDatabase.LoadAssetAtPath<Texture>(sp.retPath);
                if (cross == null)
                {
                    foreach (var g in AssetDatabase.FindAssets("t:Texture2D", new[] { dir }))
                    {
                        string tp = AssetDatabase.GUIDToAssetPath(g);
                        if (tp.IndexOf("Reticle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            tp.IndexOf("Crosshair", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            cross = AssetDatabase.LoadAssetAtPath<Texture2D>(tp);
                            if (cross != null) break;
                        }
                    }
                }

                mat.shader = pipShader;
                if (rt != null) mat.SetTexture("_MainTex", rt);
                if (cross != null) mat.SetTexture("_CrosshairTex", cross);
                mat.SetColor("_CrosshairColor", sp.retColor);
                mat.SetFloat("_CrosshairSize", sp.retSize);
                mat.SetFloat("_LensRadius", sp.lensRadius);
                mat.SetFloat("_EdgeSoftness", sp.softness);
                mat.SetFloat("_Distortion", sp.distortion);
                mat.SetFloat("_Brightness", sp.brightness);
                mat.SetColor("_Tint", new Color(0.95f, 0.98f, 1.0f, 1.0f));
                mat.renderQueue = 2450;
                EditorUtility.SetDirty(mat);
                upgraded++;
            }
            return upgraded;
        }

        private static bool IsPipLens(Material m) =>
            m != null && (m.name == "M_1P29" || m.name == "M_Acog" || m.name == "M_LongRangeScope" || (m.shader != null && m.shader.name == "LR2/PipScope"));

        private static Texture ReadSavedTex(Material mat, string propName)
        {
            var so = new SerializedObject(mat);
            var arr = so.FindProperty("m_SavedProperties.m_TexEnvs");
            if (arr == null || !arr.isArray) return null;
            for (int i = 0; i < arr.arraySize; i++)
            {
                var entry = arr.GetArrayElementAtIndex(i);
                var key = entry.FindPropertyRelative("first")?.stringValue;
                if (key == propName)
                    return entry.FindPropertyRelative("second.m_Texture")?.objectReferenceValue as Texture;
            }
            return null;
        }

        private static int CleanWeaponScopePrefabs()
        {
            int quadsRemoved = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/LR2/Prefabs/Weapons" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var contents = PrefabUtility.LoadPrefabContents(path);
                if (contents == null) continue;
                bool changed = false;

                var toDestroy = new List<GameObject>();
                foreach (var tf in contents.GetComponentsInChildren<Transform>(true))
                {
                    if (tf != null && tf.name == "LR2_Crosshair")
                        toDestroy.Add(tf.gameObject);
                }
                foreach (var q in toDestroy)
                {
                    if (q != null)
                    {
                        UnityEngine.Object.DestroyImmediate(q);
                        quadsRemoved++;
                        changed = true;
                    }
                }

                foreach (var cam in contents.GetComponentsInChildren<Camera>(true))
                {
                    if (cam.targetTexture == null) continue;
                    cam.allowHDR = true;
                    cam.nearClipPlane = Mathf.Min(cam.nearClipPlane, 0.08f);
                    cam.farClipPlane = Mathf.Max(cam.farClipPlane, 420f);
                    var hd = cam.GetComponent<HDAdditionalCameraData>();
                    if (hd != null)
                    {
                        hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                        hd.SMAAQuality = HDAdditionalCameraData.SMAAQualityLevel.Medium;
                        hd.stopNaNs = true;
                        EditorUtility.SetDirty(hd);
                    }
                    EditorUtility.SetDirty(cam);
                    changed = true;
                }

                if (changed)
                {
                    StripMissingScriptsRecursive(contents);
                    PrefabUtility.SaveAsPrefabAsset(contents, path, out bool saved);
                    if (!saved) throw new InvalidOperationException($"[LR2ScopeBuilder] Failed to save prefab: {path}");
                }
                PrefabUtility.UnloadPrefabContents(contents);
            }
            return quadsRemoved;
        }

        private static int AssignGrenadeThrowClipToWeapons()
        {
            AnimationClip tossClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(GrenadeAnimPath);
            if (tossClip == null)
            {
                Debug.LogWarning("[LR2ScopeBuilder] Missing grenade toss clip: " + GrenadeAnimPath);
                return 0;
            }

            var emoteTemplate = AssetDatabase.LoadAssetAtPath<FPSAnimationAsset>(CallEmoteTemplatePath);
            var existing = AssetDatabase.LoadAssetAtPath<FPSAnimationAsset>(OutGrenadeAssetPath);
            var grenadeAsset = existing != null ? existing : ScriptableObject.CreateInstance<FPSAnimationAsset>();

            grenadeAsset.clip = tossClip;
            if (emoteTemplate != null)
            {
                grenadeAsset.rigAsset = emoteTemplate.rigAsset;
                grenadeAsset.mask = emoteTemplate.mask;
                grenadeAsset.overrideMask = emoteTemplate.overrideMask;
            }
            else
            {
                grenadeAsset.mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(
                    "Assets/KinemationDemo/Animations/Locomotion/Generic/UpperBody.mask");
            }

            grenadeAsset.isAdditive = true;
            grenadeAsset.blendTime = new BlendTime(0.08f, 0.14f) { rateScale = 2.05f };
            grenadeAsset.curves = new List<AnimCurve>
            {
                new AnimCurve
                {
                    name = FPSANames.Curve_MaskAttachHand,
                    curve = new AnimationCurve(
                        new Keyframe(0f, 1f),
                        new Keyframe(0.50f, 1f),
                        new Keyframe(0.68f, 0f),
                        new Keyframe(1f, 0f))
                }
            };

            if (existing == null)
            {
                LR2EditorUtil.EnsureFolder(Path.GetDirectoryName(OutGrenadeAssetPath));
                AssetDatabase.CreateAsset(grenadeAsset, OutGrenadeAssetPath);
            }
            else
            {
                EditorUtility.SetDirty(grenadeAsset);
            }

            int updated = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/LR2/Prefabs/Weapons" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var contents = PrefabUtility.LoadPrefabContents(path);
                if (contents == null) continue;
                var gun = contents.GetComponent<LR2Firearm>();
                if (gun != null)
                {
                    StripMissingScriptsRecursive(contents);
                    var so = new SerializedObject(gun);
                    var gp = so.FindProperty("grenadeClip");
                    if (gp != null) gp.objectReferenceValue = grenadeAsset;
                    var rate = so.FindProperty("grenadeThrowRate");
                    if (rate != null) rate.floatValue = 2.05f;
                    var tacEnd = so.FindProperty("tacticalEndAfterMagIn");
                    if (tacEnd != null) tacEnd.floatValue = 0.025f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    // Saving the prefab writes every field into the file, after which a new default in the script no longer
                    // reaches it. The aiming values are tuned in the script, so every gun (the pistol too) takes them from
                    // there on every build.
                    LR2PrefabRefresh.ApplyScriptDefaults(gun, "sightPivot", "sightPivotStrength", "ironSightPivotDistance",
                        "ironSwingKeep", "reflexSwingKeep", "scopeSwingKeep", "adsPivotSwayScale", "adsPivotWalkBobScalar",
                        "adsCameraShakeScale", "adsCameraShakeRollScale");
                    EditorUtility.SetDirty(gun);
                    PrefabUtility.SaveAsPrefabAsset(contents, path, out bool saved);
                    if (!saved) throw new InvalidOperationException($"[LR2ScopeBuilder] Failed to save prefab: {path}");
                    updated++;
                }
                PrefabUtility.UnloadPrefabContents(contents);
            }
            return updated;
        }

        private static float MeasureMk18FrontSightTipY(Transform weaponRoot, SkinnedMeshRenderer smr, Mesh ironMesh, float fallbackY)
        {
            if (smr == null || ironMesh == null) return fallbackY;
            var bones = smr.bones;
            var bps = ironMesh.bindposes;
            var weights = ironMesh.boneWeights;
            var verts = ironMesh.vertices;
            var skinMats = new Matrix4x4[bones.Length];
            for (int b = 0; b < bones.Length; b++)
            {
                Transform bt = bones[b] != null ? bones[b] : smr.transform;
                Matrix4x4 bp = b < bps.Length ? bps[b] : Matrix4x4.identity;
                skinMats[b] = weaponRoot.worldToLocalMatrix * bt.localToWorldMatrix * bp;
            }
            var ys = new List<float>();
            for (int i = 0; i < verts.Length; i++)
            {
                Matrix4x4 m = Matrix4x4.identity;
                if (i < weights.Length && skinMats.Length > 0)
                {
                    var bw = weights[i];
                    m = ScaleMat(skinMats[bw.boneIndex0], bw.weight0);
                    if (bw.weight1 > 0f && bw.boneIndex1 < skinMats.Length) AddMat(ref m, skinMats[bw.boneIndex1], bw.weight1);
                    if (bw.weight2 > 0f && bw.boneIndex2 < skinMats.Length) AddMat(ref m, skinMats[bw.boneIndex2], bw.weight2);
                    if (bw.weight3 > 0f && bw.boneIndex3 < skinMats.Length) AddMat(ref m, skinMats[bw.boneIndex3], bw.weight3);
                }
                Vector3 wp = m.MultiplyPoint3x4(verts[i]);
                if (Mathf.Abs(wp.x) < 0.0055f && wp.z >= 0.265f && wp.z <= 0.340f && wp.y > 0.045f && wp.y < 0.095f)
                    ys.Add(wp.y);
            }
            if (ys.Count == 0) return fallbackY;
            ys.Sort();
            float tip = ys[Mathf.Clamp(Mathf.RoundToInt(ys.Count * 0.96f), 0, ys.Count - 1)];
            float chosen = tip >= 0.056f && tip <= 0.082f ? tip : fallbackY;
            Debug.Log($"[LR2ScopeBuilder] Mk18 measured front sight post tip Y={chosen:0.0000} (samples={ys.Count}, max={ys[ys.Count - 1]:0.0000})");
            return chosen;
        }

        /// <summary>
        /// B246: the rear sight the player looks through with iron sights: one modelled mesh (<see cref="LR2IronSightModel"/>),
        /// its ring centred on the line of sight and its base on <paramref name="seatY"/>.
        /// </summary>
        private static GameObject BuildModelledRearSight(Transform weaponRoot, string id, float seatY, float apertureY, float sightZ, float eyeZ, Material mat)
        {
            var built = LR2IronSightModel.Build(new LR2IronSightModel.Spec { seatY = seatY, apertureY = apertureY, eyeDistance = sightZ - eyeZ },
                                                $"Mesh_{id}_RearSight");
            string path = $"{MeshOutDir}/Mesh_{id}_RearSight.asset";
            float inner = built.innerRadius, rim = built.rimThickness, stem = built.stemHeight;
            int vertexCount = built.mesh.vertexCount;
            SaveOrReplaceMeshAsset(built.mesh, path);
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);

            var root = new GameObject("LR2_IronRearSight");
            root.layer = weaponRoot.gameObject.layer;
            root.transform.SetParent(weaponRoot, false);
            // local, not world: the numbers are in the weapon-root frame (Gemini's review of 929d9d3, finding 1)
            root.transform.localPosition = new Vector3(0f, apertureY, sightZ);
            root.transform.localRotation = Quaternion.identity;
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = root.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Debug.Log($"[LR2ScopeBuilder] {id} rear sight: ring opening {inner * 2000f:0.0} mm, rim {rim * 1000f:0.00} mm, {(sightZ - eyeZ) * 1000f:0} mm from the eye, " +
                      $"sight line {(apertureY - seatY) * 1000f:0.0} mm over its seat (y {seatY:0.0000}), stem {stem * 1000f:0.0} mm, {vertexCount} vertices.");
            return root;
        }

        /// <summary>
        /// B246 check of the view through the iron sights, written to the log on every build: how far under the line of
        /// sight the gun's own mesh comes at each distance from the eye (a part that comes within 2.9 deg is inside the
        /// ring's opening), and every other active renderer that reaches into the view around the line of sight.
        /// </summary>
        private static void LogIronSightView(GameObject weapon, WeaponOpticMountSpec spec, SkinnedMeshRenderer smr, Mesh ironMesh, float eyeY, GameObject rear)
        {
            if (smr == null || ironMesh == null) return;
            float eyeZ = spec.ironAimPos.z;
            var bones = smr.bones;
            var bps = ironMesh.bindposes;
            var weights = ironMesh.boneWeights;
            var verts = ironMesh.vertices;
            var skinMats = new Matrix4x4[bones.Length];
            for (int b = 0; b < bones.Length; b++)
            {
                Transform bt = bones[b] != null ? bones[b] : smr.transform;
                Matrix4x4 bp = b < bps.Length ? bps[b] : Matrix4x4.identity;
                skinMats[b] = weapon.transform.worldToLocalMatrix * bt.localToWorldMatrix * bp;
            }
            const float binSize = 0.02f;
            const int bins = 40;
            var top = new float[bins];
            var topX = new float[bins];
            for (int i = 0; i < bins; i++) top[i] = float.NegativeInfinity;
            for (int i = 0; i < verts.Length; i++)
            {
                Matrix4x4 m = Matrix4x4.identity;
                if (i < weights.Length && skinMats.Length > 0)
                {
                    var bw = weights[i];
                    m = ScaleMat(skinMats[bw.boneIndex0], bw.weight0);
                    if (bw.weight1 > 0f && bw.boneIndex1 < skinMats.Length) AddMat(ref m, skinMats[bw.boneIndex1], bw.weight1);
                    if (bw.weight2 > 0f && bw.boneIndex2 < skinMats.Length) AddMat(ref m, skinMats[bw.boneIndex2], bw.weight2);
                    if (bw.weight3 > 0f && bw.boneIndex3 < skinMats.Length) AddMat(ref m, skinMats[bw.boneIndex3], bw.weight3);
                }
                Vector3 wp = m.MultiplyPoint3x4(verts[i]);
                float d = wp.z - eyeZ;
                if (d < 0.02f || Mathf.Abs(wp.x) > 0.03f) continue;
                int bin = Mathf.FloorToInt(d / binSize);
                if (bin < 0 || bin >= bins) continue;
                if (wp.y > top[bin]) { top[bin] = wp.y; topX[bin] = wp.x; }
            }
            var sb = new System.Text.StringBuilder();
            sb.Append($"[LR2ScopeBuilder] {spec.id} iron-sight view: eye y {eyeY:0.0000} z {eyeZ:0.000}. Gun mesh, highest point per 20 mm from the eye (mm from the eye: deg under the line of sight, x mm):");
            for (int i = 1; i < bins; i++)
            {
                if (float.IsNegativeInfinity(top[i])) continue;
                float dMid = (i + 0.5f) * binSize;
                float deg = Mathf.Atan2(eyeY - top[i], dMid) * Mathf.Rad2Deg;
                sb.Append($" {dMid * 1000f:0}: {deg:0.0} ({topX[i] * 1000f:0})");
            }
            Debug.Log(sb.ToString());

            foreach (var r in weapon.GetComponentsInChildren<Renderer>(false))
            {
                if (r == null || r == smr || !r.enabled) continue;
                if (rear != null && r.transform.IsChildOf(rear.transform)) continue;
                if (r.GetComponentInParent<ScopeAttachment>() != null) continue; // optics are hidden with iron sights
                Bounds b = r.bounds;
                float d = b.center.z - eyeZ;
                if (d < 0.02f || b.max.y < eyeY - 0.03f || b.min.y > eyeY + 0.02f || Mathf.Abs(b.center.x) - b.extents.x > 0.02f) continue;
                Debug.Log($"[LR2ScopeBuilder] {spec.id} iron-sight view: renderer '{r.name}' (parent '{(r.transform.parent != null ? r.transform.parent.name : "-")}') is near the line of sight: " +
                          $"{(b.min.z - eyeZ) * 1000f:0} to {(b.max.z - eyeZ) * 1000f:0} mm from the eye, top {(eyeY - b.max.y) * 1000f:0.0} mm under the line, x {b.min.x * 1000f:0} to {b.max.x * 1000f:0} mm, " +
                          $"material '{(r.sharedMaterial != null ? r.sharedMaterial.name : "-")}'.");
            }
        }

        /// <summary>
        /// Plain dark gunmetal for the modelled rear sight. The guns' own materials are texture atlases, and the sight's UVs
        /// are not laid out on them (the first build showed a camouflage pattern on the Mk18's stem).
        /// </summary>
        private static Material IronSightMaterial()
        {
            Shader lit = Shader.Find("HDRP/Lit");
            if (lit == null) return null;
            const string dir = "Assets/LR2/Materials/Weapons";
            LR2EditorUtil.EnsureFolder(dir);
            string path = $"{dir}/M_IronSight.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(lit) { name = "M_IronSight" };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = lit;
            // dark grey with little metal in it: at metallic 0.8 the part had almost no diffuse light and drew as a black shape
            mat.SetColor("_BaseColor", new Color(0.085f, 0.090f, 0.098f, 1f));
            mat.SetFloat("_Metallic", 0.35f);
            mat.SetFloat("_Smoothness", 0.38f);
            HDMaterial.ValidateMaterial(mat);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>
        /// B234 (user 12-15: "can some mild optical glass effect be added? ... the mild yellowish tint", then "it should
        /// perfectly cover the entire opening. not a boxy bg"): the glass of a reflex sight. The mark's own quad is a small
        /// square in the middle of the opening, so a tint drawn on it showed as a square. Here the sight's housing is cut
        /// with the plane of that quad; seen from the middle of the window, the nearest cut in each of 180 directions is the
        /// inner wall of the opening. A pane with that outline (0.5 mm into the wall) is saved as a mesh and drawn with
        /// LR2/SightGlass. When the opening cannot be found, no glass is built: a missing tint is better than a wrong shape.
        /// </summary>
        private static void BuildSightGlass(GameObject sight, Renderer window, string weaponId, string key)
        {
            const string childName = "LR2_SightGlass";
            foreach (var t in sight.GetComponentsInChildren<Transform>(true))
                if (t != null && t.name == childName) UnityEngine.Object.DestroyImmediate(t.gameObject);

            Shader shader = Shader.Find("LR2/SightGlass");
            var wmf = window.GetComponent<MeshFilter>();
            Mesh quad = wmf != null ? wmf.sharedMesh : null;
            if (shader == null || quad == null || quad.vertexCount < 3)
            {
                Debug.LogError($"[LR2ScopeBuilder] {weaponId} {key}: no sight glass (shader LR2/SightGlass {(shader != null ? "found" : "missing")}, window mesh {(quad != null ? "found" : "missing")}).");
                return;
            }

            // The plane of the mark's quad, in the space the prefab is edited in.
            var qv = quad.vertices;
            var qt = quad.triangles;
            Vector3 centre = window.transform.TransformPoint(quad.bounds.center);
            Vector3 normal = window.transform.TransformDirection(Vector3.Cross(qv[qt[1]] - qv[qt[0]], qv[qt[2]] - qv[qt[0]])).normalized;
            if (normal.sqrMagnitude < 0.5f) normal = Vector3.forward;
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, normal);
            if (up.sqrMagnitude < 1e-4f) up = Vector3.ProjectOnPlane(Vector3.forward, normal);
            up.Normalize();
            Vector3 right = Vector3.Cross(up, normal).normalized;

            // Every other mesh of the sight, in that space.
            var meshPoints = new List<Vector3[]>();
            var meshTris = new List<int[]>();
            foreach (var mf in sight.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf == null || mf.sharedMesh == null || mf.gameObject == window.gameObject || !mf.gameObject.activeInHierarchy) continue;
                var r = mf.GetComponent<Renderer>();
                if (r == null || !r.enabled) continue;
                var v = mf.sharedMesh.vertices;
                var l2w = mf.transform.localToWorldMatrix;
                for (int i = 0; i < v.Length; i++) v[i] = l2w.MultiplyPoint3x4(v[i]);
                meshPoints.Add(v);
                meshTris.Add(mf.sharedMesh.triangles);
            }

            // The quad can sit a little in front of or behind the walls of the opening: the cut is tried at the quad first and
            // then up to 10 mm to either side, and the first depth where the walls close around the middle is used.
            const int rays = 180;
            float[] radius = null;
            float usedOffset = 0f;
            int hits = 0;
            foreach (float offset in new[] { 0f, 0.002f, -0.002f, 0.004f, -0.004f, 0.006f, -0.006f, 0.008f, -0.008f, 0.010f, -0.010f })
            {
                Vector3 origin = centre + normal * offset;
                var segA = new List<Vector2>();
                var segB = new List<Vector2>();
                for (int m = 0; m < meshPoints.Count; m++)
                {
                    var v = meshPoints[m];
                    var tris = meshTris[m];
                    for (int i = 0; i + 2 < tris.Length; i += 3)
                    {
                        int found = 0;
                        Vector2 p0 = default, p1 = default;
                        for (int e = 0; e < 3 && found < 2; e++)
                        {
                            Vector3 a = v[tris[i + e]], b = v[tris[i + (e + 1) % 3]];
                            float da = Vector3.Dot(a - origin, normal), db = Vector3.Dot(b - origin, normal);
                            if ((da < 0f) == (db < 0f)) continue;
                            Vector3 p = Vector3.Lerp(a, b, da / (da - db)) - origin;
                            var p2 = new Vector2(Vector3.Dot(p, right), Vector3.Dot(p, up));
                            if (found == 0) p0 = p2; else p1 = p2;
                            found++;
                        }
                        if (found == 2) { segA.Add(p0); segB.Add(p1); }
                    }
                }

                var rad = new float[rays];
                int ok = 0;
                for (int k = 0; k < rays; k++)
                {
                    float ang = k * Mathf.PI * 2f / rays;
                    var d = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                    float best = float.MaxValue;
                    for (int sIdx = 0; sIdx < segA.Count; sIdx++)
                    {
                        Vector2 a = segA[sIdx], e = segB[sIdx] - a;
                        float den = d.x * e.y - d.y * e.x;
                        if (Mathf.Abs(den) < 1e-10f) continue;
                        float along = (a.x * e.y - a.y * e.x) / den;      // metres from the middle along the ray
                        float onSeg = (a.x * d.y - a.y * d.x) / den;      // 0..1 along the cut
                        if (along > 0.0015f && onSeg >= -0.002f && onSeg <= 1.002f && along < best) best = along;
                    }
                    rad[k] = best;
                    if (best < 0.06f) ok++;
                }
                if (ok > hits) { hits = ok; radius = rad; usedOffset = offset; }
                if (ok >= rays * 0.95f) break;
            }

            if (radius == null || hits < rays * 0.85f)
            {
                Debug.LogWarning($"[LR2ScopeBuilder] {weaponId} {key}: the opening of the sight was not found ({hits} of {rays} directions end on a wall); no glass built.");
                return;
            }
            // A direction that slips through a gap in the wall takes the value of its neighbours.
            for (int pass = 0; pass < 2; pass++)
                for (int k = 0; k < rays; k++)
                {
                    float prev = radius[(k + rays - 1) % rays], next = radius[(k + 1) % rays];
                    bool gap = radius[k] >= 0.06f || (prev < 0.06f && next < 0.06f && radius[k] > 1.6f * Mathf.Max(prev, next));
                    if (gap) radius[k] = prev < 0.06f && next < 0.06f ? 0.5f * (prev + next) : Mathf.Min(prev, next);
                }
            for (int k = 0; k < rays; k++)
                if (radius[k] >= 0.06f)
                {
                    Debug.LogWarning($"[LR2ScopeBuilder] {weaponId} {key}: the opening of the sight has a gap that could not be closed; no glass built.");
                    return;
                }

            const float intoWall = 0.0005f;
            var verts = new Vector3[rays + 1];
            var norms = new Vector3[rays + 1];
            var uv = new Vector2[rays + 1];
            var uv2 = new Vector2[rays + 1];
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            for (int k = 0; k < rays; k++)
            {
                float ang = k * Mathf.PI * 2f / rays;
                var p = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * (radius[k] + intoWall);
                verts[k + 1] = new Vector3(p.x, p.y, 0f);
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
            Vector2 size = max - min;
            for (int k = 0; k <= rays; k++)
            {
                norms[k] = Vector3.forward;
                uv[k] = new Vector2((verts[k].x - min.x) / Mathf.Max(size.x, 1e-5f), (verts[k].y - min.y) / Mathf.Max(size.y, 1e-5f));
                uv2[k] = new Vector2(k == 0 ? 1f : 0f, 0f); // 1 in the middle, 0 at the rim: the shader darkens the rim with it
            }
            var tri = new int[rays * 3];
            for (int k = 0; k < rays; k++)
            {
                tri[k * 3] = 0;
                tri[k * 3 + 1] = 1 + (k + 1) % rays;
                tri[k * 3 + 2] = 1 + k;
            }
            var pane = new Mesh { name = $"Mesh_{weaponId}_{key}_Glass" };
            pane.vertices = verts;
            pane.normals = norms;
            pane.uv = uv;
            pane.uv2 = uv2;
            pane.triangles = tri;
            pane.RecalculateBounds();
            LR2EditorUtil.EnsureFolder(MeshOutDir);
            string meshPath = $"{MeshOutDir}/Mesh_{weaponId}_{key}_Glass.asset";
            SaveOrReplaceMeshAsset(pane, meshPath);
            Mesh saved = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);

            const string dir = "Assets/LR2/Materials/Weapons";
            LR2EditorUtil.EnsureFolder(dir);
            string matPath = $"{dir}/M_SightGlass_{key}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(shader) { name = $"M_SightGlass_{key}" };
                AssetDatabase.CreateAsset(mat, matPath);
            }
            mat.shader = shader;
            // hud26 (user 12-18: "the visibilty got poor because of the yello tint ... anti reflective coating bluish tint"): a faint
            // cool filter, as coated glass: 96.5, 98 and 100 percent of red, green and blue (was 98.5, 97, 90, a warm tint that
            // read as yellow). A little darker at the rim, and a faint blue sheen at a slant. LR2SightMirror sets both per sight at
            // run time and halves the filter with the eye behind the sight.
            mat.SetColor("_Tint", new Color(0.99f, 0.975f, 0.92f, 1f));   // hud30: "clear yellow/warm filter, glare only when not ads."
            mat.SetColor("_Sheen", new Color(0.020f, 0.030f, 0.055f, 1f));
            mat.SetFloat("_EdgeDark", 0.12f);
            mat.SetFloat("_EdgeWidth", 0.16f);
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 18; // before the mark (+20), after smoke
            EditorUtility.SetDirty(mat);

            var go = new GameObject(childName) { layer = window.gameObject.layer };
            go.transform.SetParent(window.transform.parent, false);
            // local x = right, y = up, z = the window normal; metres whatever the scale of the sight
            go.transform.SetPositionAndRotation(centre + normal * usedOffset, Quaternion.LookRotation(normal, up));
            Vector3 ps = go.transform.parent != null ? go.transform.parent.lossyScale : Vector3.one;
            go.transform.localScale = new Vector3(1f / Mathf.Max(1e-4f, Mathf.Abs(ps.x)), 1f / Mathf.Max(1e-4f, Mathf.Abs(ps.y)), 1f / Mathf.Max(1e-4f, Mathf.Abs(ps.z)));
            go.AddComponent<MeshFilter>().sharedMesh = saved;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.renderingLayerMask = window.renderingLayerMask;
            float rMin = float.MaxValue, rMax = 0f;
            foreach (float r in radius) { rMin = Mathf.Min(rMin, r); rMax = Mathf.Max(rMax, r); }
            Debug.Log($"[LR2ScopeBuilder] {weaponId} {key} glass: opening {size.x * 1000f:0.0} x {size.y * 1000f:0.0} mm, wall {rMin * 1000f:0.0} to {rMax * 1000f:0.0} mm from the middle, " +
                      $"{hits} of {rays} directions end on a wall, cut {usedOffset * 1000f:0} mm from the mark's quad, quad {window.bounds.size.x * 1000f:0.0} x {window.bounds.size.y * 1000f:0.0} mm.");
        }

        /// <summary>
        /// B234 (user 12-15: "make the red dot of the rds tiny and sharp"): the window quad of a reflex sight gets the
        /// LR2/ReflexDot material, which draws the mark by formula. The material is an asset so the shader is in player builds.
        /// </summary>
        private static void ApplyReflexMark(Renderer window, string key)
        {
            Shader shader = Shader.Find("LR2/ReflexDot");
            if (shader == null)
            {
                Debug.LogError("[LR2ScopeBuilder] Shader LR2/ReflexDot not found; reflex sights keep the old reticle texture.");
                return;
            }
            const string dir = "Assets/LR2/Materials/Weapons";
            LR2EditorUtil.EnsureFolder(dir);
            string path = $"{dir}/M_ReflexMark_{key}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = $"M_ReflexMark_{key}" };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            bool holo = key == "HoloSight";
            // Shares of the screen height: the red dot is 4.5 px across at 1080p (6 px at 1440p).
            // The holographic mark follows a real holographic sight (user 12-15 ~15:09: "the previous was better. it was
            // thinner. should be thinner. look at some real life sights and replicate that"): a ring 68 minutes of angle
            // across (about 35 px at 1080p in the sight; it keeps its real angle at every field of view), a 1.3 px line, four
            // short ticks on the ring, and a centre dot. A real dot is 1 minute of angle, half a pixel here, so it is drawn
            // 2.8 px across to stay visible. History: version 1 (3 px dot, 1.3 px line, no glow) was hard to see (user ~14:08);
            // version 2 (4.3 px dot, 3 px line, wide glow) was too thick. Now thin lines, made visible by a bright core and a
            // narrow halo. Both marks hide 88 to 90 percent of what is behind them, not all of it.
            // Version 4 (user 12-15 ~18:39: "too faint.... and make it a bit bigger. just a tiny amount"): the ring is 74 minutes
            // across (9 percent more), the line 1.7 px, the dot 3.7 px, the halo stronger, the grain lighter, and the shader
            // keeps the mark from washing out while the player moves.
            // Near 1.5 so the tone curve keeps the mark red: at 1.7 the centre came out orange (252, 69, 40 in 8 bit).
            mat.SetColor("_Color", holo ? new Color(1.6f, 0.012f, 0.012f, 1f) : new Color(1.35f, 0.025f, 0.012f, 1f));
            mat.SetFloat("_DotRadius", holo ? 0.0017f : 0.0021f);
            mat.SetFloat("_MinRadiusPx", holo ? 1.5f : 1.5f);
            mat.SetFloat("_RingRadius", holo ? 0.0175f : 0f);      // used only if _RingMoa is 0
            mat.SetFloat("_RingMoa", holo ? 74f : 0f);
            mat.SetFloat("_TickLength", holo ? 0.16f : 0f);
            mat.SetFloat("_RingWidth", holo ? 0.0016f : 0.0012f);
            mat.SetFloat("_Glow", holo ? 0.38f : 0f);
            mat.SetFloat("_GlowWidth", holo ? 0.0014f : 0.003f);
            mat.SetFloat("_Opacity", holo ? 0.92f : 0.9f);
            // Grain and an uneven edge (user 12-15: "the red stuff is too perfect, doesn't have that realistic grain or
            // roughness"). The holographic mark is laser light: a coarser grain that slides a little when the eye moves
            // off the sight axis. The red dot is an LED: a finer, fixed grain and a slightly uneven rim.
            mat.SetFloat("_Grain", holo ? 0.3f : 0.4f);
            mat.SetFloat("_GrainSize", holo ? 1.6f : 1.5f);
            mat.SetFloat("_GrainShimmer", holo ? 260f : 0f);
            mat.SetFloat("_EdgeRough", holo ? 0.3f : 0.5f);       // a thin line: more would break the ring up
            mat.SetVector("_AxisFade", new Vector4(8f, 14f, 0f, 0f));

            // Where the centre of the window is on this mesh: in object space, and in UV (the first triangle's UV mapping,
            // extended to the centre; a quad's mapping is the same over the whole mesh).
            Vector3 centre = Vector3.zero, normal = Vector3.forward;
            Vector2 centreUv = new Vector2(0.5f, 0.5f);
            var mf = window.GetComponent<MeshFilter>();
            Mesh mesh = mf != null ? mf.sharedMesh : null;
            if (mesh != null && mesh.vertexCount >= 3)
            {
                centre = mesh.bounds.center;
                var v = mesh.vertices;
                var uv = mesh.uv;
                var tris = mesh.triangles;
                if (tris.Length >= 3 && uv.Length == v.Length)
                {
                    Vector3 p0 = v[tris[0]], e1 = v[tris[1]] - p0, e2 = v[tris[2]] - p0;
                    Vector3 n = Vector3.Cross(e1, e2);
                    if (n.sqrMagnitude > 1e-14f)
                    {
                        normal = n.normalized;
                        Vector3 d = centre - p0;
                        float d11 = Vector3.Dot(e1, e1), d12 = Vector3.Dot(e1, e2), d22 = Vector3.Dot(e2, e2);
                        float dp1 = Vector3.Dot(d, e1), dp2 = Vector3.Dot(d, e2);
                        float det = d11 * d22 - d12 * d12;
                        if (Mathf.Abs(det) > 1e-20f)
                        {
                            float b1 = (d22 * dp1 - d12 * dp2) / det;
                            float b2 = (d11 * dp2 - d12 * dp1) / det;
                            centreUv = uv[tris[0]] + b1 * (uv[tris[1]] - uv[tris[0]]) + b2 * (uv[tris[2]] - uv[tris[0]]);
                        }
                    }
                }
            }
            mat.SetVector("_CenterOS", new Vector4(centre.x, centre.y, centre.z, 0f));
            mat.SetVector("_NormalOS", new Vector4(normal.x, normal.y, normal.z, 0f));
            mat.SetVector("_CenterUV", new Vector4(centreUv.x, centreUv.y, 0f, 0f));
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 20;
            EditorUtility.SetDirty(mat);
            window.sharedMaterial = mat;
            Debug.Log($"[LR2ScopeBuilder] {key} mark: window centre uv ({centreUv.x:0.000}, {centreUv.y:0.000}), object ({centre.x:0.0000}, {centre.y:0.0000}, {centre.z:0.0000}), " +
                      $"normal ({normal.x:0.00}, {normal.y:0.00}, {normal.z:0.00}), {(mesh != null ? mesh.vertexCount : 0)} vertices.");
        }

        private static Matrix4x4 ScaleMat(in Matrix4x4 m, float s)
        {
            Matrix4x4 r = default;
            for (int i = 0; i < 16; i++) r[i] = m[i] * s;
            return r;
        }

        private static void AddMat(ref Matrix4x4 dst, in Matrix4x4 m, float s)
        {
            for (int i = 0; i < 16; i++) dst[i] += m[i] * s;
        }
    }
}
