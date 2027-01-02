using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Demo.Scripts.Runtime.AttachmentSystem;
using KINEMATION.FPSAnimationFramework.Runtime.Camera;
using KINEMATION.FPSAnimationFramework.Runtime.Core;
using KINEMATION.FPSAnimationFramework.Runtime.Layers.AttachHandLayer;
using KINEMATION.FPSAnimationFramework.Runtime.Layers.CollisionLayer;
using KINEMATION.FPSAnimationFramework.Runtime.Layers.PoseSamplerLayer;
using KINEMATION.FPSAnimationFramework.Runtime.Layers.SwayLayer;
using KINEMATION.FPSAnimationFramework.Runtime.Layers.TurnLayer;
using KINEMATION.FPSAnimationFramework.Runtime.Layers.ViewLayer;
using KINEMATION.FPSAnimationFramework.Runtime.Playables;
using KINEMATION.Shared.KAnimationCore.Runtime.Core;
using KINEMATION.Shared.KAnimationCore.Runtime.Rig;
using LR2.AI;
using LR2.Audio;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using LR2.Game;
using LR2.UI;
using LR2.Weapons;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using static LR2.EditorTools.LR2EditorUtil;

namespace LR2.EditorTools
{
    /// <summary>Builds all LR2 content assets: materials, FX, audio, weapons, soldiers, data presets, gameplay prefabs.</summary>
    public static partial class LR2ContentBuilder
    {
        private const string DataDir = "Assets/LR2/Data";
        private const string PrefabDir = "Assets/LR2/Prefabs";
        private const string FxDir = "Assets/LR2/FX";
        private const string ResDir = "Assets/LR2/Resources/LR2";
        private const string DemoDir = "Assets/KinemationDemo";
        private const string SwatPrefab = DemoDir + "/Tutorials/Swat.prefab";
        private const string SwatAk12 = DemoDir + "/Tutorials/Tutorial #1 - Basic Setup/Swat_FPSAnimator/AK12.prefab";
        // Kinemation's humanoid FPS rig drives every animation (grip, ADS, reload, equip); the SWAT body is a retargeted visual.
        private const string DriverPrefab = DemoDir + "/Prefabs/Humanoid/FPSHumanoidPlayer.prefab";
        private const string SwatModel = DemoDir + "/Meshes/Character/MixamoSwat/Swat.fbx";
        private static readonly bool UseKinemationDriver = true;
        private const string FullAk12 = DemoDir + "/Prefabs/AK12/AK12_Scriptable.prefab";
        private const string HumanoidPrefab = DemoDir + "/Prefabs/Humanoid/FPSHumanoidPlayer.prefab";
        private const string HumanoidAk12 = DemoDir + "/Prefabs/Humanoid/AK12_Scriptable_Humanoid.prefab";
        private const string HumanoidReloadClip = DemoDir + "/Animations/Weapons/AK12/C_AK12_ReloadEmpty.anim";
        private const string SwatRigPath = DemoDir + "/Tutorials/Tutorial #1 - Basic Setup/Swat_FPSAnimator/Rig_Swat.asset";
        private const string SwatProfilePath = DemoDir + "/Tutorials/Tutorial #1 - Basic Setup/Swat_FPSAnimator/AnimatorProfile_Rig_Swat.asset";
        private const string SwatMaskPath = DemoDir + "/Tutorials/Tutorial #1 - Basic Setup/Swat_FPSAnimator/Swat_UpperBody.mask";
        private const string WeaponAnimControllerPath = DemoDir + "/Meshes/Weapons/AK12/AK12_Animator.overrideController";
        private const string DemoReloadAssetPath = DemoDir + "/Animations/Weapons/AK12/AA_AK12_Reload_Empty.asset";

        // B235 SVD: model and clip. Its trigger lies at z -0.070 and the AK-74N's, whose grip pose it borrows, at -0.110 (both
        // measured on the models), so the body sits 4 cm further back.
        private const string SvdFbxPath = "Assets/Demo/Items/SVD/SVD.fbx";
        private const string SvdReloadClipPath = "Assets/Demo/Items/SVD/W_SVD_ReloadEmpty.anim";
        private const string SvdWeaponControllerOut = DataDir + "/Weapons/SVD_WeaponAnimator.overrideController";
        private const string BaseWeaponControllerPath = DemoDir + "/Animations/Weapons/GunPartsGeneral/WeaponAnimator.controller";
        private const string BaseWeaponReloadClipPath = DemoDir + "/Animations/Weapons/GunPartsGeneral/W_Reload.anim";
        private const float SvdModelYawDeg = 180f;
        private static readonly Vector3 SvdBodyOffset = new Vector3(0f, 0f, -0.040f);
        private static readonly Vector3 SvdRightGripOffset = new Vector3(0.002f, -0.014f, -0.030f);
        private static readonly Vector3 SvdLeftGripOffset = new Vector3(0f, -0.036f, 0f);
        private static readonly Vector3 SvdHoldOffset = new Vector3(0.018f, 0.052f, -0.02f);

        // =====================================================================================================
        // 1. Kinemation demo materials: URP / Built-in -> HDRP Lit
        // =====================================================================================================
        public static void ConvertDemoMaterials()
        {
            var lit = HdrpLitShader;
            int converted = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { DemoDir }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null || mat.shader == null) continue;
                string sn = mat.shader.name;
                bool needs = sn.StartsWith("Universal Render Pipeline") || sn == "Hidden/InternalErrorShader" || sn == "Standard" ||
                             sn == "Standard (Specular setup)" || sn.StartsWith("Shader Graphs/") && !sn.Contains("HDRP");
                if (!needs || sn.StartsWith("HDRP/")) continue;
                if (IsSightMaterial(mat)) continue; // B136: reticles and scope lenses get HDRP Unlit (ConvertDemoSightMaterials)

                var tex = new Dictionary<string, Texture>();
                var floats = new Dictionary<string, float>();
                var colors = new Dictionary<string, Color>();
                var so = new SerializedObject(mat);
                ReadSaved(so.FindProperty("m_SavedProperties.m_TexEnvs"), (n, p) => tex[n] = p.FindPropertyRelative("m_Texture").objectReferenceValue as Texture);
                ReadSaved(so.FindProperty("m_SavedProperties.m_Floats"), (n, p) => floats[n] = p.floatValue);
                ReadSaved(so.FindProperty("m_SavedProperties.m_Colors"), (n, p) => colors[n] = p.colorValue);
                bool emissionKeyword = mat.shaderKeywords.Contains("_EMISSION");

                mat.shader = lit;
                Texture baseMap = Get(tex, "_BaseMap") ?? Get(tex, "_MainTex");
                Color baseColor = colors.TryGetValue("_BaseColor", out var bc) ? bc : colors.TryGetValue("_Color", out var cc) ? cc : Color.white;
                mat.SetTexture("_BaseColorMap", baseMap);
                mat.SetColor("_BaseColor", baseColor);
                var normal = Get(tex, "_BumpMap");
                if (normal != null)
                {
                    mat.SetTexture("_NormalMap", normal);
                    mat.SetFloat("_NormalScale", floats.TryGetValue("_BumpScale", out var bs) ? bs : 1f);
                }

                bool specularWorkflow = floats.TryGetValue("_WorkflowMode", out var wm) && wm < 0.5f || sn.Contains("Specular");
                float smooth = floats.TryGetValue("_Smoothness", out var sm) ? sm : floats.TryGetValue("_Glossiness", out var gl) ? gl : 0.45f;
                float metal = specularWorkflow ? 0f : floats.TryGetValue("_Metallic", out var me) ? me : 0f;
                var metalGloss = specularWorkflow ? null : Get(tex, "_MetallicGlossMap");
                if (metalGloss != null)
                {
                    mat.SetTexture("_MaskMap", metalGloss);
                    mat.SetFloat("_MetallicRemapMin", 0f);
                    mat.SetFloat("_MetallicRemapMax", 1f);
                    mat.SetFloat("_AORemapMin", 1f);
                    mat.SetFloat("_AORemapMax", 1f);
                    mat.SetFloat("_SmoothnessRemapMin", 0f);
                    mat.SetFloat("_SmoothnessRemapMax", Mathf.Clamp01(smooth));
                }
                else
                {
                    mat.SetFloat("_Metallic", metal);
                    mat.SetFloat("_Smoothness", specularWorkflow ? Mathf.Min(smooth, 0.38f) : smooth);
                }

                var emissionMap = Get(tex, "_EmissionMap");
                Color emission = colors.TryGetValue("_EmissionColor", out var ec) ? ec : Color.black;
                if (emissionKeyword && (emissionMap != null || emission.maxColorComponent > 0.01f))
                {
                    if (emissionMap != null) mat.SetTexture("_EmissiveColorMap", emissionMap);
                    HDMaterial.SetUseEmissiveIntensity(mat, true);
                    HDMaterial.SetEmissiveColor(mat, emission);
                    HDMaterial.SetEmissiveIntensity(mat, 400f, EmissiveIntensityUnit.Nits);
                }

                if (floats.TryGetValue("_Surface", out var surf) && surf > 0.5f) HDMaterial.SetSurfaceType(mat, true);
                if (floats.TryGetValue("_AlphaClip", out var ac) && ac > 0.5f)
                {
                    HDMaterial.SetAlphaClipping(mat, true);
                    HDMaterial.SetAlphaCutoff(mat, floats.TryGetValue("_Cutoff", out var cut) ? cut : 0.5f);
                }
                if (floats.TryGetValue("_Cull", out var cull) && cull < 0.5f) mat.SetFloat("_DoubleSidedEnable", 1f);

                HDMaterial.ValidateMaterial(mat);
                EditorUtility.SetDirty(mat);
                converted++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[LR2] Converted {converted} Kinemation demo materials to HDRP/Lit.");
            ConvertDemoSightMaterials();
        }

        private static Texture Get(Dictionary<string, Texture> d, string k) => d.TryGetValue(k, out var t) ? t : null;

        private static void ReadSaved(SerializedProperty array, System.Action<string, SerializedProperty> onEntry)
        {
            if (array == null || !array.isArray) return;
            for (int i = 0; i < array.arraySize; i++)
            {
                var e = array.GetArrayElementAtIndex(i);
                var first = e.FindPropertyRelative("first");
                var second = e.FindPropertyRelative("second");
                if (first != null && second != null) onEntry(first.stringValue, second);
            }
        }

        // =====================================================================================================
        // 2. FX: textures, materials, particle prefabs, surface library
        // =====================================================================================================
        public static void BuildFx()
        {
            string texDir = FxDir + "/Textures", matDir = FxDir + "/Materials", pfDir = PrefabDir + "/FX";
            var softDot = SaveTexture(MakeSoftDot(64), texDir + "/T_SoftDot.png");
            var puff = SaveTexture(MakePuff(128, 7), texDir + "/T_SmokePuff.png");
            var tracerTex = SaveTexture(MakeTracer(128, 16), texDir + "/T_Tracer.png");
            var hole = SaveTexture(MakeBulletHole(128, 3), texDir + "/T_BulletHole.png");
            var blood = SaveTexture(MakeBloodSplat(256, 11), texDir + "/T_BloodSplat.png");
            var chevron = SaveTexture(MakeChevron(64), texDir + "/T_FriendlyMarker.png");
            var flashTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/UnityTechnologies/ParticlePack/EffectExamples/Weapon Effects/Textures/MuzzleFlashFront.tif") ?? softDot;
            var sparkTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/UnityTechnologies/ParticlePack/EffectExamples/Misc Effects/Textures/SparkParticle.tif") ?? softDot;

            var mFlash = SaveMaterial(NewParticle(flashTex, new Color(1f, 0.78f, 0.5f), 2.4f, true), matDir + "/M_FX_MuzzleFlash.mat");
            var mSpark = SaveMaterial(NewParticle(sparkTex, new Color(1f, 0.72f, 0.38f), 3.2f, true), matDir + "/M_FX_Spark.mat");
            var mGlow = SaveMaterial(NewParticle(softDot, new Color(1f, 0.6f, 0.25f), 5f, true), matDir + "/M_FX_Glow.mat");
            var mDust = SaveMaterial(NewParticle(puff, new Color(0.62f, 0.6f, 0.57f, 0.55f), 1f, false), matDir + "/M_FX_Dust.mat");
            var mSmoke = SaveMaterial(NewParticle(puff, new Color(0.3f, 0.3f, 0.3f, 0.6f), 1f, false), matDir + "/M_FX_Smoke.mat");
            var mBlood = SaveMaterial(NewParticle(puff, new Color(0.75f, 0.03f, 0.03f, 0.94f), 1f, false), matDir + "/M_FX_Blood.mat");
            var mBloodDrop = SaveMaterial(NewParticle(softDot, new Color(0.45f, 0.01f, 0.01f, 1f), 1f, false), matDir + "/M_FX_BloodDrop.mat");
            var mTracer = SaveMaterial(NewParticle(tracerTex, Color.white, 180f, true), matDir + "/M_FX_Tracer.mat");
            mTracer.renderQueue = 3100;
            // Codex R23: Ensure T_Tracer.png stays CPU-readable so QA verifies real head-bright UV alpha pixels.
            if (AssetImporter.GetAtPath(texDir + "/T_Tracer.png") is TextureImporter tracerImp && !tracerImp.isReadable)
            {
                tracerImp.isReadable = true;
                tracerImp.SaveAndReimport();
            }
            var mMarker = SaveMaterial(NewParticle(chevron, TeamUtil.FriendlyColor, 2.5f, false), matDir + "/M_FriendlyMarker.mat");
            var mBrass = SaveMaterial(NewLit(new Color(0.78f, 0.58f, 0.25f), 0.82f, 1f), matDir + "/M_Brass.mat");
            var dHole = SaveMaterial(NewDecal(hole, Color.white), matDir + "/M_Decal_BulletHole.mat");
            var dHoleMetal = SaveMaterial(NewDecal(hole, new Color(0.55f, 0.55f, 0.6f)), matDir + "/M_Decal_BulletHole_Metal.mat");
            var dBlood = SaveMaterial(NewDecal(blood, new Color(0.6f, 0.05f, 0.04f)), matDir + "/M_Decal_Blood.mat");
            BuildRuntimeFxLibrary(sparkTex, softDot, puff);

            // Impacts per surface
            GameObject Impact(string name, Color dust, float dustSize, bool sparks, Color chunks, float chunkGravity)
            {
                var root = new GameObject(name);
                AddPS(root, "Dust", mDust, 0.5f, 1.2f, 0.4f, 1.8f, dustSize * 0.5f, dustSize, 6, dust, dust * 0.85f, -0.02f, 35f, false, 2.4f);
                AddPS(root, "Chunks", mDust, 0.3f, 0.7f, 2f, 5f, 0.02f, 0.05f, 9, chunks, chunks, chunkGravity, 30f, true, 0.6f);
                if (sparks) AddPS(root, "Sparks", mSpark, 0.08f, 0.28f, 4f, 11f, 0.015f, 0.04f, 14, Color.white, new Color(1f, 0.8f, 0.5f), 0.6f, 40f, true, 0.5f);
                return SavePrefab(root, pfDir + "/" + name + ".prefab");
            }

            var impConcrete = Impact("FX_Impact_Concrete", new Color(0.68f, 0.66f, 0.62f, 0.65f), 0.38f, true, new Color(0.35f, 0.34f, 0.32f, 1f), 1.4f);
            var impMetal = Impact("FX_Impact_Metal", new Color(0.42f, 0.42f, 0.45f, 0.38f), 0.24f, true, new Color(0.2f, 0.2f, 0.2f, 1f), 1.5f);
            var impWood = Impact("FX_Impact_Wood", new Color(0.55f, 0.45f, 0.33f, 0.56f), 0.32f, false, new Color(0.45f, 0.32f, 0.18f, 1f), 1.2f);
            var impDirt = Impact("FX_Impact_Dirt", new Color(0.5f, 0.43f, 0.33f, 0.74f), 0.54f, false, new Color(0.3f, 0.24f, 0.17f, 1f), 1.6f);
            var impGlass = Impact("FX_Impact_Glass", new Color(0.85f, 0.88f, 0.9f, 0.35f), 0.18f, true, new Color(0.8f, 0.9f, 0.95f, 1f), 1.4f);
            var impWater = Impact("FX_Impact_Water", new Color(0.85f, 0.9f, 0.95f, 0.68f), 0.45f, false, new Color(0.9f, 0.95f, 1f, 0.8f), 1.2f);

            // Blood (vivid arterial crimson mist cloud + high-velocity splatter droplets)
            GameObject Blood(string name, float scale)
            {
                var root = new GameObject(name);
                AddPS(root, "Mist", mBlood, 0.32f, 0.68f, 0.5f, 2.2f, 0.22f * scale, 0.52f * scale, Mathf.RoundToInt(18 * scale),
                    new Color(0.82f, 0.04f, 0.04f, 0.92f), new Color(0.42f, 0.01f, 0.01f, 0.78f), 0.12f, 45f, false, 2.8f);
                AddPS(root, "Spray", mBlood, 0.18f, 0.38f, 2.2f, 5.2f, 0.12f * scale, 0.28f * scale, Mathf.RoundToInt(10 * scale),
                    new Color(0.70f, 0.02f, 0.02f, 0.90f), new Color(0.35f, 0f, 0f, 0.75f), 0.35f, 28f, false, 1.9f);
                AddPS(root, "Drops", mBloodDrop, 0.35f, 0.72f, 2.4f, 6.0f, 0.016f, 0.042f, Mathf.RoundToInt(14 * scale),
                    new Color(0.55f, 0.01f, 0.01f, 1f), new Color(0.28f, 0f, 0f, 1f), 1.15f, 32f, true, 0.85f);
                return SavePrefab(root, pfDir + "/" + name + ".prefab");
            }
            var bloodFx = Blood("FX_Blood", 1.55f);
            var bloodHead = Blood("FX_Blood_Headshot", 2.5f);

            // Muzzle flash (subtle tactical flash & localized illumination, swirling heated barrel smoke wisps)
            var flash = new GameObject("FX_MuzzleFlash");
            // B242: the old look moves into a "Legacy" group, the flipbook look is added as "V2"; MuzzleFlash picks one at run time
            var legacyFlash = new GameObject("Legacy");
            legacyFlash.transform.SetParent(flash.transform, false);
            var f1 = AddPS(legacyFlash, "FlashFront", mFlash, 0.025f, 0.04f, 0f, 0f, 0.10f, 0.16f, 1, Color.white, new Color(1f, 0.88f, 0.68f), 0f, 0f, false, 0.85f);
            var f1Main = f1.main;
            f1Main.simulationSpace = ParticleSystemSimulationSpace.Local;
            var side = AddPS(legacyFlash, "FlashSide", mFlash, 0.025f, 0.038f, 6f, 9f, 0.045f, 0.08f, 2, Color.white, new Color(1f, 0.85f, 0.6f), 0f, 12f, true, 0.8f);
            var sideMain = side.main;
            sideMain.simulationSpace = ParticleSystemSimulationSpace.Local;
            AddPS(legacyFlash, "Smoke", mSmoke, 0.65f, 1.25f, 0.35f, 1.15f, 0.06f, 0.14f, 4, new Color(0.65f, 0.65f, 0.65f, 0.22f), new Color(0.5f, 0.5f, 0.5f, 0.14f), -0.05f, 22f, false, 4.4f);
            AddPS(legacyFlash, "Sparks", mSpark, 0.05f, 0.13f, 5f, 12f, 0.010f, 0.022f, 7, Color.white, new Color(1f, 0.75f, 0.4f), 0.2f, 16f, true, 0.35f);
            var lightGo = new GameObject("FlashLight");
            lightGo.transform.SetParent(flash.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0f, 0.05f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.72f, 0.45f);
            light.range = 7.5f;
            light.lightUnit = LightUnit.Lumen;
            light.intensity = 3200f;    // localized warm muzzle spill without blinding room whiteout
            light.shadows = LightShadows.None; // point-light shadows on every shot caused frame spikes
            lightGo.AddComponent<HDAdditionalLightData>();
            var flashComponent = flash.AddComponent<MuzzleFlash>();
            LR2WeaponFxBuilder.AddMuzzleFlashV2(flash, flashComponent, legacyFlash, matDir); // B242
            var flashPrefab = SavePrefab(flash, pfDir + "/FX_MuzzleFlash.prefab");

            // Tracer
            var tracer = new GameObject("FX_Tracer");
            var lr = tracer.AddComponent<LineRenderer>();
            lr.sharedMaterial = mTracer;
            lr.textureMode = LineTextureMode.Stretch;
            lr.alignment = LineAlignment.View;
            lr.numCapVertices = 2;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.positionCount = 2;
            tracer.AddComponent<Tracer>();
            var tracerPrefab = SavePrefab(tracer, pfDir + "/FX_Tracer.prefab");

            // Shell casing (5.45 / 5.56)
            var shell = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            shell.name = "FX_Shell_Rifle";
            shell.transform.localScale = new Vector3(0.0095f, 0.0115f, 0.0095f);
            shell.GetComponent<Renderer>().sharedMaterial = mBrass;
            shell.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            shell.layer = LR2Layers.Debris;
            var rb = shell.AddComponent<Rigidbody>();
            rb.mass = 0.012f;
            rb.linearDamping = 0.1f;
            rb.angularDamping = 0.05f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            shell.AddComponent<ShellCasing>();
            SavePrefab(shell, pfDir + "/FX_Shell_Rifle.prefab");

            // Small explosion (seeker drone)
            var expl = new GameObject("FX_Explosion_Small");
            AddPS(expl, "Fireball", mGlow, 0.25f, 0.5f, 1f, 3.5f, 0.6f, 1.4f, 14, new Color(1f, 0.6f, 0.25f), new Color(1f, 0.85f, 0.5f), -0.2f, 180f, false, 2.2f);
            AddPS(expl, "Smoke", mSmoke, 1.6f, 3f, 0.6f, 2f, 0.8f, 1.6f, 10, new Color(0.18f, 0.17f, 0.16f, 0.8f), new Color(0.3f, 0.29f, 0.27f, 0.6f), -0.05f, 180f, false, 3.4f);
            AddPS(expl, "Sparks", mSpark, 0.4f, 1.1f, 6f, 14f, 0.02f, 0.05f, 36, Color.white, new Color(1f, 0.7f, 0.3f), 1.2f, 180f, true, 0.5f);
            SavePrefab(expl, pfDir + "/FX_Explosion_Small.prefab");

            // Surface library
            var lib = LoadOrCreate<SurfaceLibrary>(ResDir + "/SurfaceLibrary.asset");
            SurfaceFx Fx(SurfaceType t, GameObject impact, Material decal) => new SurfaceFx { surface = t, impactPrefab = impact, decalMaterial = decal };
            lib.surfaces = new[]
            {
                Fx(SurfaceType.Concrete, impConcrete, dHole), Fx(SurfaceType.Metal, impMetal, dHoleMetal), Fx(SurfaceType.Wood, impWood, dHole),
                Fx(SurfaceType.Dirt, impDirt, null), Fx(SurfaceType.Glass, impGlass, dHole), Fx(SurfaceType.Water, impWater, null),
                Fx(SurfaceType.Fabric, impDirt, null), Fx(SurfaceType.Plastic, impConcrete, dHole), Fx(SurfaceType.Default, impConcrete, dHole),
            };
            lib.fallback = Fx(SurfaceType.Concrete, impConcrete, dHole);
            lib.bloodPrefab = bloodFx;
            lib.bloodHeadshotPrefab = bloodHead;
            lib.bloodDecal = dBlood;
            lib.tracerPrefab = tracerPrefab;
            LR2BulletHoleBuilder.Fill(lib); // B254
            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();
            Debug.Log("[LR2] FX built (impacts, blood, muzzle flash, tracer, casings, explosion, decals, surface library).");
        }

        /// <summary>
        /// B100: a capture-zone ring. Writes two textures: <paramref name="path"/>_A (white, alpha = ring + faint fill) for the
        /// decal's base colour, and _E (ring only, black elsewhere) for its emission, so only the line glows. Edges are
        /// anti-aliased over ~1.5 px; dashes (when <paramref name="dashes"/> &gt; 0) have crisp anti-aliased ends.
        /// </summary>
        private static (Texture2D albedo, Texture2D emission) ZoneRingTexture(string path, int size, float rIn, float rOut, int dashes, float duty, float fill)
        {
            var a = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            var e = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            var pa = new Color32[size * size];
            var pe = new Color32[size * size];
            float aa = 1.5f / (size * 0.5f);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ring = Mathf.Clamp01((r - rIn) / aa + 0.5f) * Mathf.Clamp01((rOut - r) / aa + 0.5f);
                    if (dashes > 0 && ring > 0f)
                    {
                        float phase = (Mathf.Atan2(dy, dx) / (2f * Mathf.PI) + 1f) * dashes;
                        float f = phase - Mathf.Floor(phase);
                        float w = aa * dashes / (2f * Mathf.PI * Mathf.Max(r, 0.05f));
                        ring *= Mathf.Clamp01((duty - f) / w + 0.5f) * Mathf.Clamp01(f / w + 0.5f);
                    }
                    // a thin solid hairline just inside a dashed ring keeps the boundary continuous
                    float hair = dashes > 0 ? Mathf.Clamp01((r - (rIn - 0.010f)) / aa + 0.5f) * Mathf.Clamp01(((rIn - 0.004f) - r) / aa + 0.5f) * 0.7f : 0f;
                    float line = Mathf.Max(ring, hair);
                    float inside = r < rIn ? fill * (0.3f + 0.7f * Mathf.Pow(r / rIn, 4f)) : 0f;
                    float alpha = Mathf.Clamp01(line + inside * (1f - line));
                    pa[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                    byte le = (byte)Mathf.RoundToInt(line * 255f);
                    pe[y * size + x] = new Color32(le, le, le, le);
                }
            a.SetPixels32(pa); a.Apply(false, false);
            e.SetPixels32(pe); e.Apply(false, false);
            var ta = SaveTexture(a, path + "_A.png", false, true, true);
            var te = SaveTexture(e, path + "_E.png", false, true, true);
            foreach (var t in new[] { ta, te })
            {
                var imp = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(t)) as TextureImporter;
                if (imp == null) continue;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.maxTextureSize = size;
                imp.textureCompression = TextureImporterCompression.CompressedHQ;
                imp.SaveAndReimport();
            }
            return (AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GetAssetPath(ta)),
                    AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GetAssetPath(te)));
        }

        private static Material NewZoneDecal((Texture2D albedo, Texture2D emission) tex)
        {
            var m = NewDecal(tex.albedo, Color.white);
            void F(string p, float v) { if (m.HasProperty(p)) m.SetFloat(p, v); }
            F("_AffectAlbedo", 1f);
            F("_AffectNormal", 0f);
            F("_AffectMetal", 0f);
            F("_AffectSmoothness", 0f);
            F("_AffectAO", 0f);
            F("_AffectEmission", 1f);
            F("_DecalBlend", 1f);
            if (m.HasProperty("_EmissiveColorMap")) m.SetTexture("_EmissiveColorMap", tex.emission);
            if (m.HasProperty("_EmissiveColor")) m.SetColor("_EmissiveColor", Color.white * 1500f);
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        private static Material NewDecal(Texture tex, Color color)
        {
            var shader = Shader.Find("HDRP/Decal");
            var m = new Material(shader);
            m.SetTexture("_BaseColorMap", tex);
            m.SetColor("_BaseColor", color);
            if (m.HasProperty("_AffectAlbedo")) m.SetFloat("_AffectAlbedo", 1f);
            if (m.HasProperty("_AffectNormal")) m.SetFloat("_AffectNormal", 0f);
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        private static ParticleSystem AddPS(GameObject parent, string name, Material mat, float lifeMin, float lifeMax, float speedMin, float speedMax,
            float sizeMin, float sizeMax, int burst, Color a, Color b, float gravity, float coneAngle, bool stretch, float sizeGrow)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.6f;
            main.loop = false;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startColor = new ParticleSystem.MinMaxGradient(a, b);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Mathf.Max(8, burst * 3);
            main.stopAction = ParticleSystemStopAction.None;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)burst) });
            var sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = Mathf.Clamp(coneAngle, 0f, 90f);
            if (coneAngle >= 90f) sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.02f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.6f, 0.4f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, sizeGrow));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = stretch ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            if (stretch)
            {
                r.velocityScale = 0.035f;
                r.lengthScale = 1.2f;
            }
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        // ---- procedural textures
        private static Texture2D NewTex(int w, int h) => new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };

        private static Texture2D MakeSoftDot(int s)
        {
            var t = NewTex(s, s);
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(s * 0.5f, s * 0.5f)) / (s * 0.5f);
                    float a = Mathf.Clamp01(1f - d);
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a * a * (3f - 2f * a)));
                }
            t.Apply();
            return t;
        }

        private static Texture2D MakePuff(int s, int seed)
        {
            var t = NewTex(s, s);
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float u = x / (float)s, v = y / (float)s;
                    float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
                    float n = Mathf.PerlinNoise(u * 4f + seed, v * 4f + seed) * 0.6f + Mathf.PerlinNoise(u * 9f + seed * 2, v * 9f) * 0.4f;
                    float a = Mathf.Clamp01((1f - d) * 1.4f) * Mathf.Clamp01(n * 1.6f - 0.25f);
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            t.Apply();
            return t;
        }

        private static Texture2D MakeTracer(int w, int h)
        {
            var t = NewTex(w, h);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // UV.x=0 is LineRenderer pos 0 (HEAD), UV.x=1 is pos 1 (TAIL): head must stay bright so vertex alpha never cancels it.
                    float along = 1f - x / (float)(w - 1);
                    float across = 1f - Mathf.Abs((y + 0.5f) / h * 2f - 1f);
                    float core = Mathf.Pow(across, 2.2f);
                    float halo = Mathf.Pow(across, 1.15f) * 0.55f;
                    float alongGlow = Mathf.Lerp(0.18f, 1f, Mathf.Pow(along, 0.85f));
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, alongGlow * Mathf.Clamp01(core + halo)));
                }
            t.Apply();
            return t;
        }

        private static Texture2D MakeBulletHole(int s, int seed)
        {
            var t = NewTex(s, s);
            var rnd = new System.Random(seed);
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float u = (x + 0.5f) / s - 0.5f, v = (y + 0.5f) / s - 0.5f;
                    float d = Mathf.Sqrt(u * u + v * v) * 2f;
                    float ang = Mathf.Atan2(v, u);
                    float jag = Mathf.PerlinNoise(Mathf.Cos(ang) * 3f + 10f, Mathf.Sin(ang) * 3f + 10f) * 0.18f;
                    Color c;
                    if (d < 0.16f + jag * 0.4f) c = new Color(0.02f, 0.02f, 0.02f, 1f);
                    else if (d < 0.5f + jag) c = new Color(0.12f, 0.11f, 0.1f, Mathf.Lerp(0.9f, 0f, (d - 0.16f) / 0.5f));
                    else c = new Color(0.2f, 0.19f, 0.18f, 0f);
                    t.SetPixel(x, y, c);
                }
            for (int i = 0; i < 40; i++)
            {
                int px = rnd.Next(s / 4, s * 3 / 4), py = rnd.Next(s / 4, s * 3 / 4);
                t.SetPixel(px, py, new Color(0.05f, 0.05f, 0.05f, 0.8f));
            }
            t.Apply();
            return t;
        }

        private static Texture2D MakeBloodSplat(int s, int seed)
        {
            var t = NewTex(s, s);
            var clear = new Color(0.4f, 0f, 0f, 0f);
            for (int y = 0; y < s; y++) for (int x = 0; x < s; x++) t.SetPixel(x, y, clear);
            var rnd = new System.Random(seed);
            for (int i = 0; i < 22; i++)
            {
                float cx = (float)(0.3 + rnd.NextDouble() * 0.4) * s, cy = (float)(0.3 + rnd.NextDouble() * 0.4) * s;
                float r = (float)(0.03 + rnd.NextDouble() * (i < 4 ? 0.16 : 0.06)) * s;
                if (i >= 4)
                {
                    float a = (float)(rnd.NextDouble() * Mathf.PI * 2), dist = (float)(0.1 + rnd.NextDouble() * 0.3) * s;
                    cx = s * 0.5f + Mathf.Cos(a) * dist;
                    cy = s * 0.5f + Mathf.Sin(a) * dist;
                }
                for (int y = Mathf.Max(0, (int)(cy - r)); y < Mathf.Min(s, (int)(cy + r)); y++)
                    for (int x = Mathf.Max(0, (int)(cx - r)); x < Mathf.Min(s, (int)(cx + r)); x++)
                    {
                        float d = Vector2.Distance(new Vector2(x, y), new Vector2(cx, cy)) / r;
                        if (d > 1f) continue;
                        var c = t.GetPixel(x, y);
                        c.a = Mathf.Max(c.a, Mathf.Clamp01((1f - d) * 3f) * 0.95f);
                        c.r = 0.45f;
                        t.SetPixel(x, y, c);
                    }
            }
            t.Apply();
            return t;
        }

        private static Texture2D MakeChevron(int s)
        {
            var t = NewTex(s, s);
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float u = (x + 0.5f) / s * 2f - 1f, v = (y + 0.5f) / s * 2f - 1f;
                    float shape = Mathf.Abs(u) + (v + 0.2f) * 1.1f; // downward triangle
                    float inside = Mathf.Clamp01((0.75f - shape) * 12f) * Mathf.Clamp01((v + 0.75f) * 12f);
                    t.SetPixel(x, y, new Color(1f, 1f, 1f, inside));
                }
            t.Apply();
            return t;
        }

        // =====================================================================================================
        // 3. Audio: common sounds, weapon audio profile, surface sounds, importer settings
        // =====================================================================================================
        public static void BuildAudio()
        {
            const string audio = "Assets/LR2/Audio";
            ConfigureAudioImporters(audio);

            var common = LoadOrCreate<LR2CommonSounds>(ResDir + "/LR2CommonSounds.asset");
            FillSoundSets(common, audio + "/Common");
            common.ambienceLoops = LoadClips(audio + "/Ambience");
            common.ambienceVolume = 0.32f;
            if (common.hitmarker != null) { common.hitmarker.volume = 1f; common.hitmarker.pitch = new Vector2(0.97f, 1.04f); }
            if (common.hitmarkerHeadshot != null) { common.hitmarkerHeadshot.volume = 1f; common.hitmarkerHeadshot.pitch = new Vector2(0.98f, 1.03f); }
            if (common.killConfirm != null) { common.killConfirm.volume = 1f; }
            if (common.bodyFall != null) { common.bodyFall.volume = 1f; common.bodyFall.pitch = new Vector2(0.95f, 1.03f); }
            if (common.painGrunt != null) { common.painGrunt.volume = 0.18f; common.painGrunt.pitch = new Vector2(0.97f, 1.03f); }
            if (common.playerHurt != null) { common.playerHurt.volume = 0.18f; common.playerHurt.pitch = new Vector2(0.97f, 1.03f); }
            if (common.bulletWhizz != null) { common.bulletWhizz.minDistance = 2.5f; common.bulletWhizz.maxDistance = 16f; common.bulletWhizz.pitch = new Vector2(0.94f, 1.08f); }
            if (common.bulletCrack != null) { common.bulletCrack.minDistance = 2.5f; common.bulletCrack.maxDistance = 18f; common.bulletCrack.pitch = new Vector2(0.95f, 1.06f); }
            // B126: drone blast (Common/droneExplode, private MW SFX C4 bodies; the folder is git-ignored like all LR2 audio)
            if (common.droneExplode != null) { common.droneExplode.volume = 1f; common.droneExplode.minDistance = 4f; common.droneExplode.maxDistance = 90f; common.droneExplode.pitch = new Vector2(0.94f, 1.06f); common.droneExplode.priority = 64; }
            SetDeathVoice(common);
            SetLightning(common);
            EditorUtility.SetDirty(common);

            var foley = LoadOrCreate<FoleyLibrary>(ResDir + "/FoleyLibrary.asset");
            FillSoundSets(foley, audio + "/Foley");
            if (foley.pain != null) { foley.pain.volume = 0.32f; foley.pain.pitch = new Vector2(0.84f, 0.93f); }
            EditorUtility.SetDirty(foley);

            BuildWeaponSounds(audio);

            var lib = LoadOrCreate<SurfaceLibrary>(ResDir + "/SurfaceLibrary.asset");
            foreach (var s in lib.surfaces.Concat(new[] { lib.fallback }))
            {
                if (s == null) continue;
                string name = s.surface == SurfaceType.Default ? "Concrete" : s.surface.ToString();
                var imp = LoadClips($"{audio}/Surfaces/{name}/impactSound");
                var steps = LoadClips($"{audio}/Surfaces/{name}/footstepSound");
                if (imp.Length > 0) s.impactSound = new SoundSet(AudioCategory.Sfx, 0.85f, 40f, 1f) { clips = imp };
                if (steps.Length > 0) s.footstepSound = new SoundSet(AudioCategory.Footsteps, 0.65f, 28f, 1f) { clips = steps, pitch = new Vector2(0.92f, 1.08f) };
            }
            var flesh = LoadClips(audio + "/Flesh/fleshImpact");
            var head = LoadClips(audio + "/Flesh/headshotImpact");
            if (flesh.Length > 0) lib.fleshImpact = new SoundSet(AudioCategory.Sfx, 0.95f, 30f, 1f) { clips = flesh };
            if (head.Length > 0) lib.headshotImpact = new SoundSet(AudioCategory.Sfx, 1f, 35f, 1f) { clips = head };
            EditorUtility.SetDirty(lib);
            LR2MusicGenerator.EnsureGenerated(true);
            AssetDatabase.SaveAssets();
            Debug.Log("[LR2] Audio wired (common sounds, AK-12 layered audio, surface impacts/footsteps, adaptive music stems).");
        }

        /// <summary>B288 (user 12-18): the death voice (<c>Common/deathGrunt</c>, private like all LR2 audio): six tone versions of one
        /// groan, each death at its own pitch within about 1.4 semitones up or down ("so it sounds novel everytime"); heard up to 40 m away.</summary>
        private static void SetDeathVoice(LR2CommonSounds common)
        {
            if (common.deathGrunt == null) common.deathGrunt = new SoundSet(AudioCategory.Voice, 1f, 40f, 1f);
            common.deathGrunt.volume = 1f;
            common.deathGrunt.pitch = new Vector2(0.92f, 1.08f);
            common.deathGrunt.minDistance = 3f;
            common.deathGrunt.maxDistance = 40f;
            common.deathGrunt.priority = 40;
        }

        /// <summary>B289: the recorded lightning strikes; the storm code sets distance, pitch and echoes itself.</summary>
        /// <summary>B289: the mark a ground strike leaves: a burnt Lichtenberg figure, and its glowing core as a second decal
        /// (emission only) that the storm fades as it cools.</summary>
        private static void BuildLightningScorch(LR2FxLibrary lib)
        {
            const string gen = "Assets/LR2/Generated/FX", res = "Assets/LR2/Resources/LR2/FX";
            var (sootImg, glowImg) = LR2FxTextures.LightningScorch();
            var soot = LR2FxTexturesUnity.Save(sootImg, gen + "/T_LightningScorch.png", LR2FxTexturesUnity.Kind.ColorAlpha);
            var glow = LR2FxTexturesUnity.Save(glowImg, gen + "/T_LightningScorchGlow.png", LR2FxTexturesUnity.Kind.ColorAlpha);
            void F(Material mat, string p, float v) { if (mat.HasProperty(p)) mat.SetFloat(p, v); }
            var m = NewDecal(soot, Color.white);
            // burnt ground is matt: on a wet floor the mark also shows as the place that does not shine (as the bullet decals do)
            F(m, "_AffectAlbedo", 1f); F(m, "_AffectNormal", 0f); F(m, "_AffectMetal", 1f);
            F(m, "_AffectSmoothness", 1f); F(m, "_AffectAO", 0f); F(m, "_AffectEmission", 0f); F(m, "_DecalBlend", 1f);
            F(m, "_Smoothness", 0.06f); F(m, "_Metallic", 0f);
            F(m, "_MaskBlendSrc", 0f);   // 0 = the alpha of the colour map; with 1 and no mask map the whole square of the projector went matt (hud16)
            HDMaterial.ValidateMaterial(m);
            lib.lightningScorch = SaveMaterial(m, res + "/M_FX_LightningScorch.mat");
            var g = NewDecal(glow, Color.white);
            F(g, "_AffectAlbedo", 0f); F(g, "_AffectNormal", 0f); F(g, "_AffectMetal", 0f);
            F(g, "_AffectSmoothness", 0f); F(g, "_AffectAO", 0f); F(g, "_AffectEmission", 1f); F(g, "_DecalBlend", 1f);
            if (g.HasProperty("_EmissiveColorMap")) g.SetTexture("_EmissiveColorMap", glow);
            HDMaterial.ValidateMaterial(g);
            // after the validation, which sets the emissive colour from its LDR colour and intensity (black here)
            if (g.HasProperty("_EmissiveColor")) g.SetColor("_EmissiveColor", Color.white * 4000f);
            lib.lightningGlow = SaveMaterial(g, res + "/M_FX_LightningGlow.mat");
            EditorUtility.SetDirty(lib);
            Debug.Log($"[LR2] B289 scorch: {soot.width}x{soot.height}, glow {glow.width}x{glow.height}, materials {lib.lightningScorch != null} {lib.lightningGlow != null}");
        }

        private static void SetLightning(LR2CommonSounds common)
        {
            if (common.lightningClose == null) common.lightningClose = new SoundSet(AudioCategory.Sfx, 1f, 900f, 0.5f);
            if (common.lightningFar == null) common.lightningFar = new SoundSet(AudioCategory.Sfx, 1f, 900f, 0.8f);
            common.lightningClose.volume = 1f;
            common.lightningFar.volume = 0.9f;
        }

        /// <summary>B289: the lightning strikes alone (<c>Common/lightningClose</c>, <c>Common/lightningFar</c>):
        /// <c>-batchmode -executeMethod LR2.EditorTools.LR2ContentBuilder.RebuildLightningBatch</c>.</summary>
        public static void RebuildLightningBatch()
        {
            int code = 0;
            try
            {
                const string close = "Assets/LR2/Audio/Common/lightningClose", far = "Assets/LR2/Audio/Common/lightningFar";
                ConfigureAudioImporters(close);
                ConfigureAudioImporters(far);
                var common = LoadOrCreate<LR2CommonSounds>(ResDir + "/LR2CommonSounds.asset");
                SetLightning(common);
                common.lightningClose.clips = LoadClips(close);
                common.lightningFar.clips = LoadClips(far);
                if (common.lightningClose.clips.Length == 0 || common.lightningFar.clips.Length == 0) { Debug.LogError("[LR2] B289: lightning clips missing"); code = 1; }
                EditorUtility.SetDirty(common);
                AssetDatabase.SaveAssets();
                foreach (var c in common.lightningClose.clips.Concat(common.lightningFar.clips))
                    Debug.Log($"[LR2] B289 lightning: {c.name}, {c.length:0.00} s, {c.frequency} Hz, {c.channels} channel(s)");
                var fxLib = LoadOrCreate<LR2FxLibrary>("Assets/LR2/Resources/LR2/FXLibrary.asset");
                BuildLightningScorch(fxLib);
                AssetDatabase.SaveAssets();
                if (fxLib.lightningScorch == null) { Debug.LogError("[LR2] B289: scorch material missing"); code = 1; }
            }
            catch (System.Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        /// <summary>B288: the death voice alone; music and the other sounds stay as they are:
        /// <c>-batchmode -executeMethod LR2.EditorTools.LR2ContentBuilder.RebuildDeathVoiceBatch</c>.</summary>
        public static void RebuildDeathVoiceBatch()
        {
            int code = 0;
            try
            {
                const string dir = "Assets/LR2/Audio/Common/deathGrunt";
                ConfigureAudioImporters(dir);
                var common = LoadOrCreate<LR2CommonSounds>(ResDir + "/LR2CommonSounds.asset");
                var clips = LoadClips(dir);
                if (clips.Length == 0) { Debug.LogError("[LR2] B288: no clip in " + dir); code = 1; }
                else
                {
                    if (common.deathGrunt == null) common.deathGrunt = new SoundSet(AudioCategory.Voice, 1f, 40f, 1f);
                    common.deathGrunt.clips = clips;
                    SetDeathVoice(common);
                    EditorUtility.SetDirty(common);
                    AssetDatabase.SaveAssets();
                    foreach (var c in clips) Debug.Log($"[LR2] B288 death voice: {c.name}, {c.length:0.000} s, {c.frequency} Hz, {c.channels} channel(s)");
                }
            }
            catch (System.Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        /// <summary>B302: the recorded grenade blast, crack and echo from Assets/LR2/Audio/Common/grenadeBlast|grenadeCrack|grenadeTail
        /// (private audio, not in git; CC0 recordings from freesound.org, see Docs/AI_Collaboration/specs/B302.md).
        /// <c>-batchmode -executeMethod LR2.EditorTools.LR2ContentBuilder.RebuildGrenadeSoundsBatch</c>.</summary>
        public static void RebuildGrenadeSoundsBatch()
        {
            int code = 0;
            try
            {
                var common = LoadOrCreate<LR2CommonSounds>(ResDir + "/LR2CommonSounds.asset");
                foreach (var (dir, set) in new[] { ("grenadeBlast", common.grenadeBlast), ("grenadeCrack", common.grenadeCrack), ("grenadeTail", common.grenadeTail), ("grenadeBody", common.grenadeBody), ("grenadeEcho", common.grenadeEcho), ("lightningJolt", common.lightningJolt) })
                {
                    string path = "Assets/LR2/Audio/Common/" + dir;
                    if (!AssetDatabase.IsValidFolder(path)) { Debug.LogWarning("[LR2] B302: no folder " + path + ", the grenade keeps its old sound there"); continue; }
                    ConfigureAudioImporters(path);
                    var clips = LoadClips(path);
                    set.clips = clips;
                    foreach (var c in clips) Debug.Log($"[LR2] B302 {dir}: {c.name}, {c.length:0.000} s, {c.frequency} Hz, {c.channels} channel(s)");
                }
                EditorUtility.SetDirty(common);
                AssetDatabase.SaveAssets();
            }
            catch (System.Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        /// <summary>B240: the sounds of the guns alone, after Tools/audio_weapon_repair.py has written its clips. Music and surfaces stay as they are.</summary>
        public static void RebuildWeaponSounds()
        {
            const string audio = "Assets/LR2/Audio";
            ConfigureAudioImporters(audio + "/Weapons");
            ConfigureAudioImporters(audio + "/Common/adsIn");
            ConfigureAudioImporters(audio + "/Common/adsOut");
            BuildWeaponSounds(audio);
            EnsureRifleSounds();
            AssetDatabase.SaveAssets();
            foreach (var variant in new[] { "AK12", "M4", "FAL", "Pistol", "SVD" })
            {
                var p = AssetDatabase.LoadAssetAtPath<WeaponAudioProfile>(DataDir + $"/Weapons/WA_{variant}.asset");
                if (p == null) { Debug.LogError($"[LR2] no sound profile for {variant}"); continue; }
                string First(SoundSet s) => s != null && s.IsValid ? $"{s.clips.Length}x {s.clips[0].name}" : "none";
                Debug.Log($"[LR2] Gun sounds {variant}: shot {First(p.firePlayer)}, suppressed {First(p.firePlayerSuppressed)} / others {First(p.fireNpcSuppressed)}, " +
                          $"near {First(p.fireNpcClose)}, middle {First(p.fireNpcMed)}, far {First(p.fireNpcFar)}, echo {First(p.fireTail)} at {p.fireTail.volume:0.00}, " +
                          $"inside {First(p.fireTailInterior)} at {p.fireTailInterior.volume:0.00}, cases {First(p.shellCasings)}");
            }
        }

        private static void BuildWeaponSounds(string audio)
        {
            var wa = LoadOrCreate<WeaponAudioProfile>(DataDir + "/Weapons/WA_AK12.asset");
            FillSoundSets(wa, audio + "/Weapons/AK12");
            SetReloadCues(wa, "AK12");
            if (wa.firePlayerSuppressed != null) wa.firePlayerSuppressed.volume = 1.0f;
            if (wa.fireNpcSuppressed != null) wa.fireNpcSuppressed.volume = 0.86f;
            if (wa.fireTailSuppressed != null) wa.fireTailSuppressed.volume = 0.56f;
            if (wa.fireTailInteriorSuppressed != null) wa.fireTailInteriorSuppressed.volume = 0.64f;
            EditorUtility.SetDirty(wa);
            foreach (var variant in new[] { "M4", "FAL", "Pistol" })
            {
                if (!AssetDatabase.IsValidFolder(audio + "/Weapons/" + variant)) continue;
                var wv = LoadOrCreate<WeaponAudioProfile>(DataDir + $"/Weapons/WA_{variant}.asset");
                EditorUtility.CopySerialized(wa, wv);
                wv.name = "WA_" + variant;      // the copy takes the AK-12's name along, and the play check finds profiles by name
                // B143: Clear AK12 shot/tail/handling arrays before filling variant clips so M4/FAL/Pistol never inherit AK-47 NPC bands.
                foreach (var set in new[]
                {
                    wv.firePlayer, wv.fireFirstShot, wv.fireMech, wv.fireMechAds, wv.fireTail, wv.fireTailInterior,
                    wv.firePlayerSuppressed, wv.fireNpcSuppressed, wv.fireTailSuppressed, wv.fireTailInteriorSuppressed,
                    wv.fireNpcClose, wv.fireNpcMed, wv.fireNpcFar, wv.fireNpcDistant,
                    wv.dryFire, wv.magOut, wv.magIn, wv.boltCharge, wv.fireModeSwitch
                })
                {
                    if (set != null) set.clips = System.Array.Empty<AudioClip>();
                }
                FillSoundSets(wv, audio + "/Weapons/" + variant);

                // Backfill missing variant bands from THIS weapon's own recordings (never from AK12!).
                AudioClip[] ownCore = wv.firePlayer.IsValid ? wv.firePlayer.clips : (wv.fireNpcClose.IsValid ? wv.fireNpcClose.clips : System.Array.Empty<AudioClip>());
                AudioClip[] ownNpc = wv.fireNpcClose.IsValid ? wv.fireNpcClose.clips : ownCore;
                if (!wv.firePlayer.IsValid && ownNpc.Length > 0) wv.firePlayer.clips = ownNpc;
                if (!wv.fireFirstShot.IsValid && ownCore.Length > 0) wv.fireFirstShot.clips = ownCore;
                if (!wv.fireNpcClose.IsValid && ownCore.Length > 0) wv.fireNpcClose.clips = ownCore;
                if (!wv.fireNpcMed.IsValid && ownNpc.Length > 0) wv.fireNpcMed.clips = ownNpc;
                if (!wv.fireNpcFar.IsValid && ownNpc.Length > 0) wv.fireNpcFar.clips = ownNpc;
                if (!wv.fireNpcDistant.IsValid && ownNpc.Length > 0) wv.fireNpcDistant.clips = ownNpc;
                if (!wv.fireMech.IsValid && wa.fireMech.IsValid) wv.fireMech.clips = wa.fireMech.clips;
                if (!wv.fireMechAds.IsValid && wa.fireMechAds.IsValid) wv.fireMechAds.clips = wa.fireMechAds.clips;
                if (!wv.fireTail.IsValid && wa.fireTail.IsValid) wv.fireTail.clips = wa.fireTail.clips;
                if (!wv.fireTailInterior.IsValid && wa.fireTailInterior.IsValid) wv.fireTailInterior.clips = wa.fireTailInterior.clips;
                if (!wv.dryFire.IsValid && wa.dryFire.IsValid) wv.dryFire.clips = wa.dryFire.clips;
                if (!wv.fireModeSwitch.IsValid && wa.fireModeSwitch.IsValid) wv.fireModeSwitch.clips = wa.fireModeSwitch.clips;

                if (variant == "M4")
                {
                    SetReloadCues(wv, variant);
                    if (wv.firePlayerSuppressed != null) wv.firePlayerSuppressed.pitch = new Vector2(0.92f, 0.99f);
                }
                else if (variant == "FAL")
                {
                    SetReloadCues(wv, variant);
                }
                else if (variant == "Pistol")
                {
                    SetReloadCues(wv, variant);
                    // B240: the recordings of the suppressed shot for other soldiers are the softer ones, the player's own are louder
                    if (wv.firePlayerSuppressed.IsValid && !wv.fireNpcSuppressed.IsValid) wv.fireNpcSuppressed.clips = wv.firePlayerSuppressed.clips;
                    // A sidearm has its own short echo now. Without one it keeps the rifle's, turned far down.
                    bool ownTail = AssetDatabase.IsValidFolder(audio + "/Weapons/Pistol/fireTail");
                    wv.fireTail.volume = ownTail ? 0.42f : 0.15f;
                    wv.fireTailInterior.volume = ownTail ? 0.5f : 0.2f;
                    wv.fireNpcDistant.volume = ownTail ? 0.45f : 0.2f;
                    // The four suppressed sets of the pistol are not played since 12-22 (LR2GunAudio): with its suppressor on it
                    // plays the sets above, without it the shot that LR2PistolShot makes while a map loads.
                    if (wv.fireTailSuppressed != null) wv.fireTailSuppressed.volume = 0.18f;
                    if (wv.fireTailInteriorSuppressed != null) wv.fireTailInteriorSuppressed.volume = 0.24f;
                }
                EditorUtility.SetDirty(wv);
            }
        }

        private static void FillSoundSets(object target, string folderRoot)
        {
            foreach (var f in target.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (f.FieldType != typeof(SoundSet)) continue;
                var clips = LoadClips(folderRoot + "/" + f.Name);
                if (clips.Length == 0) continue;
                var set = (SoundSet)f.GetValue(target) ?? new SoundSet();
                set.clips = clips;
                f.SetValue(target, set);
            }
        }

        private static void ConfigureAudioImporters(string root)
        {
            foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { root }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = AssetImporter.GetAtPath(path) as AudioImporter;
                if (imp == null) continue;
                bool ambience = path.Contains("/Ambience/");
                bool stereoOk = ambience || path.Contains("/firePlayer/") || path.Contains("/firePlayerSuppressed/") || path.Contains("/fireFirstShot/") || path.Contains("/fireTail") || path.Contains("/Common/hitmarker") || path.Contains("/Common/killConfirm");
                if (path.Contains("/Common/lightning")) stereoOk = true;     // B289: the recordings are wide, the width is part of them
                imp.forceToMono = !stereoOk;
                imp.loadInBackground = ambience;
                var s = imp.defaultSampleSettings;
                s.loadType = ambience ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
                s.compressionFormat = AudioCompressionFormat.Vorbis;
                s.quality = 0.75f;
                // B288: the death voice is about a second of mono: kept as it is, no second lossy pass on top of its source
                if (path.Contains("/Common/deathGrunt/")) { s.compressionFormat = AudioCompressionFormat.PCM; s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate; }
                if (path.Contains("/Common/lightning")) s.quality = 1f;     // B289: thunder is all texture; the best the codec gives
                s.preloadAudioData = !ambience;
                imp.defaultSampleSettings = s;
                imp.SaveAndReimport();
            }
        }

        // =====================================================================================================
        // 4. Weapons: definition + LR2 AK-12 prefab (script-swapped from the Kinemation SWAT AK12)
        // =====================================================================================================
        private class WeaponSpec
        {
            public string id, display, source, audio = "AK12";
            /// <summary>B136: the Kinemation GENERIC demo prefab for the robot rig (null = source).</summary>
            public string robotSource;
            public WeaponClass cls = WeaponClass.AssaultRifle;
            public float rpm = 700f, near = 33f, mid = 27f, far = 23f, head = 1.5f, range = 32f;
            /// <summary>Metres up to which the near and the middle damage hold. 0 = range x 0.62 and x 1.25 (MK18).</summary>
            public float step1, step2;
            // ADS times (11-27, "fast paced shooter, ADS time cannot be sluggish"): about 30 % shorter than before. Rifles keep
            // sprint-to-fire just above the ADS time, so a soldier aimed in out of a sprint can shoot as the sight arrives; the
            // pistol is ready to fire a little before its sight is (0.10 vs 0.11 s), as it was before.
            public float hip = 2.6f, ads = 0.035f, adsTime = 0.15f, sprintToFire = 0.17f, adsFov = 0.72f;
            public int mag = 30, reserve = 120, maxReserve = 210;
            public bool auto = true, akMaterials;
            public Vector2 kick = new Vector2(0.09f, 0.05f);
            // Controllable modern shooter recoil curves (balanced across 5.56 / 5.45 / 7.62x51 / 7.62x54R / .45 ACP)
            public float pattern = 0.24f, patternH = 0.24f, adsRecoil = 0.46f, adsKick = 0.45f, audibleRadius = 70f;
            // B49 / B26 (D63): Per-gun hand offsets in weapon space (x right, y up, z forward).
            public Vector3 rightGripOffset = new Vector3(0.002f, -0.012f, -0.038f);
            public Vector3 leftGripOffset = new Vector3(0f, -0.036f, 0f);
            /// <summary>B250: added to the hip hold of the Kinemation profile.</summary>
            public Vector3 hold;
            /// <summary>B251: what one shot does to the gun and to the aim.</summary>
            public RecoilKick recoil = RecoilKick.Rifle;
            /// <summary>B265: rounds until the barrel glows, heat of one round, longest pause; 0 = as a rifle.</summary>
            public int redAfter;
            public float heat, heatPause;
            /// <summary>B273: speed of the round (m/s) and the distance the sights are set to (m), for the slight bullet drop.</summary>
            public float speed = 530f, zero = 50f;
        }

        /// <summary>
        /// B248: when the parts click on the arm clip, as a share of its length, read from the keys of the gun clips (seconds:
        /// Mk18 0.30 / 1.27 / 2.01 of 2.85, AK 0.54 / 2.00 / 3.24 of 4.467, FAL 0.44 / 1.61 / 2.61 of 3.667, Mk23 0.41 / 1.34 /
        /// 2.01 of 3.10). The values before belonged to gun clips stretched to the length of the arm clip, and lay up to 0.4 s
        /// behind the hand. An empty reload ends where it did; tacticalTimeShare keeps the tactical reload as long as it was.
        /// </summary>
        private static void SetReloadCues(WeaponAudioProfile p, string variant)
        {
            switch (variant)
            {
                case "M4": p.magOutAt = 0.105f; p.magInAt = 0.446f; p.boltAt = 0.705f; p.emptyReloadEndAt = 0.86f; p.tacticalTimeShare = 0.495f; break;
                case "FAL": p.magOutAt = 0.120f; p.magInAt = 0.439f; p.boltAt = 0.706f; p.emptyReloadEndAt = 0.90f; p.tacticalTimeShare = 0.575f; break;
                case "Pistol": p.magOutAt = 0.132f; p.magInAt = 0.432f; p.boltAt = 0.648f; p.emptyReloadEndAt = 0.81f; p.tacticalTimeShare = 0.485f; break;
                default: p.magOutAt = 0.121f; p.magInAt = 0.448f; p.boltAt = 0.7175f; p.emptyReloadEndAt = 0.82f; p.tacticalTimeShare = 0.455f; break;
            }
        }

        /// <summary>Writes the reload cues, the hip holds and the recoil to the weapon assets without building the weapons anew.</summary>
        public static void RefreshHandlingData()
        {
            foreach (var variant in new[] { "AK12", "M4", "FAL", "Pistol", "SVD" })
            {
                var p = AssetDatabase.LoadAssetAtPath<WeaponAudioProfile>(DataDir + $"/Weapons/WA_{variant}.asset");
                if (p == null) continue;
                SetReloadCues(p, variant);
                EditorUtility.SetDirty(p);
                Debug.Log($"[LR2] Reload cues {variant}: out {p.magOutAt:0.000} in {p.magInAt:0.000} bolt {p.boltAt:0.000} end {p.emptyReloadEndAt:0.00}, tactical lasts {p.tacticalTimeShare:0.000}");
            }
            foreach (var g in Guns)
            {
                var d = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(DataDir + $"/Weapons/WD_{g.id}.asset");
                if (d == null) continue;
                d.holdOffset = g.hold;
                d.recoilKick = g.recoil;
                d.glowAfterShots = g.redAfter;
                d.heatPerShot = g.heat;
                d.heatPause = g.heatPause;
                d.muzzleVelocity = g.speed;
                d.zeroDistance = g.zero;
                EditorUtility.SetDirty(d);
                Debug.Log($"[LR2] {g.id}: {g.speed:0} m/s zero {g.zero:0} m, hip hold {g.hold.ToString("0.000")}, recoil back {g.recoil.back:0} mm, rise {g.recoil.rise:0.00}, pitch {g.recoil.pitch:0.0}, climb {g.recoil.climb:0.00}, drift {g.recoil.drift:0.00} deg");
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>Every gun comes from a Kinemation demo weapon (its own grip pose, ADS, reload and equip animations) made
        /// for the humanoid driver rig. Loadout = weaponPrefabs order (1 = primary, 2 = sidearm).</summary>
        // B308 (user 12-18: "The ak is too harsh still. maybe slightly lower recoil for all guns.. very slightly for mk18, a tiny
        // bit for ak too"): MK18 4 % less of the gun's own motion and 3 % less climb; AK-12 and AK-74N 8 % and 6 %; FAL 7 % and
        // 5 %, and its push on the body from 2.2 to 2.0; SVD 5 % and 4 %; MK23 4 % and 4 %. The jump of the view that comes back
        // by itself (punch) goes down with them.
        // hud28 (user 12-18 06:02: "the gun has way too much horizontal recoil. vert recoil should be bit more than horizontal"):
        // B308 lowered the climb but not the sideways drift, so the AKs and the MK18 stepped up to 0.45 degrees aside for 0.60 up.
        // Their drift is now 0.42 of the climb (MK18 0.34 to 0.26, AK-12 and AK-74N 0.32 to 0.25); FAL, SVD and MK23 were at
        // 0.33 to 0.40 already. LR2Firearm also takes the hip's extra sideways share from 1.5 to 1.25 times.
        private static readonly WeaponSpec[] Guns =
        {
            // B55/B49/B26(D63): LeadRushHDRP default MK18 Mod 1 (clean, attachment-free iron-sight primary) is Slot 0 default; AK-12 remains selectable alongside Mk23 sidearm.
            new WeaponSpec { id = "Mk18", display = "MK18", source = DemoDir + "/Prefabs/Mk18/Mk18_Scriptable.prefab", audio = "M4", akMaterials = true,
                             rpm = 700f, speed = 480f, near = 37.5f, mid = 33.4f, far = 21.5f, range = 28f, hip = 2.0f, ads = 0.03f, adsTime = 0.14f, sprintToFire = 0.16f, kick = new Vector2(0.08f, 0.045f),
                             pattern = 0.27f, patternH = 0.25f, adsRecoil = 0.46f, rightGripOffset = new Vector3(-0.004f, -0.022f, 0.012f), leftGripOffset = new Vector3(0f, -0.036f, 0f),
                             // B251 (user 12-15: "specially mk. its a laser"): short barrel, light and fast; the hardest snap of the rifles
                             recoil = new RecoilKick { back = 21f, rise = 0.85f, side = 0.34f, pitch = 2.6f, yaw = 1.0f, roll = 2.9f, hipBack = 32f, hipPitch = 3.5f, hipRoll = 3.4f,
                                                       settle = 48f, climb = 0.62f, drift = 0.26f, punch = 0.27f, first = 1.5f,
                                                       momentum = 1.17f, gun = 1.2f, aimPitch = 0.45f, aimBack = 0.5f, weld = 0.85f } },
            new WeaponSpec { id = "Mk23", display = "MK23", source = DemoDir + "/Prefabs/Humanoid/Mk23Mod0_Scriptable_Humanoid.prefab", audio = "Pistol",
                             robotSource = DemoDir + "/Prefabs/Pistol/Mk23Mod0_Scriptable.prefab",
                             cls = WeaponClass.Pistol, rpm = 380f, step1 = 13f, step2 = 24f, speed = 270f, zero = 25f, auto = false, mag = 12, reserve = 48, maxReserve = 72, near = 55f, mid = 39f, far = 32.5f,
                             head = 1.8f, range = 13f, hip = 1.5f, ads = 0.05f, adsTime = 0.11f, sprintToFire = 0.10f, adsFov = 0.82f, kick = new Vector2(0.18f, 0.06f),
                             pattern = 0.32f, patternH = 0.30f, adsRecoil = 0.48f, rightGripOffset = Vector3.zero, leftGripOffset = Vector3.zero,
                             recoil = new RecoilKick { back = 23f, rise = 1.5f, side = 0.36f, pitch = 5.2f, yaw = 1.0f, roll = 2.4f, hipBack = 28f, hipPitch = 5.5f, hipRoll = 2.8f,
                                                       settle = 65f, climb = 1.12f, drift = 0.35f, punch = 0.53f, first = 1.2f,
                                                       momentum = 0.5f, gun = 0.96f, aimPitch = 0.32f, aimBack = 0.35f, weld = 0.5f } },
            // 2027-01-01: every gun its own pace and its own distances where the damage drops (step1, step2), with about the MK18's
            // time to kill over the distances of the fights. Tools/gun_balance.py checks these numbers and the saved data files.
            new WeaponSpec { id = "AK12", display = "AK-12", source = HumanoidAk12, robotSource = FullAk12, akMaterials = true, rpm = 750f, step1 = 14f, step2 = 28f, range = 24f, near = 39f, mid = 32.5f, far = 26.3f, hip = 2.2f,
                             ads = 0.035f, kick = new Vector2(0.09f, 0.05f), pattern = 0.21f, patternH = 0.21f, adsRecoil = 0.46f,
                             recoil = new RecoilKick { back = 20f, rise = 0.74f, side = 0.30f, pitch = 2.2f, yaw = 0.8f, roll = 2.5f, hipBack = 30f, hipPitch = 3.2f, hipRoll = 3.2f,
                                                       settle = 48f, climb = 0.52f, drift = 0.22f, punch = 0.24f, first = 1.35f,
                                                       momentum = 1f, gun = 1.03f, aimPitch = 0.45f, aimBack = 0.5f, weld = 0.85f } },
            new WeaponSpec { id = "AK74N", display = "AK-74N", source = DemoDir + "/Prefabs/AK12/AK74N_Scriptable.prefab", akMaterials = true, rpm = 650f, step1 = 22f, step2 = 48f, range = 36f, speed = 540f, near = 40f, mid = 32.5f, far = 26.3f,
                             ads = 0.035f, adsTime = 0.16f, sprintToFire = 0.18f, kick = new Vector2(0.09f, 0.05f), pattern = 0.28f, patternH = 0.14f, adsRecoil = 0.46f,
                             rightGripOffset = new Vector3(0.002f, -0.014f, -0.030f), leftGripOffset = new Vector3(0f, -0.036f, 0f),
                             // B250 (user 12-15: "the hold pos of the ak 74 seems wrong. why is it held so low?"): the demo's
                             // profile puts it at y -0.03, z 0.02; the AK-12 hangs at y 0.04, z 0. The full 7 cm put its
                             // taller rear sight on the crosshair, so it goes 1.8 cm less up and as much to the right.
                             hold = new Vector3(0.018f, 0.052f, -0.02f),
                             recoil = new RecoilKick { back = 22f, rise = 0.8f, side = 0.2f, pitch = 2.3f, yaw = 0.6f, roll = 2.1f, hipBack = 30f, hipPitch = 3.3f, hipRoll = 3.3f,
                                                       settle = 60f, climb = 0.68f, drift = 0.12f, punch = 0.24f, first = 1.15f,
                                                       momentum = 1.05f, gun = 1.06f, aimPitch = 0.45f, aimBack = 0.5f, weld = 0.85f } },
            new WeaponSpec { id = "FAL", display = "FAL", source = DemoDir + "/Prefabs/FAL/FAL_Scriptable.prefab", audio = "FAL", akMaterials = true, rpm = 450f, step1 = 28f, step2 = 58f, speed = 560f, mag = 20, reserve = 80, maxReserve = 140,
                             near = 54f, mid = 40f, far = 33f, range = 45f, hip = 2.8f, ads = 0.04f, adsTime = 0.18f, sprintToFire = 0.20f, adsFov = 0.66f, kick = new Vector2(0.14f, 0.07f),
                             pattern = 0.34f, patternH = 0.28f, adsRecoil = 0.48f, rightGripOffset = new Vector3(0.000f, -0.016f, -0.010f), leftGripOffset = new Vector3(0f, -0.036f, 0f),
                             recoil = new RecoilKick { back = 30f, rise = 1.2f, side = 0.36f, pitch = 3.1f, yaw = 1.0f, roll = 3.2f, hipBack = 38f, hipPitch = 4.2f, hipRoll = 3.8f,
                                                       settle = 70f, climb = 1f, drift = 0.3f, punch = 0.42f, first = 1.2f,
                                                       momentum = 2.0f, gun = 1.5f, aimPitch = 0.5f, aimBack = 0.55f, weld = 0.75f } },
            // B235 (user 12-14: "maybe new guns? a dmr?"): a semi-automatic marksman rifle. 75 and more at close and middle distance
            // kills in two body hits against 100 health and 50 armour; it pays with a slow aim, 10 rounds and the hardest kick.
            new WeaponSpec { id = "SVD", display = "SVD", source = DemoDir + "/Prefabs/AK12/AK74N_Scriptable.prefab", audio = "SVD", akMaterials = true,
                             cls = WeaponClass.Sniper, auto = false, rpm = 280f, step1 = 60f, step2 = 95f, speed = 640f, zero = 75f, mag = 10, reserve = 40, maxReserve = 70,
                             near = 82f, mid = 64f, far = 55f, head = 1.6f, range = 65f, hip = 3.2f, ads = 0.025f,
                             adsTime = 0.24f, sprintToFire = 0.26f, adsFov = 0.58f, kick = new Vector2(0.18f, 0.08f),
                             pattern = 0.36f, patternH = 0.28f, adsRecoil = 0.48f, audibleRadius = 95f,
                             rightGripOffset = SvdRightGripOffset, leftGripOffset = SvdLeftGripOffset, hold = SvdHoldOffset,
                             // B265 (user 12-16: "the svd needs much harsher kick... more organic"): 7.62x54R in a rifle of 4.3 kg throws
                             // back about four times the energy of an AK-74. A hard blow, then the shoulder gives way and brings the
                             // gun home; in the scope the target jumps out of the picture and comes back.
                             recoil = new RecoilKick { back = 46f, rise = 2.3f, side = 0.85f, pitch = 7.2f, yaw = 2.3f, roll = 4.3f, hipBack = 66f, hipPitch = 9.0f, hipRoll = 5.6f,
                                                       settle = 86f, climb = 2.6f, drift = 0.85f, punch = 1.48f, first = 1.0f,
                                                       heave = 0.75f, rattle = 1.8f, shake = 1.6f, scopeSwing = 0.15f, hipClimb = 3.4f,
                                                       momentum = 3f, gun = 2.65f, aimPitch = 0.6f, aimBack = 0.6f, weld = 0.6f },
                             // "svd also needs to get its barrel red after 8 bullets"; aimed single shots count as in a row up to 1.8 s apart
                             redAfter = 8, heat = 0.105f, heatPause = 1.8f },
        };

        /// <summary>
        /// B235: builds only the marksman rifle (data, sounds, prefab) and puts it into the loadout list, without building the
        /// other guns or the soldiers anew. The sights, the muzzle point and the laser unit come from their own steps.
        /// </summary>
        public static void BuildMarksmanRifle()
        {
            EnsureRifleSounds();
            var prefab = BuildWeapon(System.Array.Find(Guns, g => g.id == "SVD"));
            if (prefab == null) throw new System.InvalidOperationException("the marksman rifle was not built");
            var settings = AssetDatabase.LoadAssetAtPath<ScriptableObject>(DataDir + "/Characters/LR2_SoldierSettings.asset");
            var so = new SerializedObject(settings);
            var list = so.FindProperty("weaponPrefabs");
            const int Slot = 7;     // after the five guns, the knife and the torch (SoldierController's rifleSlotMap)
            if (list.arraySize < Slot) throw new System.InvalidOperationException($"the loadout list has {list.arraySize} entries, expected {Slot}");
            if (list.arraySize == Slot) list.InsertArrayElementAtIndex(Slot);
            list.GetArrayElementAtIndex(Slot).objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/Weapons/LR2_SVD.prefab");
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            Debug.Log($"[LR2] B235 marksman rifle built, loadout slot {Slot} of {list.arraySize}");
        }

        /// <summary>
        /// The marksman rifle: its own recorded shot where the folder exists, the FAL's sounds for the rest (the same class of
        /// cartridge), and its own reload times because it reloads on the AK's arm clip.
        /// </summary>
        private static void EnsureRifleSounds()
        {
            var fal = AssetDatabase.LoadAssetAtPath<WeaponAudioProfile>(DataDir + "/Weapons/WA_FAL.asset");
            if (fal == null) return;
            var own = LoadOrCreate<WeaponAudioProfile>(DataDir + "/Weapons/WA_SVD.asset");
            string name = own.name;
            EditorUtility.CopySerialized(fal, own);
            own.name = name;
            FillSoundSets(own, "Assets/LR2/Audio/Weapons/SVD");
            SetReloadCues(own, "SVD");
            EditorUtility.SetDirty(own);
        }

        public static void BuildWeapons()
        {
            EnsureRifleSounds();
            int built = 0;
            foreach (var g in Guns)
                if (BuildWeapon(g) != null) built++;
            if (Robot)
            {
                // B136 (user 11-22): the knife and the torch as slots 3 and 4
                if (BuildKnife() != null) built++;
                if (BuildTorch() != null) built++;
                LR2ScopeBuilder.UpgradePipScopesAndGrenades();
                // B264: last, after everything that changes a gun prefab. Kept sets make this quick.
                LR2GunSurface.BakeAll();
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[LR2] Weapons built: {built}/{Guns.Length} (Kinemation demo animation sets).");
        }

        private static GameObject BuildWeapon(WeaponSpec spec)
        {
            var def = LoadOrCreate<WeaponDefinition>(DataDir + $"/Weapons/WD_{spec.id}.asset");
            def.displayName = spec.display;
            def.shortName = spec.display;
            def.weaponClass = spec.cls;
            def.rpm = spec.rpm;
            def.allowAuto = spec.auto;
            def.magazineSize = spec.mag;
            def.startingReserve = spec.reserve;
            def.maxReserve = spec.maxReserve;
            def.damageSteps = new[]
            {
                new DamageStep { maxDistance = spec.step1 > 0f ? spec.step1 : spec.range * 0.62f, damage = spec.near },
                new DamageStep { maxDistance = spec.step2 > 0f ? spec.step2 : spec.range * 1.25f, damage = spec.mid },
                new DamageStep { maxDistance = 999f, damage = spec.far },
            };
            def.headMultiplier = spec.head;
            def.upperTorsoMultiplier = 1.1f;
            def.limbMultiplier = 0.9f;
            def.effectiveRange = spec.range;
            def.hipSpread = spec.hip;
            def.adsSpread = spec.ads;
            def.adsTime = spec.adsTime;
            def.sprintToFireTime = spec.sprintToFire;
            def.adsFovMultiplier = spec.adsFov;
            def.cameraKick = spec.kick;
            def.adsKickMultiplier = spec.adsKick;
            def.recoilPatternScale = spec.pattern;
            def.recoilPatternHorizontalScale = spec.patternH;
            def.adsRecoilMultiplier = spec.adsRecoil;
            def.audibleRadius = spec.audibleRadius;
            def.audio = AssetDatabase.LoadAssetAtPath<WeaponAudioProfile>(DataDir + $"/Weapons/WA_{spec.audio}.asset")
                        ?? AssetDatabase.LoadAssetAtPath<WeaponAudioProfile>(DataDir + "/Weapons/WA_AK12.asset");
            def.shellPrefab = ShellPrefabForWeapon(spec.id);
            def.muzzleFlashPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/FX/FX_MuzzleFlash.prefab");
            def.tracerEvery = 1;
            def.rightGripOffset = spec.rightGripOffset;
            def.leftGripOffset = spec.leftGripOffset;
            def.holdOffset = spec.hold;
            def.recoilKick = spec.recoil;
            def.glowAfterShots = spec.redAfter;
            def.heatPerShot = spec.heat;
            def.heatPause = spec.heatPause;
            def.muzzleVelocity = spec.speed;
            def.zeroDistance = spec.zero;
            EditorUtility.SetDirty(def);

            bool robot = Robot; // B136: the generic demo guns exactly as shipped (profiles, attachments, reloads)
            string weaponSrc = robot ? (spec.robotSource ?? spec.source) : UseKinemationDriver ? spec.source : SwatAk12;
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(weaponSrc);
            if (src == null)
            {
                Debug.LogError("[LR2] Weapon source prefab not found: " + weaponSrc);
                return null;
            }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = "LR2_" + spec.id;
            if (spec.id == "SVD") SynthesizeSvdBody(go);

            // Photoscanned object-space triplanar materials so steel receiver & polymer grips look lived-in without texture swim.
            if (spec.akMaterials) ApplyWeaponMaterials(go);
            foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.updateWhenOffscreen = true;

            // B49/B55: Clear Generic-rig AttachHandLayerSettings from Kinemation demo attachments (e.g. Mk18 GripEmpty/GripMount)
            // so Humanoid left-hand IK stays locked to the handguard instead of snapping down to the waist.
            if (!robot)
                foreach (var att in go.GetComponentsInChildren<BaseAttachment>(true))
                {
                    if (att != null && att.attachmentLayerSettings != null && att.attachmentLayerSettings.Count > 0)
                    {
                        att.attachmentLayerSettings.Clear();
                        EditorUtility.SetDirty(att);
                    }
                }

            // B49: AK-74N's demo 1P29 scope shader renders magenta in HDRP ADS; switch AK-74N cleanly to its built-in DefaultAimPoint iron sights.
            if (!robot && spec.id == "AK74N")
            {
                foreach (var tf in go.GetComponentsInChildren<Transform>(true))
                {
                    if (tf.name == "1P29" || tf.name == "SideScope") tf.gameObject.SetActive(false);
                }
            }
            // Default MK18: use LeadRushHDRP's W_Mk18_ReloadEmpty mesh (crisp built-in iron sights) and disable all optional attachments.
            if (!robot && spec.id == "Mk18") // B136: the robot keeps the stock MK18 with its attachments
            {
                foreach (var att in go.GetComponentsInChildren<BaseAttachment>(true))
                {
                    if (att != null) att.gameObject.SetActive(false);
                }
                SkinnedMeshRenderer hdrpMk18Smr = null;
                SkinnedMeshRenderer coreMk18Smr = null;
                foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (smr == null || smr.sharedMesh == null) continue;
                    string meshPath = AssetDatabase.GetAssetPath(smr.sharedMesh);
                    if (meshPath.Contains("W_Mk18_ReloadEmpty")) hdrpMk18Smr = smr;
                    else if (meshPath.Contains("Mk18_Core")) coreMk18Smr = smr;
                }
                if (hdrpMk18Smr != null)
                {
                    hdrpMk18Smr.gameObject.SetActive(true);
                    hdrpMk18Smr.updateWhenOffscreen = true;
                    Transform rigNode = hdrpMk18Smr.rootBone != null ? hdrpMk18Smr.rootBone.parent : null;
                    if (rigNode != null)
                    {
                        rigNode.gameObject.SetActive(true);
                        rigNode.name = "Mk18";
                    }
                    // Apply LeadRushHDRP Demo/Items/MK18/Materials PBR slots if present
                    var pMats = hdrpMk18Smr.sharedMaterials;
                    var mkFinish = AssetDatabase.LoadAssetAtPath<Material>("Assets/Demo/Items/MK18/Materials/finish.001.mat");
                    var mkBright = AssetDatabase.LoadAssetAtPath<Material>("Assets/Demo/Items/MK18/Materials/metal bright-ish.mat");
                    var mkDark = AssetDatabase.LoadAssetAtPath<Material>("Assets/Demo/Items/MK18/Materials/metal dark.mat");
                    var mkPlastic = AssetDatabase.LoadAssetAtPath<Material>("Assets/Demo/Items/MK18/Materials/plastic.mat");
                    var mkPoly = AssetDatabase.LoadAssetAtPath<Material>("Assets/Demo/Items/MK18/Materials/polymer.mat");
                    if (pMats != null && pMats.Length >= 6 && mkDark != null && mkPoly != null && mkFinish != null)
                    {
                        pMats[0] = mkFinish;
                        pMats[1] = mkPoly;
                        pMats[2] = mkDark;
                        pMats[3] = mkBright ?? mkDark;
                        pMats[4] = mkPlastic ?? mkDark;
                        pMats[5] = mkDark;
                        hdrpMk18Smr.sharedMaterials = pMats;
                    }
                }
                if (coreMk18Smr != null)
                {
                    coreMk18Smr.gameObject.SetActive(false);
                    Transform unusedRig = coreMk18Smr.rootBone != null ? coreMk18Smr.rootBone.parent : null;
                    if (unusedRig != null && unusedRig != go.transform)
                    {
                        unusedRig.name = "Mk18_Core_Unused";
                        unusedRig.gameObject.SetActive(false);
                    }
                }
            }

            // Ensure a single weapon Animator on the child node that owns the rig (never shadow AK12's W_AK12_ReloadEmpty child Animator with a root Animator).
            var weaponCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(WeaponAnimControllerPath);
            Animator chosenAnim = null;
            foreach (var cand in go.GetComponentsInChildren<Animator>(true))
            {
                if (cand.transform.Find("AK12Rig") != null || cand.transform.Find("FAL") != null ||
                    cand.transform.Find("Mk18") != null || cand.transform.Find("Mk23Mod0Rig") != null ||
                    cand.transform.Find("Dragunov_SVD") != null)
                {
                    chosenAnim = cand;
                    break;
                }
            }
            if (chosenAnim == null) chosenAnim = go.GetComponentInChildren<Animator>(true);
            foreach (var extra in go.GetComponentsInChildren<Animator>(true))
            {
                if (chosenAnim != null && extra != chosenAnim && extra.gameObject == go)
                    Object.DestroyImmediate(extra);
            }
            if (chosenAnim == null && weaponCtrl != null && spec.id == "AK12")
            {
                var rigParent = System.Array.Find(go.GetComponentsInChildren<Transform>(true), t => t.name == "AK12Rig")?.parent;
                var targetGo = rigParent != null ? rigParent.gameObject : go;
                chosenAnim = (targetGo.TryGetComponent<Animator>(out var hasAnimator1) ? hasAnimator1 : targetGo.AddComponent<Animator>());
            }
            if (chosenAnim != null)
            {
                if (chosenAnim.runtimeAnimatorController == null && weaponCtrl != null)
                    chosenAnim.runtimeAnimatorController = weaponCtrl;
                chosenAnim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }

            var demoType = FindType("Demo.Scripts.Runtime.Item.Weapon");
            var demo = demoType != null ? go.GetComponent(demoType) : null;
            var gun = go.AddComponent<LR2Firearm>();
            if (demo != null)
            {
                CopyMatchingFields(demo, gun);
                Object.DestroyImmediate(demo);
            }

            // Copy recoil/camera-shake/camera-reload assets from the full AK12 prefab if missing on the tutorial prefab.
            var fullAk = AssetDatabase.LoadAssetAtPath<GameObject>(FullAk12);
            var fullDemo = fullAk != null && demoType != null ? fullAk.GetComponent(demoType) : null;
            var so = new SerializedObject(gun);
            if (fullDemo != null && spec.id == "AK12")
            {
                var fso = new SerializedObject(fullDemo);
                foreach (var propName in new[] { "recoilData", "recoilPatternSettings", "cameraShake", "cameraReloadAnimation" })
                {
                    var dst = so.FindProperty(propName);
                    var srcProp = fso.FindProperty(propName);
                    if (dst != null && dst.objectReferenceValue == null && srcProp != null && srcProp.objectReferenceValue != null)
                        dst.objectReferenceValue = srcProp.objectReferenceValue;
                }
            }

            // Bake a SWAT-rig-compatible reload animation asset + configure Swat profile (MaskAttachHand & wall collision layerMask).
            var swatReload = UseKinemationDriver ? null : ConfigureSwatAnimationRigAndReload(); // driver: Kinemation's own reload clip
            var reloadProp = so.FindProperty("reloadClip");
            if (reloadProp != null && swatReload != null) reloadProp.objectReferenceValue = swatReload;
            if (!robot && spec.id == "Mk18" && reloadProp != null)
            {
                // Generic C_Mk18_ReloadEmpty animates IK hands in Blender Z-up (-1.97 m below rig); use clean Humanoid rifle reload clip like AK-74N
                // while Mk18_Animator.overrideController drives Mk18/Root/Mag and Mk18/Root/Bolt on the LeadRushHDRP MK18 rig.
                var humReload = AssetDatabase.LoadAssetAtPath<FPSAnimationAsset>(DemoDir + "/Animations/Weapons/AK12/AA_AK12_Reload_Empty.asset");
                if (humReload != null) reloadProp.objectReferenceValue = humReload;
            }
            var reloadAsset = reloadProp != null ? reloadProp.objectReferenceValue as FPSAnimationAsset : null;
            BakeReloadRestPose(so, reloadAsset != null ? reloadAsset.clip : null, spec.id);
            var botTracerProp = so.FindProperty("botTracerEvery");
            if (botTracerProp != null) botTracerProp.intValue = 1;
            var tacEndProp = so.FindProperty("tacticalEndAfterMagIn");
            if (tacEndProp != null) tacEndProp.floatValue = 0.025f;
            // B49: Ensure every rifle/pistol weapon uses the Humanoid FPSAnimator controller (AK74N/Mk18/FAL came from Generic demo prefabs).
            if (UseKinemationDriver && !robot)
            {
                var humCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(DemoDir + "/Animations/Locomotion/FPSAnimator_Humanoid.controller");
                var ovProp = so.FindProperty("overrideController");
                if (ovProp != null && humCtrl != null) ovProp.objectReferenceValue = humCtrl;
            }
            if (robot) ConfigureRobotFirearm(so, go);
            if (!robot && (spec.id == "AK74N" || spec.id == "Mk18"))
            {
                var sg = so.FindProperty("scopeGroups");
                if (sg != null) sg.ClearArray();
            }
            if (!robot && spec.id == "Mk18")
            {
                var ba = so.FindProperty("barrelAttachments.attachments");
                if (ba != null) ba.ClearArray();
                var ga = so.FindProperty("gripAttachments.attachments");
                if (ga != null) ga.ClearArray();
            }
            so.ApplyModifiedPropertiesWithoutUndo();

            // Muzzle + ejection port from mesh bounds (longest axis = barrel, always pointing away from rear AimPoint).
            // B136: the robot's guns carry attachments; measure the bare gun (a fitted suppressor moves the muzzle at runtime)
            var bounds = robot ? LocalBounds(go, true) : LocalBounds(go);
            int axis = bounds.size.x > bounds.size.y ? (bounds.size.x > bounds.size.z ? 0 : 2) : (bounds.size.y > bounds.size.z ? 1 : 2);
            float sign = Mathf.Abs(bounds.max[axis]) >= Mathf.Abs(bounds.min[axis]) ? 1f : -1f;
            var entity = go.GetComponent<FPSAnimatorEntity>();
            if (entity != null && robot)
            {
                // B136: the gun's own profile and aim points stay as shipped
                if (entity.defaultAimPoint == null)
                    entity.defaultAimPoint = go.GetComponentsInChildren<Transform>(true)
                        .FirstOrDefault(tf => tf.name == "AimPoint" || tf.name == "DefaultAimPoint" || tf.name == "PointAim");
                EditorUtility.SetDirty(entity);
            }
            else if (entity != null)
            {
                string profPath = spec.cls == WeaponClass.Pistol
                    ? DemoDir + "/AnimatorProfiles/AnimatorProfile_Pistol_Humanoid.asset"
                    : DemoDir + "/AnimatorProfiles/AnimatorProfile_Rifle_Humanoid.asset";
                var humProfile = AssetDatabase.LoadAssetAtPath<FPSAnimatorProfile>(profPath);
                if (humProfile != null && (entity.animatorProfile == null || !entity.animatorProfile.name.Contains("Humanoid")))
                    entity.animatorProfile = humProfile;
                TuneHumanoidCollision(humProfile, spec.cls == WeaponClass.Pistol);
                TuneHumanoidSway(humProfile);
                TuneHumanoidTurn(humProfile);
                if (spec.id == "Mk18")
                {
                    var ironAp = go.transform.Find("AimPoint_Iron");
                    if (ironAp == null)
                    {
                        ironAp = new GameObject("AimPoint_Iron").transform;
                        ironAp.SetParent(go.transform, false);
                    }
                    ironAp.localPosition = new Vector3(0f, 0.068f, -0.175f);
                    ironAp.localRotation = Quaternion.identity;
                    entity.defaultAimPoint = ironAp;
                }
                else if (spec.id == "AK74N")
                {
                    // D58: B49 hid the 1P29 scope but left the entity aiming through the hidden scope's eye point, 3.1 cm above
                    // and 1.4 cm left of the irons (user 11-18: "AK74N ADS is totally off, not looking through the iron sights").
                    // Kinemation's DefaultAimPoint marks the iron line (y 0.052); keep it, with MK18-like eye relief.
                    var ironAp = go.transform.Find("AimPoint_Iron");
                    if (ironAp == null)
                    {
                        ironAp = new GameObject("AimPoint_Iron").transform;
                        ironAp.SetParent(go.transform, false);
                    }
                    var kinemationIron = go.transform.Find("DefaultAimPoint");
                    Vector3 iron = kinemationIron != null ? kinemationIron.localPosition : new Vector3(0f, 0.052f, -0.048f);
                    ironAp.localPosition = new Vector3(iron.x, iron.y, -0.20f);
                    ironAp.localRotation = Quaternion.identity;
                    entity.defaultAimPoint = ironAp;
                }
                else if (entity.defaultAimPoint == null)
                {
                    entity.defaultAimPoint = go.GetComponentsInChildren<Transform>(true)
                        .FirstOrDefault(t => t.name == "AimPoint" || t.name == "DefaultAimPoint" || t.name == "PointAim");
                    if (spec.id == "Mk18")
                {
                    var ironAp = go.transform.Find("AimPoint_Iron");
                    if (ironAp == null)
                    {
                        ironAp = new GameObject("AimPoint_Iron").transform;
                        ironAp.SetParent(go.transform, false);
                    }
                    ironAp.localPosition = new Vector3(0f, 0.068f, -0.175f);
                    ironAp.localRotation = Quaternion.identity;
                    entity.defaultAimPoint = ironAp;
                }
                else if (entity.defaultAimPoint == null)
                    {
                        var ap = new GameObject("AimPoint").transform;
                        ap.SetParent(go.transform, false);
                        ap.localPosition = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
                        entity.defaultAimPoint = ap;
                    }
                }
                EditorUtility.SetDirty(entity);
            }
            if (entity != null && entity.defaultAimPoint != null)
            {
                Vector3 aimLoc = go.transform.InverseTransformPoint(entity.defaultAimPoint.position);
                sign = aimLoc[axis] <= bounds.center[axis] ? 1f : -1f;
            }
            Vector3 muzzlePos = bounds.center;
            muzzlePos[axis] = sign > 0 ? bounds.max[axis] : bounds.min[axis];
            muzzlePos.y = axis == 1 ? muzzlePos.y : bounds.center.y + bounds.extents.y * 0.25f;
            Vector3 barrelDir = Vector3.zero;
            barrelDir[axis] = sign;

            var muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(go.transform, false);
            muzzle.localPosition = muzzlePos;
            muzzle.localRotation = Quaternion.LookRotation(barrelDir);
            var flashPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/FX/FX_MuzzleFlash.prefab");
            var flash = flashPrefab != null ? (GameObject)PrefabUtility.InstantiatePrefab(flashPrefab, muzzle) : null;

            var port = new GameObject("EjectionPort").transform;
            port.SetParent(go.transform, false);
            Vector3 portPos = bounds.center;
            portPos[axis] = Mathf.Lerp(bounds.center[axis], muzzlePos[axis], -0.1f);
            port.localPosition = portPos + Vector3.up * bounds.extents.y * 0.3f;
            port.localRotation = Quaternion.LookRotation(barrelDir);
            var ejector = port.gameObject.AddComponent<ShellEjector>();
            ejector.ShellPrefab = def.shellPrefab;

            gun.Configure(def, muzzle, flash != null ? flash.GetComponent<MuzzleFlash>() : null, ejector);
            if (robot) AddLaserDevice(go, gun, muzzle, spec.cls == WeaponClass.Pistol); // B136
            // B242/B237: after the laser device (it is placed from the bounds-based point above), the muzzle point moves onto
            // the barrel line, so the flash, the tracer, the smoke and the heat glow start at the barrel and not under it.
            LR2WeaponFxBuilder.SeatMuzzleOnBore(go, muzzle, spec.cls == WeaponClass.Pistol, out string muzzleReport);
            Debug.Log($"[LR2] {spec.id} muzzle point: {muzzleReport}");
            EditorUtility.SetDirty(gun);
            return SavePrefab(go, PrefabDir + $"/Weapons/LR2_{spec.id}.prefab");
        }

        private static void SynthesizeSvdBody(GameObject go)
        {
            // AK74N_Scriptable.prefab provides the v4 FPSAnimatorEntity, profile, and AK-12 arm reload; swap its mesh for SVD.fbx.
            foreach (var sa in go.GetComponentsInChildren<ScopeAttachment>(true))
                if (sa != null && sa.gameObject != go) Object.DestroyImmediate(sa.gameObject);
            foreach (var tf in go.GetComponentsInChildren<Transform>(true).ToArray())
            {
                if (tf == null || tf == go.transform) continue;
                if (tf.name == "AKS-74N" || tf.name == "DefaultAimPoint" || tf.Find("AK12Rig") != null)
                    Object.DestroyImmediate(tf.gameObject);
            }
            var svdPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SvdFbxPath);
            if (svdPrefab == null)
            {
                Debug.LogError("[LR2] B235 SVD: missing mesh asset " + SvdFbxPath);
                return;
            }
            var svdBody = (GameObject)PrefabUtility.InstantiatePrefab(svdPrefab, go.transform);
            PrefabUtility.UnpackPrefabInstance(svdBody, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            svdBody.name = "SVD";
            svdBody.transform.localPosition = SvdBodyOffset;
            // SVD.fbx faces -Z in Demo/Prefabs/Generic/SVD.prefab; rotate 180 deg Y so the barrel faces +Z in weapon-root space.
            svdBody.transform.localRotation = Quaternion.Euler(0f, SvdModelYawDeg, 0f);
            svdBody.transform.localScale = Vector3.one;
            if (!svdBody.TryGetComponent(out Animator anim)) anim = svdBody.AddComponent<Animator>();   // ?? does not see Unity's missing component
            anim.runtimeAnimatorController = BuildSvdWeaponAnimatorOverride();
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        private static RuntimeAnimatorController BuildSvdWeaponAnimatorOverride()
        {
            var baseCtrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(BaseWeaponControllerPath);
            var baseReload = AssetDatabase.LoadAssetAtPath<AnimationClip>(BaseWeaponReloadClipPath);
            var svdReload = AssetDatabase.LoadAssetAtPath<AnimationClip>(SvdReloadClipPath);
            if (baseCtrl == null || baseReload == null || svdReload == null)
            {
                Debug.LogWarning("[LR2] B235 SVD: missing base weapon controller or W_SVD_ReloadEmpty clip.");
                return AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(WeaponAnimControllerPath);
            }
            var existing = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(SvdWeaponControllerOut);
            var ctrl = existing != null ? existing : new AnimatorOverrideController(baseCtrl);
            ctrl.runtimeAnimatorController = baseCtrl;
            ctrl[baseReload] = svdReload; // Keep unstretched 1.0x timeline to stay in sync with C_AK12_ReloadEmpty.
            if (existing == null)
            {
                EnsureFolder(Path.GetDirectoryName(SvdWeaponControllerOut).Replace('\\', '/'));
                AssetDatabase.CreateAsset(ctrl, SvdWeaponControllerOut);
            }
            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }

        private static void BakeReloadRestPose(SerializedObject so, AnimationClip clip, string id)
        {
            var rootProp = so.FindProperty("reloadRestPose");
            if (rootProp == null) return;
            var rest = default(ReloadMotionBridge.Rest);
            rest.gunRot = Quaternion.identity;
            rest.handLRot = Quaternion.identity;
            rest.handRRot = Quaternion.identity;

            if (clip != null)
            {
                var bindings = AnimationUtility.GetCurveBindings(clip);
                bool TrySampleBone(string path, string fallbackPath, out Vector3 pos, out Quaternion rot)
                {
                    pos = Vector3.zero;
                    rot = Quaternion.identity;
                    string matched = null;
                    foreach (var p in new[] { path, fallbackPath })
                    {
                        if (string.IsNullOrEmpty(p)) continue;
                        string leaf = p.Substring(p.LastIndexOf('/') + 1);
                        foreach (var b in bindings)
                        {
                            if (b.type == typeof(Transform) && b.path == p) { matched = b.path; break; }
                        }
                        if (matched == null)
                        {
                            foreach (var b in bindings)
                            {
                                if (b.type == typeof(Transform) && (b.path == leaf || b.path.EndsWith("/" + leaf, System.StringComparison.Ordinal)))
                                { matched = b.path; break; }
                            }
                        }
                        if (matched != null) break;
                    }
                    if (matched == null) return false;

                    bool hasPos = false, hasRot = false, hasEuler = false;
                    Vector3 euler = Vector3.zero;
                    foreach (var b in bindings)
                    {
                        if (b.type != typeof(Transform) || b.path != matched) continue;
                        var curve = AnimationUtility.GetEditorCurve(clip, b);
                        if (curve == null || curve.length == 0) continue;
                        float v = curve.Evaluate(0f);
                        switch (b.propertyName)
                        {
                            case "m_LocalPosition.x": pos.x = v; hasPos = true; break;
                            case "m_LocalPosition.y": pos.y = v; hasPos = true; break;
                            case "m_LocalPosition.z": pos.z = v; hasPos = true; break;
                            case "m_LocalRotation.x": rot.x = v; hasRot = true; break;
                            case "m_LocalRotation.y": rot.y = v; hasRot = true; break;
                            case "m_LocalRotation.z": rot.z = v; hasRot = true; break;
                            case "m_LocalRotation.w": rot.w = v; hasRot = true; break;
                            case "localEulerAnglesRaw.x": euler.x = v; hasEuler = true; break;
                            case "localEulerAnglesRaw.y": euler.y = v; hasEuler = true; break;
                            case "localEulerAnglesRaw.z": euler.z = v; hasEuler = true; break;
                        }
                    }
                    if (!hasRot && hasEuler) { rot = Quaternion.Euler(euler); hasRot = true; }
                    float magSq = rot.x * rot.x + rot.y * rot.y + rot.z * rot.z + rot.w * rot.w;
                    rot = magSq > 1e-6f ? rot.normalized : Quaternion.identity;
                    return hasPos || hasRot;
                }

                bool gOk = TrySampleBone("Skeleton/ik_hand_gun", "Skeleton/WeaponBone", out rest.gunPos, out rest.gunRot);
                bool lOk = TrySampleBone("Skeleton/IK_Hand_Left", null, out rest.handLPos, out rest.handLRot);
                bool rOk = TrySampleBone("Skeleton/IK_Hand_Right", null, out rest.handRPos, out rest.handRRot);
                rest.valid = gOk && lOk && rOk;
                if (rest.valid)
                    Debug.Log($"[LR2] Baked reload rest pose for {id} ({clip.name}): gunPos={rest.gunPos:F3} gunRot={rest.gunRot.eulerAngles:F1}");
                else
                    Debug.LogWarning($"[LR2] Incomplete reload rest pose for {id} ({clip.name}): gun={gOk} L={lOk} R={rOk}");
            }

            rootProp.FindPropertyRelative("valid").boolValue = rest.valid;
            rootProp.FindPropertyRelative("gunPos").vector3Value = rest.gunPos;
            rootProp.FindPropertyRelative("gunRot").quaternionValue = rest.gunRot;
            rootProp.FindPropertyRelative("handLPos").vector3Value = rest.handLPos;
            rootProp.FindPropertyRelative("handLRot").quaternionValue = rest.handLRot;
            rootProp.FindPropertyRelative("handRPos").vector3Value = rest.handRPos;
            rootProp.FindPropertyRelative("handRRot").quaternionValue = rest.handRRot;
        }

        // ------------------------------------------------------------------ textured AK-12 PBR materials (object-space triplanar)
        private static void ApplyWeaponMaterials(GameObject weaponGo)
        {
            const string leartesTex = "Assets/LeartesStudios/AbandonedFactory/HDRP/Art/Textures";
            const string matOut = "Assets/LR2/Materials/Weapons";
            EnsureFolder(matOut + "/Masks");

            var steelBc = AssetDatabase.LoadAssetAtPath<Texture2D>($"{leartesTex}/Steel/T_Steel_BC.TGA");
            var steelN = AssetDatabase.LoadAssetAtPath<Texture2D>($"{leartesTex}/Steel/T_Steel_N.TGA");
            var steelOrm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{leartesTex}/Steel/T_Steel_ORM.TGA");

            var milledBc = AssetDatabase.LoadAssetAtPath<Texture2D>($"{leartesTex}/Tilemetal/Mid/T_MetalplaneMid_BC.TGA");
            var milledN = AssetDatabase.LoadAssetAtPath<Texture2D>($"{leartesTex}/Tilemetal/Mid/T_MetalplaneMid_N.TGA");
            var milledOrm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{leartesTex}/Tilemetal/Mid/T_MetalplaneMid_ORM.TGA");

            var polyBc = AssetDatabase.LoadAssetAtPath<Texture2D>($"{leartesTex}/Asphalt2/T_Asphalt2_BC.TGA");
            var polyN = AssetDatabase.LoadAssetAtPath<Texture2D>($"{leartesTex}/Asphalt2/T_Asphalt2_N.TGA");
            var polyArd = AssetDatabase.LoadAssetAtPath<Texture2D>($"{leartesTex}/Asphalt2/T_Asphalt2_ARD.TGA");

            var matReceiver = WeaponTexMat($"{matOut}/M_AK12_Receiver.mat", steelBc, steelN,
                WeaponMaskMap(steelOrm, false, $"{matOut}/Masks/T_Steel_Mask.png"),
                new Color(0.58f, 0.62f, 0.66f), 0.42f, 0.68f, 0.38f, 0.64f, 0.85f, 3.5f);
            var matMilled = WeaponTexMat($"{matOut}/M_AK12_Milled.mat", milledBc ?? steelBc, milledN ?? steelN,
                WeaponMaskMap(milledOrm ?? steelOrm, false, $"{matOut}/Masks/T_Milled_Mask.png"),
                new Color(0.72f, 0.75f, 0.78f), 0.50f, 0.76f, 0.42f, 0.70f, 0.80f, 3.5f);
            var polyMask = WeaponMaskMap(steelOrm ?? polyArd, steelOrm == null, $"{matOut}/Masks/T_Polymer_Mask.png");
            var matPolymer = WeaponTexMat($"{matOut}/M_AK12_Polymer.mat", steelBc ?? polyBc, steelN ?? polyN, polyMask,
                new Color(0.36f, 0.38f, 0.40f), 0.04f, 0.12f, 0.26f, 0.44f, 0.30f, 2.5f);
            var matPolyMag = WeaponTexMat($"{matOut}/M_AK12_PolymerMag.mat", steelBc ?? polyBc, steelN ?? polyN, polyMask,
                new Color(0.42f, 0.40f, 0.38f), 0.04f, 0.14f, 0.28f, 0.46f, 0.30f, 2.5f);
            var matWindow = SaveMaterial(NewLit(new Color(0.32f, 0.25f, 0.16f), 0.78f, 0.20f), $"{matOut}/M_AK12_MagWindow.mat");
            var matFollower = SaveMaterial(NewLit(new Color(0.85f, 0.22f, 0.08f), 0.55f, 0.25f), $"{matOut}/M_AK12_Follower.mat");

            foreach (var r in weaponGo.GetComponentsInChildren<Renderer>(true))
            {
                bool isOptic = false;
                for (Transform t = r.transform; t != null && t != weaponGo.transform; t = t.parent)
                {
                    string tn = t.name.ToLowerInvariant();
                    if (tn.Contains("holosight") || tn.Contains("scope") || tn.Contains("optic") || tn.Contains("reticle") || tn.Contains("glass") || tn.Contains("lens"))
                    {
                        isOptic = true;
                        break;
                    }
                }
                if (isOptic) continue;

                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    string n = mats[i].name.ToLowerInvariant();
                    if (n.Contains("sight") || n.Contains("holo") || n.Contains("reticle") || n.Contains("lens") || n.Contains("brass") || n.Contains("bullet") || n.Contains("primer"))
                        continue;
                    Material rep = (n.Contains("milled") || n.Contains("metal bright")) ? matMilled
                        : (n.Contains("finish") || n.Contains("metal dark") || n.Contains("metal")) ? matReceiver
                        : n.Contains("follower") ? matFollower
                        : n.Contains("translucent") ? matWindow
                        : n.Contains("mag") ? matPolyMag
                        : (n.Contains("polymer") || n.Contains("plastic")) ? matPolymer
                        : null;
                    if (rep != null)
                    {
                        mats[i] = rep;
                        changed = true;
                    }
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        /// <summary>
        /// The AK-74N's handguard and stock keep the flat orange of the model file ("wood", "bakelite"), which looks like
        /// painted plastic. They get lacquered laminate and dark bakelite instead. Only those two names are touched, so this can
        /// run again on finished prefabs.
        /// </summary>
        public static void RefreshWoodMaterials()
        {
            const string matOut = "Assets/LR2/Materials/Weapons";
            var grain = WoodGrainTexture("Assets/LR2/Generated/T_WeaponWood.png");
            Material Make(string name, Color tint, float smooth, float scale)
            {
                var m = new Material(HdrpLitShader);
                m.SetColor("_BaseColor", tint);
                m.SetTexture("_BaseColorMap", grain);
                m.SetFloat("_Metallic", 0f);
                m.SetFloat("_Smoothness", smooth);
                m.SetFloat("_UVBase", 5f);                  // triplanar, locked to the gun like the other weapon materials
                m.SetFloat("_ObjectSpaceUVMapping", 1f);
                m.SetFloat("_TexWorldScale", scale);
                HDMaterial.ValidateMaterial(m);
                return SaveMaterial(m, $"{matOut}/{name}.mat");
            }
            var wood = Make("M_Weapon_Wood", new Color(0.46f, 0.245f, 0.125f), 0.52f, 5f);
            var bakelite = Make("M_Weapon_Bakelite", new Color(0.33f, 0.125f, 0.07f), 0.60f, 9f);
            foreach (string id in new[] { "Mk18", "AK12", "AK74N", "FAL", "SVD", "Mk23" })
            {
                string path = $"{PrefabDir}/Weapons/LR2_{id}.prefab";
                var root = PrefabUtility.LoadPrefabContents(path);
                if (root == null) continue;
                var names = new List<string>();
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials;
                    bool changed = false;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        string n = mats[i] != null ? mats[i].name.ToLowerInvariant() : "";
                        var rep = n.Contains("wood") ? wood : n.Contains("bakelite") ? bakelite : null;
                        if (rep == null || mats[i] == rep) continue;
                        names.Add($"{r.name}:{mats[i].name}");
                        mats[i] = rep;
                        changed = true;
                    }
                    if (changed) r.sharedMaterials = mats;
                }
                // LR2Firearm keeps the materials of the iron-sight and the scoped body and puts them on when the sight changes.
                var gun = root.GetComponent<LR2Firearm>();
                if (gun != null)
                {
                    var so = new SerializedObject(gun);
                    for (var p = so.GetIterator(); p.Next(true);)
                    {
                        if (p.propertyType != SerializedPropertyType.ObjectReference || !(p.objectReferenceValue is Material m)) continue;
                        string n = m.name.ToLowerInvariant();
                        var rep = n.Contains("wood") ? wood : n.Contains("bakelite") ? bakelite : null;
                        if (rep == null || m == rep) continue;
                        names.Add($"{p.propertyPath}:{m.name}");
                        p.objectReferenceValue = rep;
                    }
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                if (names.Count > 0)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    Debug.Log($"[LR2] wood and bakelite on {id}: {string.Join(", ", names)}");
                }
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>A tiling grey-brown grain: long soft streaks with a few darker lines. The material's tint gives the colour.</summary>
        private static Texture2D WoodGrainTexture(string path)
        {
            const int S = 512;
            float Tiled(float u, float v, float fu, float fv, float seed)
            {
                // two periodic copies blended so that the edges meet
                float a = Mathf.PerlinNoise(seed + u * fu, seed + v * fv), b = Mathf.PerlinNoise(seed + (u - 1f) * fu + 97f, seed + v * fv);
                float c = Mathf.PerlinNoise(seed + u * fu, seed + (v - 1f) * fv + 53f), d = Mathf.PerlinNoise(seed + (u - 1f) * fu + 97f, seed + (v - 1f) * fv + 53f);
                float bu = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.75f, 1f, u)), bv = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.75f, 1f, v));
                return Mathf.Lerp(Mathf.Lerp(a, b, bu), Mathf.Lerp(c, d, bu), bv);
            }
            var tex = new Texture2D(S, S, TextureFormat.RGB24, true);
            var px = new Color[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = (x + 0.5f) / S, v = (y + 0.5f) / S;
                    float broad = Tiled(u, v, 3f, 7f, 11.3f), streak = Tiled(u, v, 7f, 70f, 31.7f), fine = Tiled(u, v, 40f, 190f, 71.9f);
                    float dark = Mathf.SmoothStep(0.62f, 0.78f, Tiled(u, v, 4f, 34f, 5.1f));
                    float g = 0.80f + (broad - 0.5f) * 0.34f + (streak - 0.5f) * 0.30f + (fine - 0.5f) * 0.16f - dark * 0.22f;
                    px[y * S + x] = new Color(g, g * Mathf.Lerp(0.93f, 1f, broad), g * Mathf.Lerp(0.84f, 0.98f, broad));
                }
            tex.SetPixels(px);
            tex.Apply();
            EnsureFolder("Assets/LR2/Generated");
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material WeaponTexMat(string path, Texture2D bc, Texture2D norm, Texture2D mask, Color tint,
            float metalMin, float metalMax, float smoothMin, float smoothMax, float normScale, float triScale)
        {
            var m = new Material(HdrpLitShader);
            m.SetColor("_BaseColor", tint);
            if (bc != null) m.SetTexture("_BaseColorMap", bc);
            if (norm != null)
            {
                m.SetTexture("_NormalMap", norm);
                m.SetFloat("_NormalScale", normScale);
            }
            if (mask != null)
            {
                m.SetTexture("_MaskMap", mask);
                m.SetFloat("_MetallicRemapMin", metalMin);
                m.SetFloat("_MetallicRemapMax", metalMax);
                m.SetFloat("_AORemapMin", 0.2f);
                m.SetFloat("_AORemapMax", 1f);
                m.SetFloat("_SmoothnessRemapMin", smoothMin);
                m.SetFloat("_SmoothnessRemapMax", smoothMax);
            }
            else
            {
                m.SetFloat("_Metallic", (metalMin + metalMax) * 0.5f);
                m.SetFloat("_Smoothness", (smoothMin + smoothMax) * 0.5f);
            }
            m.SetFloat("_UVBase", 5f); // Triplanar
            m.SetFloat("_ObjectSpaceUVMapping", 1f); // Locked to weapon local space so grain never swims in first person
            m.SetFloat("_TexWorldScale", triScale);
            HDMaterial.ValidateMaterial(m);
            return SaveMaterial(m, path);
        }

        private static Texture2D WeaponMaskMap(Texture2D src, bool ard, string outPath)
        {
            if (src == null) return null;
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
            if (existing != null) return existing;
            int w = Mathf.Min(src.width, 512), h = Mathf.Min(src.height, 512);
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(src, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var read = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
            read.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            read.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            var px = read.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                px[i] = new Color32(ard ? (byte)0 : c.b, c.r, ard ? c.b : (byte)0, (byte)(255 - c.g));
            }
            read.SetPixels32(px);
            read.Apply();
            EnsureFolder(Path.GetDirectoryName(outPath).Replace('\\', '/'));
            File.WriteAllBytes(outPath, read.EncodeToPNG());
            Object.DestroyImmediate(read);
            AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(outPath);
            if (imp != null)
            {
                imp.sRGBTexture = false;
                imp.mipmapEnabled = true;
                imp.wrapMode = TextureWrapMode.Repeat;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
        }

        // ------------------------------------------------------------------ SWAT rig reload baking & AnimatorProfile setup
        private static FPSAnimationAsset ConfigureSwatAnimationRigAndReload()
        {
            // Compute exact pistol-grip delta between AA_Swat_Rifle_Idle's RightHand and the AK-12 pistol grip mesh.
            Vector3 handGripShift = new Vector3(-0.012f, -0.042f, -0.095f);
            Quaternion handGripRot = Quaternion.Euler(-8f, 12f, -14f);
            CalibrateRightHandPistolGrip(ref handGripShift, ref handGripRot);

            // 1. Update Swat AnimatorProfile sub-assets for AttachHand reload masking, right-hand pistol grip & collision layers
            var profileSubs = AssetDatabase.LoadAllAssetsAtPath(SwatProfilePath);
            if (profileSubs != null)
            {
                foreach (var sub in profileSubs)
                {
                    if (sub is CollisionLayerSettings colLayer)
                    {
                        colLayer.layerMask = LR2Layers.EnvironmentMask;
                        colLayer.barrelLength = 0.45f;
                        colLayer.rayStartOffset = 0.12f;
                        colLayer.smoothingSpeed = 10f;
                        colLayer.useSecondaryPose = false;
                        colLayer.primaryPose = new KTransform(new Vector3(0.04f, 0.08f, -0.04f), Quaternion.Euler(-22f, -18f, 10f));
                        EditorUtility.SetDirty(colLayer);
                    }
                    else if (sub is AttachHandLayerSettings attachLayer)
                    {
                        attachLayer.overridePoseWeight = 1f;
                        attachLayer.curveBlending = new List<CurveBlend>
                        {
                            new CurveBlend
                            {
                                name = "MaskAttachHand",
                                mode = ECurveBlendMode.Mask,
                                clampMin = 0f,
                                source = ECurveSource.Playables
                            }
                        };
                        EditorUtility.SetDirty(attachLayer);
                    }
                    else if (sub is PoseSamplerLayerSettings poseLayer)
                    {
                        poseLayer.defaultWeaponPose = new KTransform(new Vector3(0.165f, 1.431f, 0.494f), Quaternion.identity);
                        poseLayer.overwriteRoot = true;
                        poseLayer.overwriteWeaponBone = true;
                        EditorUtility.SetDirty(poseLayer);
                    }
                    else if (sub is ViewLayerSettings viewLayer)
                    {
                        viewLayer.ikHandGun.pose = new KTransform(new Vector3(0.028f, 0.046f, -0.045f), Quaternion.identity);
                        viewLayer.ikHandRight = new KPose
                        {
                            element = new KRigElement(47, "IK RightHand"),
                            pose = new KTransform(handGripShift, handGripRot),
                            space = ESpaceType.ParentBoneSpace,
                            modifyMode = EModifyMode.Add
                        };
                        EditorUtility.SetDirty(viewLayer);
                    }
                }
            }

            // 2. Build SWAT upper-body AvatarMask including WeaponBone
            var swatMask = BuildSwatUpperBodyMask();

            // 3. Bake SWAT-compatible reload clip & FPSAnimationAsset
            var reloadClip = BuildSwatReloadClip();
            var demoAsset = AssetDatabase.LoadAssetAtPath<FPSAnimationAsset>(DemoReloadAssetPath);
            var swatRig = AssetDatabase.LoadAssetAtPath<KRig>(SwatRigPath);
            string assetPath = DataDir + "/Weapons/AA_LR2_AK12_Reload_Swat.asset";
            FPSAnimationAsset animAsset;
            if (demoAsset != null) animAsset = SaveAsset(Object.Instantiate(demoAsset), assetPath);
            else animAsset = LoadOrCreate<FPSAnimationAsset>(assetPath);

            animAsset.rigAsset = swatRig;
            if (reloadClip != null) animAsset.clip = reloadClip;
            if (swatMask != null) animAsset.mask = swatMask;
            animAsset.isAdditive = false;
            // Drive left-hand detach smoothly over the full ~2.45s procedural magazine swap & charging handle sequence.
            if (animAsset.curves == null) animAsset.curves = new List<AnimCurve>();
            animAsset.curves.RemoveAll(c => c.name == "WeaponBoneWeight" || c.name == "MaskAttachHand");
            animAsset.curves.Add(new AnimCurve
            {
                name = "MaskAttachHand",
                curve = new AnimationCurve(
                    new Keyframe(0.00f, 0f),
                    new Keyframe(0.05f, 1f),
                    new Keyframe(0.82f, 1f),
                    new Keyframe(0.95f, 0f),
                    new Keyframe(1.00f, 0f))
            });
            EditorUtility.SetDirty(animAsset);
            return animAsset;
        }

        /// <summary>
        /// D59: wall/obstacle tuck for the humanoid Kinemation profiles LR2 links (the SWAT-profile tuning in
        /// ConfigureSwatAnimationRigAndReload is unused with the Kinemation driver). The demo rifle pose raises the muzzle
        /// 85 degrees, which swung the rifle across the view at every wall once D57 stopped walking from masking the layer
        /// (C21: 73 degrees "pressed into the wall"); the demo pistol raycast layer 6, which LR2 never uses, so it ignored walls.
        /// A COD-like tuck instead: muzzle up and slightly in, pulled back a few centimetres.
        /// </summary>
        /// <summary>
        /// D60: materials for effects that are built at runtime (fire hazards, atmosphere mist, barrel smoke, muzzle heat and
        /// heat haze), saved under Resources so player builds keep them. See LR2FxLibrary for why runtime-made HDRP/Unlit
        /// transparent materials turned into opaque boxes in builds. Uses the Unity Particle Pack flipbooks when installed.
        /// </summary>
        private static void BuildRuntimeFxLibrary(Texture2D sparkTex, Texture2D softDot, Texture2D puff)
        {
            const string res = "Assets/LR2/Resources/LR2/FX";
            const string pack = "Assets/UnityTechnologies/ParticlePack/EffectExamples";
            var flameSheet = AssetDatabase.LoadAssetAtPath<Texture2D>(pack + "/Fire & Explosion Effects/Textures/Explosion.tif");
            var steamSheet = AssetDatabase.LoadAssetAtPath<Texture2D>(pack + "/Smoke & Steam Effects/Textures/smokeysteam.tif");
            // B87: the Particle Pack smoke sheet is RGB on black but Unity imports it without alpha. Use the shader's
            // luminance-to-alpha mode on blended smoke materials so the black card background stays transparent.
            Texture2D smokeTex = steamSheet != null ? steamSheet : puff;
            Vector2Int smokeTiles = steamSheet != null ? new Vector2Int(8, 8) : Vector2Int.one;

            Material SoftSmoke(Texture2D texture)
            {
                var material = NewParticle(texture, Color.white, 1f, false);
                if (material.HasProperty("_LuminanceToAlpha")) material.SetFloat("_LuminanceToAlpha", 1f);
                // Smoke flipbook cells overlap; cap each sheet's alpha so the stack reads as a soft plume, not a solid card.
                if (material.HasProperty("_LuminanceAlphaScale")) material.SetFloat("_LuminanceAlphaScale", 0.25f);
                return material;
            }

            var lib = LoadOrCreate<LR2FxLibrary>("Assets/LR2/Resources/LR2/FXLibrary.asset");
            lib.fire = SaveMaterial(NewParticle(flameSheet != null ? flameSheet : sparkTex, new Color(1f, 0.7f, 0.42f),
                flameSheet != null ? 2.4f : 2.6f, true), res + "/M_FX_Fire.mat"); // 2.4: luminance alpha dims the mid-tones
            if (lib.fire != null && lib.fire.HasProperty("_Cover"))
            {
                // B263: flames hide part of what is behind them, otherwise their thin tips are pink in front of the sky
                lib.fire.SetFloat("_Cover", 4.5f);
                lib.fire.SetFloat("_SrcBlend", 1f);
                lib.fire.SetFloat("_DstBlend", 10f);
                EditorUtility.SetDirty(lib.fire);
            }
            lib.fireTiles = flameSheet != null ? new Vector2Int(6, 6) : Vector2Int.one;
            lib.smoke = SaveMaterial(SoftSmoke(smokeTex), res + "/M_FX_Smoke.mat");
            lib.smokeTiles = smokeTiles;
            lib.embers = SaveMaterial(NewParticle(sparkTex, new Color(1f, 0.72f, 0.38f), 3.2f, true), res + "/M_FX_Spark.mat");
            lib.mist = SaveMaterial(SoftSmoke(smokeTex), res + "/M_FX_Mist.mat");
            lib.mistTiles = smokeTiles;
            lib.barrelSmoke = SaveMaterial(SoftSmoke(smokeTex), res + "/M_FX_BarrelSmoke.mat");
            lib.barrelSmokeTiles = smokeTiles;
            lib.muzzleHeat = SaveMaterial(NewParticle(softDot, new Color(1f, 0.12f, 0.015f, 0.2f), 1f, true), res + "/M_FX_MuzzleHeat.mat");
            lib.fireGlow = SaveMaterial(NewParticle(softDot, Color.white, 1.35f, true), res + "/M_FX_FireGlow.mat");
            // B87 soft particles: fade near geometry so flames and smoke do not cut hard lines into barrels and walls
            foreach (var (pm, soft) in new[] { (lib.fire, 0.18f), (lib.smoke, 0.45f), (lib.embers, 0.05f), (lib.fireGlow, 0.35f), (lib.mist, 0.8f), (lib.barrelSmoke, 0.06f) })
                if (pm != null && pm.HasProperty("_SoftFade")) { pm.SetFloat("_SoftFade", soft); EditorUtility.SetDirty(pm); }

            // B100 (user 11-19 00:13: the CTF zone effect "is HORRIBLE. use something sharp, that adheres to the ground, not just
            // floats above holes"): crisp ring textures drawn as HDRP decals, so the marking lies on the ground it is projected on
            lib.zoneRingOuter = SaveMaterial(NewZoneDecal(ZoneRingTexture(res + "/T_ZoneRingOuter", 2048, 0.950f, 0.985f, 60, 0.6f, 0.11f)),
                res + "/M_FX_ZoneRingOuter.mat");
            lib.zoneRingCore = SaveMaterial(NewZoneDecal(ZoneRingTexture(res + "/T_ZoneRingCore", 1024, 0.885f, 0.975f, 0, 1f, 0.18f)),
                res + "/M_FX_ZoneRingCore.mat");

            // HDRP distortion-only template: the heat haze needs HDRP's distortion pass, so it stays on HDRP/Unlit, but as a
            // validated asset its shader variant is part of the build
            // B242: the heat shimmer template. LR2/HeatShimmer bends the picture and is zero at the quad edges; the HDRP/Unlit
            // distortion material it replaces only blurred a rectangle (run b242_fx1). This asset keeps the shader in a build.
            var shimmer = Shader.Find(LR2.FX.HeatHazeEmitter.ShaderName);
            if (shimmer != null)
                lib.heatHaze = SaveMaterial(new Material(shimmer), res + "/M_FX_HeatHaze.mat");
            else
                Debug.LogError("[LR2ContentBuilder] Shader LR2/HeatShimmer not found: no heat shimmer over barrels and fires.");
            LR2WeaponFxBuilder.FillLibrary(lib); // B242: lit smoke, barrel glow tube, gun charm
            BuildLightningScorch(lib);           // B289
            BuildBlastMarks(lib);                // B220
            BuildCloth(lib);                     // B326
            EditorUtility.SetDirty(lib);
            Debug.Log($"[LR2] Runtime FX library: fire={(flameSheet != null ? "ParticlePack flipbook 6x6" : "spark texture")} " +
                      $"smoke={(steamSheet != null ? "ParticlePack steam flipbook 8x8" : "LR2 puff")}");
        }

        private static void TuneHumanoidCollision(FPSAnimatorProfile profile, bool pistol)
        {
            if (profile == null) return;
            foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(profile)))
            {
                if (!(sub is CollisionLayerSettings col)) continue;
                col.layerMask = LR2Layers.EnvironmentMask;
                col.useSecondaryPose = false;
                col.targetSpace = ESpaceType.BoneSpace;
                col.smoothingSpeed = 10f;
                if (pistol)
                {
                    col.rayStartOffset = 0.05f;
                    col.barrelLength = 0.32f;
                    col.primaryPose = new KTransform(new Vector3(0f, 0.03f, -0.07f), Quaternion.Euler(-20f, -6f, 0f));
                }
                else
                {
                    col.rayStartOffset = 0.12f;
                    col.barrelLength = 0.5f;
                    col.primaryPose = new KTransform(new Vector3(0.02f, 0.035f, -0.06f), Quaternion.Euler(-25f, -12f, 8f));
                }
                // Kinemation's CollisionLayerJob ignores useSecondaryPose and takes the secondary pose whenever the mouse pitch
                // input is above zero; the demo rifle's secondary is a 90-degree yaw (C23: the rifle lay sideways across the
                // view at 74 degrees against a wall) and the pistol's drops it 20 cm. One tuck for both.
                col.secondaryPose = col.primaryPose;
                // B125 (user 11-19: "it's happening during ADS, when I hit other obstacles"; reproduced by -lr2AdsWallCheck:
                // pressed into a wall in ADS the full tuck swung the rifle 23 deg off the sight line, top rail in view). The tuck
                // pivots about the weapon bone, which sits at the eye in ADS, so the whole gun crosses the view. Keep the existing
                // FullBodyWeight mask and add the ADS weight, like the sway layer: at full ADS 12 % of the tuck is left (about
                // 3 deg and 7 mm), so the sights stay on target and the barrel just meets the wall.
                var blends = new List<CurveBlend>();
                if (col.curveBlending != null)
                    foreach (var b in col.curveBlending)
                        if (b.name != FPSANames.AimingWeight) blends.Add(b);
                blends.Add(new CurveBlend { name = FPSANames.AimingWeight, mode = ECurveBlendMode.Mask, clampMin = 0.12f, source = ECurveSource.Input });
                col.curveBlending = blends;
                EditorUtility.SetDirty(col);
            }
        }

        /// <summary>
        /// B117 (user 11-19 "can the turn in place animation be faster and more seemless?"). Kinemation's turn layer let the
        /// upper body twist 90 deg before the feet reacted, then unwound the counter-rotation over 1 s (turnSpeed 1) on an
        /// ease-in-out curve: a long lag, then a slow shuffle. Now the feet follow at 50 deg and catch up in about 0.45 s on an
        /// ease-out curve (quick start, soft landing). The turn clips speed up to match (<see cref="ConfigureFastTurns"/>).
        /// Idempotent: safe on every build.
        /// </summary>
        private static void TuneHumanoidTurn(FPSAnimatorProfile profile)
        {
            if (profile == null) return;
            int n = 0;
            foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(profile)))
            {
                if (!(sub is TurnLayerSettings turn)) continue;
                // reverted to Kinemation's values (user 11-19: severe animation bugs in AI vs AI; remove anything forced)
                turn.angleThreshold = 90f;
                turn.turnSpeed = 1f;
                turn.turnCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
                EditorUtility.SetDirty(turn);
                n++;
            }
            Debug.Log($"[LR2] B117 turn in place: {n} turn layer(s) in {profile.name} at Kinemation defaults (90 deg, speed 1, ease-in-out)");
        }

        /// <summary>B117: the TurnLeft/TurnRight clips of the driver controller play at 1.7x, blend in over 0.08 s and out over at most 0.15 s.</summary>
        private static void ConfigureFastTurns(UnityEditor.Animations.AnimatorController ctrl)
        {
            int states = 0, entries = 0;
            static bool IsTurn(UnityEditor.Animations.AnimatorStateTransition t) =>
                t.conditions.Any(c => c.parameter == "TurnLeft" || c.parameter == "TurnRight");
            void Walk(UnityEditor.Animations.AnimatorStateMachine sm, bool inTurn)
            {
                foreach (var cs in sm.states)
                {
                    if (inTurn)
                    {
                        cs.state.speed = 1f;
                        states++;

                    }
                    foreach (var t in cs.state.transitions)
                        if (IsTurn(t)) { t.duration = 0.12f; entries++; }
                }
                foreach (var t in sm.anyStateTransitions)
                    if (IsTurn(t)) { t.duration = 0.12f; entries++; }
                foreach (var sub in sm.stateMachines) Walk(sub.stateMachine, inTurn || sub.stateMachine.name.StartsWith("Turn"));
            }
            foreach (var layer in ctrl.layers)
                if (layer.name == "TurnInPlace") Walk(layer.stateMachine, false);
            Debug.Log($"[LR2] B117 turn in place: {states} turn clip state(s) at 1x, {entries} turn entries at 0.12 s (reverted from B117)");
        }

        private const string SwayTunedLabel = "LR2SwayTuned";

        private static void TuneHumanoidSway(FPSAnimatorProfile profile)
        {
            if (profile == null) return;
            // B135 (user 11-20: "this is how we can modify the sway of ads"): the defaults below go in once (a fresh
            // Kinemation import has no label); after that the Sway layer is the developer's to edit in Kinemation's
            // profile inspector (Edit Layer), and rebuilds leave it alone instead of resetting it.
            var labels = new List<string>(AssetDatabase.GetLabels(profile));
            if (labels.Contains(SwayTunedLabel)) return;
            labels.Add(SwayTunedLabel);
            AssetDatabase.SetLabels(profile, labels.ToArray());
            foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(profile)))
            {
                if (!(sub is SwayLayerSettings sway)) continue;

                // B91: Kinemation's sway runs on the weapon bone. Mask it down smoothly with the actual ADS input,
                // and cut its vertical position spring response so the rifle keeps its authored sight alignment.
                sway.curveBlending = new List<CurveBlend>
                {
                    new CurveBlend
                    {
                        name = FPSANames.AimingWeight,
                        mode = ECurveBlendMode.Mask,
                        clampMin = 0.22f,
                        source = ECurveSource.Input
                    }
                };

                var movePosition = sway.moveSwayPositionSpring;
                movePosition.scale.y = -0.15f;
                sway.moveSwayPositionSpring = movePosition;

                var aimPosition = sway.aimSwayPositionSpring;
                aimPosition.scale.y = -0.12f;
                sway.aimSwayPositionSpring = aimPosition;

                EditorUtility.SetDirty(sway);
            }
        }

        private static void CalibrateRightHandPistolGrip(ref Vector3 shiftLocal, ref Quaternion rotOffset)
        {
            var swatPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SwatPrefab);
            var idleAsset = AssetDatabase.LoadAssetAtPath<FPSAnimationAsset>(
                DemoDir + "/Tutorials/Tutorial #1 - Basic Setup/Swat_FPSAnimator/AA_Swat_Rifle_Idle.asset");
            var akPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/Weapons/LR2_AK12.prefab")
                           ?? AssetDatabase.LoadAssetAtPath<GameObject>(SwatAk12);
            if (swatPrefab == null || idleAsset == null || idleAsset.clip == null || akPrefab == null) return;

            GameObject swatGo = null, akGo = null;
            try
            {
                swatGo = (GameObject)PrefabUtility.InstantiatePrefab(swatPrefab);
                akGo = (GameObject)PrefabUtility.InstantiatePrefab(akPrefab);
                swatGo.hideFlags = HideFlags.HideAndDontSave;
                akGo.hideFlags = HideFlags.HideAndDontSave;
                swatGo.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

                var anim = swatGo.GetComponent<Animator>();
                if (anim == null || !anim.isHuman) return;
                idleAsset.clip.SampleAnimation(swatGo, 0f);

                Transform rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
                Transform rMid = anim.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
                if (rHand == null) return;
                Vector3 palmOffsetFromWrist = rMid != null ? (rMid.position - rHand.position) * 0.5f : rHand.up * 0.04f;

                // Place AK-12 at PoseSampler's defaultWeaponPose + ViewLayer ikHandGun.
                Vector3 wepCompPos = new Vector3(0.165f, 1.431f, 0.494f);
                akGo.transform.SetPositionAndRotation(wepCompPos, Quaternion.identity);

                // Scan AK-12 vertices in weapon local space to find the pistol grip core below the trigger guard & behind magwell.
                var smr = akGo.GetComponentInChildren<SkinnedMeshRenderer>(true);
                Vector3 gripLocal = new Vector3(0.01f, -0.095f, -0.135f);
                if (smr != null && smr.sharedMesh != null)
                {
                    var baked = new Mesh();
                    smr.BakeMesh(baked);
                    var verts = baked.vertices;
                    Vector3 sum = Vector3.zero;
                    int cnt = 0;
                    for (int i = 0; i < verts.Length; i++)
                    {
                        Vector3 worldV = smr.transform.TransformPoint(verts[i]);
                        Vector3 lv = akGo.transform.InverseTransformPoint(worldV);
                        if (Mathf.Abs(lv.x) < 0.04f && lv.y > -0.145f && lv.y < -0.055f && lv.z > -0.205f && lv.z < -0.075f)
                        {
                            sum += lv;
                            cnt++;
                        }
                    }
                    Object.DestroyImmediate(baked);
                    if (cnt > 12) gripLocal = sum / cnt;
                }

                // Target wrist position places the palm center slightly right/down of the pistol grip centerline.
                Vector3 targetWristWorld = akGo.transform.TransformPoint(gripLocal) + new Vector3(0.016f, -0.008f, -0.018f) - palmOffsetFromWrist;
                Vector3 rawDelta = akGo.transform.InverseTransformVector(targetWristWorld - rHand.position);
                // Clamp delta within safe anatomical reach around PoseSampler's idle hand pose.
                shiftLocal = new Vector3(
                    Mathf.Clamp(rawDelta.x, -0.045f, 0.035f),
                    Mathf.Clamp(rawDelta.y, -0.075f, 0.030f),
                    Mathf.Clamp(rawDelta.z, -0.140f, 0.040f));
                rotOffset = Quaternion.Euler(-6f, 10f, -10f);

                File.WriteAllText("Library/LR2_GripCalibration.txt",
                    $"rHandInWep={akGo.transform.InverseTransformPoint(rHand.position):F4} gripLocal={gripLocal:F4} rawDelta={rawDelta:F4} appliedShift={shiftLocal:F4}\n");
            }
            finally
            {
                if (swatGo != null) Object.DestroyImmediate(swatGo);
                if (akGo != null) Object.DestroyImmediate(akGo);
            }
        }

        private static AvatarMask BuildSwatUpperBodyMask()
        {
            var srcMask = AssetDatabase.LoadAssetAtPath<AvatarMask>(SwatMaskPath);
            if (srcMask == null) return null;

            static void EnableWeaponBoneOnMask(AvatarMask m)
            {
                for (int i = 0; i < m.transformCount; i++)
                {
                    if (m.GetTransformPath(i) == "mixamorig:Hips/WeaponBone")
                    {
                        m.SetTransformActive(i, true);
                        return;
                    }
                }
                int idx = m.transformCount;
                m.transformCount = idx + 1;
                m.SetTransformPath(idx, "mixamorig:Hips/WeaponBone");
                m.SetTransformActive(idx, true);
            }

            EnableWeaponBoneOnMask(srcMask);
            EditorUtility.SetDirty(srcMask);

            var mask = Object.Instantiate(srcMask);
            EnableWeaponBoneOnMask(mask);
            return SaveAsset(mask, DataDir + "/Weapons/LR2_Swat_UpperBody.mask");
        }

        private static AnimationClip BuildSwatReloadClip()
        {
            var srcClip = AssetDatabase.LoadAssetAtPath<AnimationClip>(HumanoidReloadClip);
            var idleAsset = AssetDatabase.LoadAssetAtPath<FPSAnimationAsset>(
                DemoDir + "/Tutorials/Tutorial #1 - Basic Setup/Swat_FPSAnimator/AA_Swat_Rifle_Idle.asset");
            var humPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HumanoidPrefab);
            var swatPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SwatPrefab);
            if (srcClip == null || humPrefab == null || swatPrefab == null)
            {
                Debug.LogWarning("[LR2] Could not bake Swat reload clip (missing source asset).");
                return null;
            }

            GameObject humGo = null, swatGo = null;
            try
            {
                humGo = (GameObject)PrefabUtility.InstantiatePrefab(humPrefab);
                swatGo = (GameObject)PrefabUtility.InstantiatePrefab(swatPrefab);
                humGo.hideFlags = HideFlags.HideAndDontSave;
                swatGo.hideFlags = HideFlags.HideAndDontSave;
                humGo.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                swatGo.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

                var humAnim = humGo.GetComponent<Animator>();
                var swatAnim = swatGo.GetComponent<Animator>();
                Avatar humAvatar = humAnim != null ? humAnim.avatar : null;
                Avatar swatAvatar = swatAnim != null ? swatAnim.avatar : null;
                if (humAvatar == null || swatAvatar == null)
                {
                    Debug.LogWarning("[LR2] Could not bake Swat reload clip (missing humanoid Animator/Avatar).");
                    return null;
                }

                Transform FindByName(Transform root, string n)
                {
                    foreach (var t in root.GetComponentsInChildren<Transform>(true))
                        if (t.name == n) return t;
                    return null;
                }

                var humWep = FindByName(humGo.transform, "WeaponBone");
                var swatWep = FindByName(swatGo.transform, "WeaponBone");
                var swatHips = swatAnim.GetBoneTransform(HumanBodyBones.Hips);
                Vector3 restHipsPos = swatHips != null ? swatHips.localPosition : Vector3.zero;
                Quaternion restHipsRot = swatHips != null ? swatHips.localRotation : Quaternion.identity;

                // Collect all upper-body/arm/hand/finger mixamorig bones BEFORE destroying Animators.
                var swatBones = new List<(Transform t, string path)>();
                var spine = FindByName(swatGo.transform, "mixamorig:Spine");
                if (spine != null)
                {
                    foreach (var t in spine.GetComponentsInChildren<Transform>(true))
                    {
                        if (!t.name.StartsWith("mixamorig:")) continue;
                        swatBones.Add((t, AnimationUtility.CalculateTransformPath(t, swatGo.transform)));
                    }
                }

                // 1) Sample SWAT idle pose while swatAnim is still attached (FBX humanoid clip requires Animator), then strip Animators so SampleAnimation drives Generic Skeleton/Hips paths directly on humGo.
                Vector3 swatBaseCompPos = new Vector3(0.165f, 1.431f, 0.494f);
                Quaternion swatBaseCompRot = Quaternion.identity;
                if (idleAsset != null && idleAsset.clip != null)
                {
                    idleAsset.clip.SampleAnimation(swatGo, 0f);
                }
                if (swatHips != null)
                {
                    swatHips.localPosition = restHipsPos;
                    swatHips.localRotation = restHipsRot;
                }
                var idleBoneRot = new Quaternion[swatBones.Count];
                for (int b = 0; b < swatBones.Count; b++) idleBoneRot[b] = swatBones[b].t.localRotation;

                Object.DestroyImmediate(humAnim);
                Object.DestroyImmediate(swatAnim);

                Vector3 idleWepWorldPos = swatGo.transform.TransformPoint(swatBaseCompPos);
                Quaternion idleWepWorldRot = swatGo.transform.rotation * swatBaseCompRot;
                Vector3 wepSpineLocalPos = spine != null ? spine.InverseTransformPoint(idleWepWorldPos) : Vector3.zero;
                Quaternion wepSpineLocalRot = spine != null ? Quaternion.Inverse(spine.rotation) * idleWepWorldRot : Quaternion.identity;

                int steps = Mathf.Max(2, Mathf.CeilToInt(srcClip.length * 30f));
                var rotCurves = new AnimationCurve[swatBones.Count][];
                for (int b = 0; b < swatBones.Count; b++)
                    rotCurves[b] = new[] { new AnimationCurve(), new AnimationCurve(), new AnimationCurve(), new AnimationCurve() };
                var prevBoneQ = new Quaternion[swatBones.Count];
                var retargetBoneRot0 = new Quaternion[swatBones.Count];

                var wepPosCurves = new[] { new AnimationCurve(), new AnimationCurve(), new AnimationCurve() };
                var wepRotCurves = new[] { new AnimationCurve(), new AnimationCurve(), new AnimationCurve(), new AnimationCurve() };
                Quaternion prevWepQ = Quaternion.identity;
                Vector3 humWep0CompPos = Vector3.zero;
                Quaternion humWep0CompRot = Quaternion.identity;

                // Track motion amplitude to log proof that HumanPose retargeting moved the arms.
                float maxLeftArmAngle = 0f, maxRightArmAngle = 0f;
                int leftForeIdx = swatBones.FindIndex(x => x.t.name == "mixamorig:LeftForeArm");
                int rightForeIdx = swatBones.FindIndex(x => x.t.name == "mixamorig:RightForeArm");

                using (var humPoseH = new HumanPoseHandler(humAvatar, humGo.transform))
                using (var swatPoseH = new HumanPoseHandler(swatAvatar, swatGo.transform))
                {
                    var pose = new HumanPose();
                    for (int s = 0; s <= steps; s++)
                    {
                        float time = srcClip.length * (s / (float)steps);
                        srcClip.SampleAnimation(humGo, time);
                        humPoseH.GetHumanPose(ref pose);
                        swatPoseH.SetHumanPose(ref pose);

                        if (swatHips != null)
                        {
                            swatHips.localPosition = restHipsPos;
                            swatHips.localRotation = restHipsRot;
                        }

                        if (s == 0)
                        {
                            for (int b = 0; b < swatBones.Count; b++) retargetBoneRot0[b] = swatBones[b].t.localRotation;
                            if (humWep != null)
                            {
                                humWep0CompPos = humGo.transform.InverseTransformPoint(humWep.position);
                                humWep0CompRot = Quaternion.Inverse(humGo.transform.rotation) * humWep.rotation;
                            }
                        }

                        for (int b = 0; b < swatBones.Count; b++)
                        {
                            // Keep upper-body Mixamo bones & fingers in their calibrated SWAT rifle idle grip;
                            // AttachHandLayerJob detaches IK LeftHand smoothly for mag-out, pouch grab, mag-seat & bolt rack.
                            Quaternion q = idleBoneRot[b];
                            swatBones[b].t.localRotation = q;

                            if (b == leftForeIdx) maxLeftArmAngle = Mathf.Max(maxLeftArmAngle, Quaternion.Angle(idleBoneRot[b], q));
                            if (b == rightForeIdx) maxRightArmAngle = Mathf.Max(maxRightArmAngle, Quaternion.Angle(idleBoneRot[b], q));

                            if (s > 0 && Quaternion.Dot(prevBoneQ[b], q) < 0f) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                            prevBoneQ[b] = q;
                            rotCurves[b][0].AddKey(time, q.x);
                            rotCurves[b][1].AddKey(time, q.y);
                            rotCurves[b][2].AddKey(time, q.z);
                            rotCurves[b][3].AddKey(time, q.w);
                        }

                        if (humWep != null && swatWep != null && swatWep.parent != null)
                        {
                            Vector3 humCompPos = humGo.transform.InverseTransformPoint(humWep.position);
                            Quaternion humCompRot = Quaternion.Inverse(humGo.transform.rotation) * humWep.rotation;
                            Vector3 targetCompPos = swatBaseCompPos + (humCompPos - humWep0CompPos);
                            Quaternion targetCompRot = (humCompRot * Quaternion.Inverse(humWep0CompRot)) * swatBaseCompRot;

                            // Compensate PoseSamplerJob's spinePose additive offset so intra-clip spine lean isn't doubled.
                            Vector3 spineWorldPos = spine != null ? spine.TransformPoint(wepSpineLocalPos) - idleWepWorldPos : Vector3.zero;
                            Quaternion spineWorldRot = spine != null ? Quaternion.Inverse(idleWepWorldRot) * (spine.rotation * wepSpineLocalRot) : Quaternion.identity;

                            Vector3 desiredWorldPos = swatGo.transform.TransformPoint(targetCompPos) - spineWorldPos;
                            Quaternion desiredWorldRot = swatGo.transform.rotation * targetCompRot;
                            Quaternion preSpineWorldRot = desiredWorldRot * Quaternion.Inverse(spineWorldRot);

                            Vector3 lp = swatWep.parent.InverseTransformPoint(desiredWorldPos);
                            Quaternion lr = Quaternion.Inverse(swatWep.parent.rotation) * preSpineWorldRot;

                            if (s > 0 && Quaternion.Dot(prevWepQ, lr) < 0f) lr = new Quaternion(-lr.x, -lr.y, -lr.z, -lr.w);
                            prevWepQ = lr;
                            wepPosCurves[0].AddKey(time, lp.x);
                            wepPosCurves[1].AddKey(time, lp.y);
                            wepPosCurves[2].AddKey(time, lp.z);
                            wepRotCurves[0].AddKey(time, lr.x);
                            wepRotCurves[1].AddKey(time, lr.y);
                            wepRotCurves[2].AddKey(time, lr.z);
                            wepRotCurves[3].AddKey(time, lr.w);
                        }
                    }
                }

                var outClip = new AnimationClip { name = "LR2_AK12_Reload_Swat", frameRate = 30f };
                string[] rotProps = { "m_LocalRotation.x", "m_LocalRotation.y", "m_LocalRotation.z", "m_LocalRotation.w" };
                string[] posProps = { "m_LocalPosition.x", "m_LocalPosition.y", "m_LocalPosition.z" };
                for (int b = 0; b < swatBones.Count; b++)
                    for (int k = 0; k < 4; k++)
                        outClip.SetCurve(swatBones[b].path, typeof(Transform), rotProps[k], rotCurves[b][k]);

                if (swatWep != null)
                {
                    string wepPath = AnimationUtility.CalculateTransformPath(swatWep, swatGo.transform);
                    for (int k = 0; k < 3; k++) outClip.SetCurve(wepPath, typeof(Transform), posProps[k], wepPosCurves[k]);
                    for (int k = 0; k < 4; k++) outClip.SetCurve(wepPath, typeof(Transform), rotProps[k], wepRotCurves[k]);
                }

                var saved = SaveAsset(outClip, DataDir + "/Weapons/LR2_AK12_Reload_Swat.anim");
                int curveCount = AnimationUtility.GetCurveBindings(saved).Length;
                Debug.Log($"[LR2] Baked SWAT AK-12 reload clip: {curveCount} curves, {saved.length:0.00}s (LForeArm max delta={maxLeftArmAngle:0.0} deg, RForeArm max delta={maxRightArmAngle:0.0} deg)");
                return saved;
            }
            finally
            {
                if (humGo != null) Object.DestroyImmediate(humGo);
                if (swatGo != null) Object.DestroyImmediate(swatGo);
            }
        }

        private static Bounds LocalBounds(GameObject go) => LocalBounds(go, false);

        private static Bounds LocalBounds(GameObject go, bool excludeAttachments)
        {
            var b = new Bounds(Vector3.zero, Vector3.zero);
            bool first = true;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer) continue;
                if (excludeAttachments && r.GetComponentInParent<BaseAttachment>(true) != null) continue;
                var rb = r.bounds;
                var corners = new[]
                {
                    rb.min, rb.max, new Vector3(rb.min.x, rb.min.y, rb.max.z), new Vector3(rb.min.x, rb.max.y, rb.min.z),
                    new Vector3(rb.max.x, rb.min.y, rb.min.z), new Vector3(rb.min.x, rb.max.y, rb.max.z),
                    new Vector3(rb.max.x, rb.min.y, rb.max.z), new Vector3(rb.max.x, rb.max.y, rb.min.z)
                };
                foreach (var c in corners)
                {
                    var l = go.transform.InverseTransformPoint(c);
                    if (first) { b = new Bounds(l, Vector3.zero); first = false; }
                    else b.Encapsulate(l);
                }
            }
            return b;
        }

        // =====================================================================================================
        // 5. Soldiers: player + bot prefabs from the Kinemation SWAT setup
        // =====================================================================================================
        /// <summary>Adds a "LocoSpeed" speed multiplier to every locomotion state of the humanoid FPS animator, so the
        /// walk cycle cadence follows the real ground speed (no more frantic legs at walking pace).</summary>
        private static void ConfigureLocomotionSpeed()
        {
            const string path = "Assets/KinemationDemo/Animations/Locomotion/FPSAnimator_Humanoid.controller";
            ConfigureLocomotionSpeed(AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(path));
        }

        /// <summary>LR2's shortened timings on a Kinemation controller: LocoSpeed cadence, fast prone/crouch, quick turn entries.</summary>
        private static void ConfigureLocomotionSpeed(UnityEditor.Animations.AnimatorController ctrl)
        {
            if (ctrl == null) { Debug.LogWarning("[LR2] Locomotion controller not found"); return; }
            bool hasParam = false;
            foreach (var p in ctrl.parameters) if (p.name == "LocoSpeed") hasParam = true;
            if (!hasParam) ctrl.AddParameter(new AnimatorControllerParameter { name = "LocoSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
            bool UsesMove(Motion m)
            {
                if (m is UnityEditor.Animations.BlendTree bt)
                {
                    if (bt.blendParameter == "MoveX" || bt.blendParameterY == "MoveY" || bt.blendParameter == "Velocity") return true;
                    foreach (var c in bt.children) if (UsesMove(c.motion)) return true;
                }
                return false;
            }
            int count = 0;
            void Walk(UnityEditor.Animations.AnimatorStateMachine sm)
            {
                foreach (var cs in sm.states)
                {
                    var st = cs.state;
                    bool isProneState = st.name.IndexOf("Prone", System.StringComparison.OrdinalIgnoreCase) >= 0;
                    foreach (var tr in st.transitions)
                    {
                        if (isProneState || (tr.destinationState != null && tr.destinationState.name.IndexOf("Prone", System.StringComparison.OrdinalIgnoreCase) >= 0))
                            tr.duration = Mathf.Min(tr.duration, 0.16f);
                    }
                    if (!UsesMove(st.motion)) continue;
                    st.speedParameterActive = true;
                    st.speedParameter = "LocoSpeed";
                    count++;
                }
                foreach (var sub in sm.stateMachines) Walk(sub.stateMachine);
            }
            foreach (var layer in ctrl.layers) Walk(layer.stateMachine);
            ConfigureFastStances(ctrl);
            ConfigureFastTurns(ctrl);
            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            Debug.Log($"[LR2] LocoSpeed driving {count} locomotion states");
        }

        /// <summary>
        /// B90 (user 11-19 00:13: "proning should be 5x faster and smoother", crouching "more faster and seamless"). The demo
        /// chained full-length stance clips, each played to 95 %: stand -> C_StandingToCrouch -> C_CrouchToProne -> prone
        /// (about 6 s at 30 fps) and prone -> C_ProneToCrouch -> C_CrouchToStanding -> stand (about 5 s). Now going down skips
        /// the stand-to-crouch clip and plays crouch-to-prone at 3.2x, leaving it at 82 %; crouch goes to prone directly;
        /// getting up plays prone-to-crouch at 3.2x and crossfades straight to crouch or stand (about 0.9 s each way).
        /// Stand/crouch crossfades 0.2 -> 0.12 s. Idempotent: safe on every build.
        /// </summary>
        private static void ConfigureFastStances(UnityEditor.Animations.AnimatorController ctrl)
        {
            static void Collect(UnityEditor.Animations.AnimatorStateMachine sm, List<UnityEditor.Animations.AnimatorState> into)
            {
                foreach (var cs in sm.states) into.Add(cs.state);
                foreach (var sub in sm.stateMachines) Collect(sub.stateMachine, into);
            }
            foreach (var layer in ctrl.layers)
            {
                var all = new List<UnityEditor.Animations.AnimatorState>();
                Collect(layer.stateMachine, all);
                // B136: the humanoid driver names its clips *_Humanoid and its prone state ProneTree; the generic robot does not
                UnityEditor.Animations.AnimatorState S(string n) => all.Find(st => st.name == n) ?? all.Find(st => st.name == n + "_Humanoid");
                var toProne = S("C_CrouchToProne");
                if (toProne == null) continue;
                var standing = all.Find(st => st.name == "Standing" && System.Array.Exists(st.transitions, t => t.destinationState != null
                    && (t.destinationState.name == "Crouching" || t.destinationState.name.StartsWith("C_StandingToCrouch") || t.destinationState == toProne)));
                var crouching = S("Crouching");
                var prone = S("ProneTree") ?? S("Prone");
                var proneToCrouch = S("C_ProneToCrouch");
                var standToCrouch = S("C_StandingToCrouch");
                var crouchToStand = S("C_CrouchToStanding");
                if (standing == null || crouching == null || prone == null || proneToCrouch == null)
                {
                    Debug.LogWarning("[LR2] B90: stance states not found, prone/crouch speed unchanged");
                    continue;
                }
                toProne.speed = 3.2f;
                proneToCrouch.speed = 3.2f;
                if (standToCrouch != null) standToCrouch.speed = 3f;
                if (crouchToStand != null) crouchToStand.speed = 3f;

                foreach (var t in standing.transitions)
                {
                    if (t.destinationState == standToCrouch || t.destinationState == toProne)
                    {
                        t.destinationState = toProne;                // stand -> prone without the stand-to-crouch clip
                        t.hasExitTime = false; t.duration = 0.1f; t.hasFixedDuration = true;
                    }
                    else if (t.destinationState == crouching) { t.duration = 0.12f; t.hasFixedDuration = true; }
                }

                UnityEditor.Animations.AnimatorStateTransition crouchToProne = null;
                foreach (var t in crouching.transitions)
                {
                    if (t.destinationState == toProne) crouchToProne = t;
                    else if (t.destinationState == standing) { t.duration = 0.12f; t.hasFixedDuration = true; }
                }
                if (crouchToProne == null)
                {
                    crouchToProne = crouching.AddTransition(toProne);
                    crouchToProne.AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0f, "Proning");
                }
                crouchToProne.hasExitTime = false; crouchToProne.duration = 0.1f; crouchToProne.hasFixedDuration = true;
                // first in the list: EnterProne clears Crouching in the same frame, which would also fire crouch -> stand
                var ordered = new List<UnityEditor.Animations.AnimatorStateTransition> { crouchToProne };
                foreach (var t in crouching.transitions) if (t != crouchToProne) ordered.Add(t);
                crouching.transitions = ordered.ToArray();

                foreach (var t in toProne.transitions)
                    if (t.destinationState == prone) { t.hasExitTime = true; t.exitTime = 0.82f; t.duration = 0.12f; t.hasFixedDuration = true; }
                foreach (var t in prone.transitions)
                    if (t.destinationState == proneToCrouch) { t.duration = 0.1f; t.hasFixedDuration = true; }

                // prone -> up: crossfade straight to crouch (Crouching set by ExitProne(true)) or to stand
                foreach (var t in new List<UnityEditor.Animations.AnimatorStateTransition>(proneToCrouch.transitions))
                    if (crouchToStand != null && t.destinationState == crouchToStand) proneToCrouch.RemoveTransition(t);
                UnityEditor.Animations.AnimatorStateTransition upCrouch = null, upStand = null;
                foreach (var t in proneToCrouch.transitions)
                {
                    if (t.destinationState == crouching) upCrouch = t;
                    else if (t.destinationState == standing) upStand = t;
                }
                if (upCrouch == null)
                {
                    upCrouch = proneToCrouch.AddTransition(crouching);
                    upCrouch.AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0f, "Crouching");
                }
                if (upStand == null)
                {
                    upStand = proneToCrouch.AddTransition(standing);
                    upStand.AddCondition(UnityEditor.Animations.AnimatorConditionMode.IfNot, 0f, "Crouching");
                }
                upCrouch.hasExitTime = true; upCrouch.exitTime = 0.78f; upCrouch.duration = 0.15f; upCrouch.hasFixedDuration = true;
                upStand.hasExitTime = true; upStand.exitTime = 0.78f; upStand.duration = 0.2f; upStand.hasFixedDuration = true;
                Debug.Log("[LR2] B90 fast stances: prone ~0.9 s each way (was ~5-6 s), crouch crossfades 0.12 s");
            }
        }

        /// <summary>Enables HDRP 17.5 dynamic resolution + STP (with DLSS/FSR2 priority when vendor plugins exist) on every HDRP asset; native cameras keep allowDynamicResolution = false via UpscalerBackend.</summary>
        private static void ConfigureUpscaling()
        {
            foreach (var g in AssetDatabase.FindAssets("t:HDRenderPipelineAsset", new[] { "Assets/Settings" }))
            {
                var asset = AssetDatabase.LoadAssetAtPath<HDRenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(g));
                if (asset == null) continue;
                var so = new SerializedObject(asset);
                var d = so.FindProperty("m_RenderPipelineSettings.dynamicResolutionSettings");
                if (d == null) continue;
                void B(string n, bool v) { var p = d.FindPropertyRelative(n); if (p != null) p.boolValue = v; }
                void F(string n, float v) { var p = d.FindPropertyRelative(n); if (p != null) p.floatValue = v; }
                void I(string n, int v) { var p = d.FindPropertyRelative(n); if (p != null) { if (p.propertyType == SerializedPropertyType.Enum) p.enumValueIndex = v; else p.intValue = v; } }
                B("enabled", true);
                B("useMipBias", true);
                B("forceResolution", false);
                F("minPercentage", 67f);
                F("maxPercentage", 100f);
                F("forcedPercentage", 77f);
                I("dynResType", (int)UnityEngine.Rendering.DynamicResolutionType.Hardware);
                I("upsampleFilter", (int)UnityEngine.Rendering.DynamicResUpscaleFilter.EdgeAdaptiveScalingUpres);
                B("DLSSUseOptimalSettings", true);
                I("DLSSPerfQualitySetting", 2);           // Quality
                var names = d.FindPropertyRelative("advancedUpscalerNames");
                if (names != null && names.isArray)
                {
                    names.arraySize = 3;
                    names.GetArrayElementAtIndex(0).stringValue = nameof(AdvancedUpscalers.DLSS);
                    names.GetArrayElementAtIndex(1).stringValue = nameof(AdvancedUpscalers.FSR2);
                    names.GetArrayElementAtIndex(2).stringValue = nameof(AdvancedUpscalers.STP);
                }
                var list = d.FindPropertyRelative("advancedUpscalersByPriority");
                if (list != null && list.isArray)
                {
                    list.arraySize = 2;
                    list.GetArrayElementAtIndex(0).intValue = (int)AdvancedUpscalers.DLSS;
                    list.GetArrayElementAtIndex(1).intValue = (int)AdvancedUpscalers.STP;
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(asset);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[LR2] Upscaling: HDRP DRS enabled (DLSS -> FSR2 -> STP priority; Native cameras stay 100% via UpscalerBackend)");
        }

        private static Material[] _gear;
        private const string SwatMatDir = DemoDir + "/Meshes/Character/MixamoSwat/Materials";

        internal static Material[] BuildMilitaryGear(bool forceRebuild = true)
        {
            if (forceRebuild) _gear = null;
            return MakeGear();
        }

        /// <summary>
        /// Realistic military faction uniforms (Allied NATO Ranger MultiCam Olive vs. Enemy OpFor Arid Desert PMC,
        /// natural charcoal/coyote gear, no SWAT stencil) + a tactical skull balaclava with an
        /// exposure-independent low-light visibility floor so soldiers stay legible across all map lighting conditions.
        /// </summary>
        private static Material[] MakeGear()
        {
            if (_gear != null) return _gear;
            if (!SoldierLookOff) ConfigureDecalLayers();
            const string dir = "Assets/LR2/Materials/Characters";
            EnsureFolder(dir);
            var body = AssetDatabase.LoadAssetAtPath<Material>(SwatMatDir + "/Soldier_body1.mat");
            var head = AssetDatabase.LoadAssetAtPath<Material>(SwatMatDir + "/Soldier_head6.mat");
            if (DrawSoldierPictures(dir)) return _gear = DrawnGear(body, head, dir);
            _gear = new[]
            {
                DyeUniform(body, dir, "Uniform_Allied_NavyBlue", false),
                DyeUniform(body, dir, "Uniform_Enemy_DesertCrimson", true),
                SkullMask(head, dir, "FaceMask_GhostSkull", false),
                SkullMask(head, dir, "FaceMask_EnemyMarauder", true),
            };
            return _gear;
        }

        private static Material ConfigureCharacterVisibilityMaterial(Material srcMat, string matName, Texture2D baseTex, float smoothness, float emissiveLift = 0.045f, float normalScale = 1.0f)
        {
            Shader lit = Shader.Find("HDRP/Lit");
            var m = lit != null ? new Material(lit) { name = matName } : new Material(srcMat) { name = matName };
            Texture normalMap = null;
            if (srcMat != null)
            {
                if (srcMat.HasProperty("_NormalMap")) normalMap = srcMat.GetTexture("_NormalMap");
                if (normalMap == null && srcMat.HasProperty("_BumpMap")) normalMap = srcMat.GetTexture("_BumpMap");
            }
            if (normalMap != null)
            {
                m.SetTexture("_NormalMap", normalMap);
                if (m.HasProperty("_BumpMap")) m.SetTexture("_BumpMap", normalMap);
                m.SetFloat("_NormalScale", normalScale);
            }
            if (baseTex != null)
            {
                m.SetTexture("_BaseColorMap", baseTex);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", baseTex);
                m.SetTexture("_EmissiveColorMap", baseTex);
            }
            m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_SmoothnessRemapMin")) m.SetFloat("_SmoothnessRemapMin", 0f);
            if (m.HasProperty("_SmoothnessRemapMax")) m.SetFloat("_SmoothnessRemapMax", Mathf.Clamp01(smoothness + 0.14f));
            if (m.HasProperty("_CoatMask")) m.SetFloat("_CoatMask", 0f);

            // Constant low-level post-exposure albedo lift prevents characters crushing to pure #000000 black in storm shadows/backlighting
            // while remaining physically matte and non-glowing under any daylight or studio lighting.
            if (m.HasProperty("_UseEmissiveIntensity")) m.SetFloat("_UseEmissiveIntensity", 0f);
            if (m.HasProperty("_EmissiveExposureWeight")) m.SetFloat("_EmissiveExposureWeight", 0f);
            if (m.HasProperty("_AlbedoAffectEmissive")) m.SetFloat("_AlbedoAffectEmissive", 0f);
            if (m.HasProperty("_EmissiveColor"))
                m.SetColor("_EmissiveColor", new Color(emissiveLift, emissiveLift * 1.05f, emissiveLift * 1.12f, 1f));
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        private static Texture2D ReadableCopy(Texture src, int maxSize)
        {
            string assetPath = AssetDatabase.GetAssetPath(src);
            if (!string.IsNullOrEmpty(assetPath))
            {
                string full = Path.GetFullPath(assetPath);
                if (File.Exists(full))
                {
                    var raw = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (raw.LoadImage(File.ReadAllBytes(full)))
                    {
                        if (raw.width <= maxSize && raw.height <= maxSize) return raw;
                        int rw = Mathf.Min(raw.width, maxSize), rh = Mathf.Min(raw.height, maxSize);
                        var scaled = new Texture2D(rw, rh, TextureFormat.RGBA32, false);
                        var dst = new Color[rw * rh];
                        for (int y = 0; y < rh; y++)
                            for (int x = 0; x < rw; x++)
                                dst[y * rw + x] = raw.GetPixelBilinear((x + 0.5f) / rw, (y + 0.5f) / rh);
                        scaled.SetPixels(dst);
                        scaled.Apply();
                        Object.DestroyImmediate(raw);
                        return scaled;
                    }
                    Object.DestroyImmediate(raw);
                }
            }
            int w = Mathf.Min(src.width, maxSize), h = Mathf.Min(src.height, maxSize);
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(src, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            return tex;
        }

        private static Texture2D SaveColorTexture(Texture2D tex, string path, int maxSize = 2048, bool stream = false)
        {
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp != null)
            {
                imp.sRGBTexture = true;
                imp.maxTextureSize = maxSize;
                if (stream)
                {
                    // B287: the 8K uniforms load only the sizes a soldier on screen needs (LR2TextureStreaming), in the better compression
                    imp.streamingMipmaps = true;
                    imp.textureCompression = TextureImporterCompression.CompressedHQ;
                }
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // B287 (the user, 12-17: "the cloth textures look low res... get me some 8k cloth texture there too"): the uniforms are drawn at 8192.
        // Folds and seams come from the 1024 picture of the soldier, smoothly enlarged; the camouflage is drawn at the full size, so its edges
        // stay sharp on the sleeves in front of the eye. The ripstop of one texel in four is gone: a grid that fine sits at the size of a pixel
        // on a soldier a few metres away and flickers as he moves (moire). The weave is a tiled detail map now (FabricDetail), whose mipmaps
        // fade it out with distance instead.
        private const int UniformSize = 8192;
        private const float PatternTexels = 1024f;   // the texel frequencies of the old 1024 picture, so the pattern keeps its size
        private const float FabricTiles = 32f;      // the weave repeats this often across the soldier's texture: squares of about 5 mm

        /// <summary>The picture enlarged (or reduced) to <paramref name="size"/>, smoothly (bilinear, in linear light).</summary>
        private static Texture2D ScaledCopy(Texture src, int size)
        {
            var raw = ReadableCopy(src, 16384);
            var rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            raw.filterMode = FilterMode.Bilinear;
            raw.wrapMode = TextureWrapMode.Clamp;
            Graphics.Blit(raw, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(raw);
            return tex;
        }

        /// <summary>
        /// B287: the weave of the uniforms, a detail map of HDRP's Lit shader (R grey of the colour, G normal y, B smoothness, A normal x;
        /// 0.5 changes nothing). A plain weave of 128 threads a side, a thicker ripstop thread every eighth, threads of uneven yarn.
        /// It repeats <see cref="FabricTiles"/> times across the soldier's texture, and its own mipmaps smooth it away with distance.
        /// </summary>
        private static Texture2D FabricDetail(string dir)
        {
            string path = dir + "/T_FabricDetail.png";
            const int n = 1024, cell = 8, rip = 8, threads = n / cell;
            var height = new float[n * n];
            var yarn = new float[n * n];
            // the same small differences of every thread, tile after tile (a hash of its index, which wraps with the tile)
            float Hash(int i, int salt) { uint x = (uint)(i * 374761393 + salt * 668265263); x = (x ^ (x >> 13)) * 1274126177u; return ((x ^ (x >> 16)) & 0xffff) / 65535f; }
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int cx = x / cell, cy = y / cell;
                    float fx = (x % cell + 0.5f) / cell, fy = (y % cell + 0.5f) / cell;
                    bool warpOver = ((cx + cy) & 1) == 0;
                    float warp = Mathf.Sin(fx * Mathf.PI), weft = Mathf.Sin(fy * Mathf.PI);
                    // the thread on top is high in the middle of the crossing, the one below shows at the sides
                    float hgt = warpOver ? warp * (0.55f + 0.45f * Mathf.Sin(fy * Mathf.PI)) : weft * (0.55f + 0.45f * Mathf.Sin(fx * Mathf.PI));
                    bool ripX = cx % rip == 0, ripY = cy % rip == 0;
                    if (ripX) hgt = Mathf.Max(hgt, 0.35f + 0.55f * warp);
                    if (ripY) hgt = Mathf.Max(hgt, 0.35f + 0.55f * weft);
                    // slubs: a thread is a little thicker here and there, smoothly along its length (periodic, so the tile repeats)
                    float along = warpOver ? y / (float)n : x / (float)n;
                    int id = warpOver ? cx : cy;
                    float slub = 1f + 0.12f * Mathf.Sin((along * 3f + Hash(id, 7)) * Mathf.PI * 2f) * Mathf.Sin((along * 5f + Hash(id, 11)) * Mathf.PI * 2f);
                    height[y * n + x] = hgt * slub;
                    yarn[y * n + x] = (Hash(warpOver ? cx : cy + threads, 3) - 0.5f) * 0.08f;
                }
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float h0 = height[y * n + x];
                    float dx = height[y * n + (x + 1) % n] - height[y * n + (x + n - 1) % n];
                    float dy = height[((y + 1) % n) * n + x] - height[((y + n - 1) % n) * n + x];
                    var nrm = new Vector3(-dx * 0.9f, -dy * 0.9f, 1f).normalized;
                    float grey = Mathf.Clamp01(0.5f + (h0 - 0.55f) * 0.26f + yarn[y * n + x]);
                    float gloss = Mathf.Clamp01(0.5f + (h0 - 0.55f) * 0.08f);
                    px[y * n + x] = new Color32((byte)(grey * 255f + 0.5f), (byte)((nrm.y * 0.5f + 0.5f) * 255f + 0.5f),
                        (byte)(gloss * 255f + 0.5f), (byte)((nrm.x * 0.5f + 0.5f) * 255f + 0.5f));
                }
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false, true);
            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(path) is TextureImporter imp)
            {
                imp.textureType = TextureImporterType.Default;
                imp.sRGBTexture = false;              // a detail map holds data, not colour
                imp.alphaIsTransparency = false;
                imp.mipmapEnabled = true;
                imp.wrapMode = TextureWrapMode.Repeat;
                imp.anisoLevel = 8;
                imp.maxTextureSize = n;
                imp.textureCompression = TextureImporterCompression.CompressedHQ;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>B287: only the uniforms and the face masks, the soldier prefabs stay as they are (the materials keep their files):
        /// <c>-batchmode -executeMethod LR2.EditorTools.LR2ContentBuilder.BuildUniformsBatch</c>.</summary>
        public static void BuildUniformsBatch()
        {
            int code = 0;
            try
            {
                var gear = BuildMilitaryGear(forceRebuild: true);
                AssetDatabase.SaveAssets();
                foreach (var g in gear)
                {
                    if (g == null) { code = 1; continue; }
                    var t = g.GetTexture("_BaseColorMap");
                    Debug.Log($"[LR2] B287 {g.name}: colour {(t != null ? t.width + "x" + t.height : "none")}, detail map {(g.GetTexture("_DetailMap") != null ? "yes" : "no")}");
                }
            }
            catch (System.Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        private static Material DyeUniform(Material body, string dir, string name, bool hostileFaction)
        {
            if (body == null) return null;
            Texture2D outTex = null;
            UniformWear wear = null;
            var src = body.GetTexture("_BaseColorMap");
            if (src != null)
            {
                var tex = ScaledCopy(src, UniformSize);
                int w = tex.width, h = tex.height;
                var px = tex.GetPixels32();
                wear = PrepareUniformWear(body, src, hostileFaction);   // B219
                // 12-19 (user: "The red on the back looks aweful", "do what [AAA games] do with skins"): no team colour on the body.
                // The placards' bars were crimson (enemy) and blue (allied): now a plain matte velcro tab a shade off the vest's own
                // Cordura, as on a real plate carrier; the factions are told apart by their uniforms and the HUD marker over teammates.
                Color iffColor = hostileFaction ? new Color(0.115f, 0.118f, 0.125f, 1f) : new Color(0.27f, 0.29f, 0.22f, 1f);
                Color rigTint = hostileFaction ? new Color(0.075f, 0.078f, 0.086f, 1f) : new Color(0.32f, 0.34f, 0.27f, 1f);

                float Smooth(float e0, float e1, float val)
                {
                    float t = Mathf.Clamp01((val - e0) / (e1 - e0));
                    return t * t * (3f - 2f * t);
                }

                for (int y = 0; y < h; y++)
                {
                    float v = y / (float)(h - 1); // bottom-up matching Unity Texture2D.GetPixels()
                    for (int x = 0; x < w; x++)
                    {
                        float u = x / (float)(w - 1);
                        int i = y * w + x;
                        Color c = px[i];
                        float l = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;

                        // Catch BOTH saturated SWAT blue AND muted slate-blue seams/folds so zero blue bleeds into olive/desert BDU
                        float blueDiff = c.b - Mathf.Max(c.r, c.g);
                        float warmGap = c.b - c.r;
                        float blue = Mathf.Max(
                            Mathf.Clamp01((blueDiff - 0.001f) * 40f),
                            Mathf.Clamp01((warmGap - 0.014f) * 32f) * (c.b >= c.g - 0.008f ? 1f : 0f));

                        // 1. Erase SWAT stencil smoothly within exact inner Velcro loop rect (`u=[0.749,0.799], v=[0.614,0.782]`) + compact chest IFF patch
                        bool inBackPlacard = u >= 0.749f && u <= 0.799f && v >= 0.614f && v <= 0.782f;
                        bool inFrontPlacard = u >= 0.482f && u <= 0.530f && v >= 0.654f && v <= 0.718f;
                        if (inBackPlacard || inFrontPlacard)
                        {
                            float feather = inBackPlacard
                                ? Mathf.Min(Smooth(0.749f, 0.755f, u), 1f - Smooth(0.793f, 0.799f, u)) * Mathf.Min(Smooth(0.614f, 0.622f, v), 1f - Smooth(0.772f, 0.782f, v))
                                : Mathf.Min(Smooth(0.482f, 0.488f, u), 1f - Smooth(0.524f, 0.530f, u)) * Mathf.Min(Smooth(0.654f, 0.661f, v), 1f - Smooth(0.711f, 0.718f, v));

                            float loopRib = 0.88f + 0.16f * Mathf.Sin(v * PatternTexels * 0.85f) * (0.6f + 0.4f * Mathf.PerlinNoise(u * 120f, v * 120f));
                            float vestLit = Mathf.Clamp(0.24f + l * 1.45f, 0.24f, 0.85f);
                            Color cordura = rigTint * (0.72f * loopRib * Mathf.Max(0.48f, vestLit));

                            bool inIffBar = inBackPlacard
                                ? (u >= 0.765f && u <= 0.785f && v >= 0.656f && v <= 0.722f)
                                : (u >= 0.491f && u <= 0.521f && v >= 0.674f && v <= 0.698f);
                            if (inIffBar)
                            {
                                float weave = 0.88f + 0.16f * Mathf.PerlinNoise(u * 95f, v * 95f);
                                bool irStripe = inBackPlacard ? (Mathf.Abs(u - 0.775f) < 0.0022f) : (Mathf.Abs(v - 0.686f) < 0.0028f);
                                Color barCol = irStripe ? rigTint * 0.55f : iffColor;
                                cordura = barCol * weave;
                            }
                            Color blended = Color.Lerp(c, cordura, feather);
                            blended.a = c.a;
                            px[i] = wear != null ? wear.Apply(blended, x, y, w, RegionPlacard) : (Color32)blended;
                            continue;
                        }

                        if (blue > 0.01f)
                        {
                            // Domain-warped MultiCam BDU pattern + subtle ripstop weave + lifted fold shading
                            float wx = u * 15f + (Mathf.PerlinNoise(u * 9f + 1.1f, v * 9f + 2.3f) - 0.5f) * 2.5f;
                            float wy = v * 15f + (Mathf.PerlinNoise(u * 9f + 5.7f, v * 9f + 8.9f) - 0.5f) * 2.5f;
                            float n1 = Mathf.PerlinNoise(wx, wy);
                            float n2 = Mathf.PerlinNoise(u * 44f + 3.4f, v * 44f + 7.1f);

                            Color cloth;
                            if (!hostileFaction)
                            {
                                // Allied Task Force NATO MultiCam Ranger Olive (zero blue cast)
                                if (n1 < 0.35f) cloth = new Color(0.22f, 0.26f, 0.17f);
                                else if (n1 < 0.58f) cloth = new Color(0.32f, 0.38f, 0.23f);
                                else if (n1 < 0.78f) cloth = new Color(0.43f, 0.45f, 0.32f);
                                else cloth = new Color(0.53f, 0.49f, 0.36f);
                                if (n2 > 0.75f) cloth = Color.Lerp(cloth, new Color(0.20f, 0.21f, 0.15f), 0.55f);
                            }
                            else
                            {
                                // Enemy OpFor Shadow Company / Pale Arid Desert MultiCam (bright sand shoulders/sleeves vs. charcoal rig)
                                if (n1 < 0.33f) cloth = new Color(0.50f, 0.42f, 0.30f);
                                else if (n1 < 0.58f) cloth = new Color(0.64f, 0.56f, 0.42f);
                                else if (n1 < 0.80f) cloth = new Color(0.76f, 0.68f, 0.53f);
                                else cloth = new Color(0.85f, 0.78f, 0.63f);
                                if (n2 > 0.75f) cloth = Color.Lerp(cloth, new Color(0.38f, 0.31f, 0.22f), 0.45f);
                            }

                            float shade = Mathf.Clamp((hostileFaction ? 0.40f : 0.32f) + l * 1.64f, hostileFaction ? 0.42f : 0.34f, 1.28f);
                            var dyed = new Color(cloth.r * shade, cloth.g * shade, cloth.b * shade, c.a);
                            Color32 dyedPx = Color.Lerp(c, dyed, blue);
                            px[i] = wear != null ? wear.Apply(dyedPx, x, y, w, RegionCloth, blue) : dyedPx;
                        }
                        else
                        {
                            // Keep boots, gloves, pistol, holster, goggles & kneepads authentic matte charcoal/coyote gear;
                            // apply natural Cordura rig tint ONLY to plate carrier & tactical pouches.
                            bool inVest = (u >= 0.385f && v >= 0.568f && v <= 0.845f)
                                || (u <= 0.150f && v >= 0.565f && v <= 0.820f)
                                || (u >= 0.435f && v >= 0.495f && v < 0.568f);

                            Color outCol = c;
                            if (inVest && l > 0.06f && l < 0.76f)
                            {
                                float rigShade = hostileFaction ? Mathf.Clamp(0.22f + l * 1.45f, 0.22f, 0.95f) : Mathf.Clamp(0.28f + l * 1.75f, 0.28f, 1.18f);
                                var corduraCol = new Color(rigTint.r * rigShade, rigTint.g * rigShade, rigTint.b * rigShade, c.a);
                                outCol = Color.Lerp(c, corduraCol, hostileFaction ? 0.80f : 0.62f);
                            }
                            else if (hostileFaction && u >= 0.21f && u <= 0.47f && v >= 0.35f && v <= 0.57f && l > 0.08f)
                            {
                                // Desert-suede coyote tint on combat boots for OpFor realism (not red)
                                float bootShade = Mathf.Clamp(0.32f + l * 1.55f, 0.26f, 1.05f);
                                outCol = Color.Lerp(c, new Color(0.34f * bootShade, 0.29f * bootShade, 0.22f * bootShade, c.a), 0.38f);
                            }

                            // Gentle dark-leather floor lift so boots/gloves/goggles retain 3D readable edges (preserve deep OpFor vest contrast)
                            float lumOut = outCol.r * 0.3f + outCol.g * 0.59f + outCol.b * 0.11f;
                            if (lumOut < 0.15f && !(hostileFaction && inVest))
                            {
                                float tLift = Mathf.Clamp01((0.15f - lumOut) / 0.15f) * 0.42f;
                                outCol = Color.Lerp(outCol, new Color(0.18f, 0.185f, 0.19f, c.a), tLift);
                            }
                            outCol.a = c.a;
                            px[i] = wear != null ? wear.Apply(outCol, x, y, w, inVest ? RegionVest : RegionGear) : (Color32)outCol;
                        }
                    }
                }
                if (wear != null) wear.DrawBlood(px, w, h);
                tex.SetPixels32(px);
                tex.Apply();
                outTex = SaveColorTexture(tex, $"{dir}/T_{name}.png", UniformSize, stream: true);
                if (wear != null) Debug.Log($"[LR2] B219 wear {name}: {wear.clusters} blood spatters");
            }
            var m = ConfigureCharacterVisibilityMaterial(body, name, outTex, 0.28f, SoldierLookOff ? (hostileFaction ? 0.036f : 0.052f) : 0f, 1.0f);
            var fabric = FabricDetail(dir);
            if (fabric != null)
            {
                m.SetTexture("_DetailMap", fabric);
                m.SetTextureScale("_DetailMap", new Vector2(FabricTiles, FabricTiles));
                m.SetFloat("_UVDetail", 0f);
                m.SetFloat("_DetailAlbedoScale", 1f);
                m.SetFloat("_DetailNormalScale", 0.55f);
                m.SetFloat("_DetailSmoothnessScale", 1f);
                HDMaterial.ValidateMaterial(m);
            }
            if (wear != null) UseWearMask(m, wear.SaveMask($"{dir}/T_{name}_Mask.png"));
            else m.SetTexture("_MaskMap", null);
            return SaveMaterial(m, $"{dir}/M_{name}.mat");
        }

        /// <summary>
        /// A tactical skull balaclava aligned to MixamoSwat head UVs
        /// (`uCenter = 0.503`, `L/R_eye` `du = +/-0.072`, `v_top = 0.322`, `nostrils = 0.431`, `mouth = 0.482`).
        /// </summary>
        private static Material SkullMask(Material head, string dir, string matName, bool hostileFaction)
        {
            if (head == null) return null;
            Texture2D outTex = null, maskTex = null;
            var src = head.GetTexture("_BaseColorMap");
            if (src != null)
            {
                var tex = ReadableCopy(src, 1024);
                int w = tex.width, h = tex.height;
                var px = tex.GetPixels();
                bool wearOn = !UniformWearOff;   // B219
                int fseed = hostileFaction ? 7331 : 1219;
                var faceSmooth = new float[w * h];
                var faceAo = new float[w * h];
                Color boneBase = hostileFaction ? new Color(0.89f, 0.85f, 0.78f, 1f) : new Color(0.93f, 0.90f, 0.84f, 1f);
                Color warPaintRed = new Color(0.56f, 0.13f, 0.10f, 1f);

                float Smooth(float e0, float e1, float val)
                {
                    float t = Mathf.Clamp01((val - e0) / (e1 - e0));
                    return t * t * (3f - 2f * t);
                }

                for (int y = 0; y < h; y++)
                {
                    float v = 1f - y / (float)(h - 1); // v: 0 = top of image, 1 = bottom
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * w + x;
                        float u = x / (float)(w - 1);
                        var c = px[i];
                        float l = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;

                        // Keep only exact centered irises/pupils on 3D eyeball UVs (`L=(0.2496,0.0498)`, `R=(0.3498,0.0498)`) framed in matte charcoal eye-black
                        if (v < 0.155f || v > 0.655f)
                        {
                            float dL = Mathf.Sqrt((u - 0.2496f) * (u - 0.2496f) + (v - 0.0498f) * (v - 0.0498f));
                            float dR = Mathf.Sqrt((u - 0.3498f) * (u - 0.3498f) + (v - 0.0498f) * (v - 0.0498f));
                            float dEye = Mathf.Min(dL, dR);
                            if (dEye < 0.049f)
                            {
                                float inIris = 1f - Smooth(0.0098f, 0.0122f, dEye);
                                float innerSclera = (1f - inIris) * (1f - Smooth(0.0122f, 0.0235f, dEye));
                                Color eyeRim = new Color(0.036f, 0.038f, 0.042f, 1f);
                                Color eyeCol = eyeRim * (1f - inIris - innerSclera) + (c * 0.85f) * inIris + (c * 0.20f) * innerSclera;
                                eyeCol.a = 1f;
                                px[i] = eyeCol;
                                faceSmooth[i] = inIris > 0.5f ? 0.80f : 0.55f;   // wet eyes
                            }
                            else
                            {
                                px[i] = new Color(0.088f, 0.092f, 0.098f, 1f);
                                faceSmooth[i] = 0.20f;
                            }
                            faceAo[i] = 1f;
                            continue;
                        }

                        // Tactical ribbed knit balaclava fabric preserving 3D facial contours
                        float rib = 0.5f + 0.5f * Mathf.Sin(u * 420f);
                        float cross = 0.5f + 0.5f * Mathf.Sin(v * 340f);
                        Color fabric = new Color(0.140f, 0.146f, 0.158f) * (0.76f + l * 0.48f + rib * 0.11f + cross * 0.05f);
                        fabric.a = 1f;

                        const float uCenter = 0.503f;
                        float du = u - uCenter;
                        float ad = Mathf.Abs(du);

                        // 1. Anatomical skull faceplate below forehead seam (brow arches -> zygomatic cheekbones -> carved sub-malar jaw -> tapered chin)
                        float browArch = 0.256f + 0.020f * Mathf.Exp(-Mathf.Pow(ad / 0.026f, 2f)) + 0.048f * Smooth(0.075f, 0.145f, ad);
                        float skullTop = Smooth(browArch - 0.005f, browArch + 0.006f, v);

                        // Cheekbones flare gracefully at v=0.33..0.40, then flow down a smooth anatomical S-curve into narrow mandible & pointed chin
                        float cheekHalfW = Mathf.Lerp(0.126f, 0.146f, Smooth(0.28f, 0.385f, v));
                        float subMalarCut = Smooth(0.402f, 0.452f, v);
                        float mandibleHalfW = 0.078f - 0.044f * Mathf.Pow(Smooth(0.465f, 0.568f, v), 1.35f);
                        float activeHalfW = Mathf.Lerp(cheekHalfW, mandibleHalfW, subMalarCut);

                        float sideMask = 1f - Smooth(activeHalfW - 0.006f, activeHalfW + 0.005f, ad);
                        float jawBottom = 1f - Smooth(0.556f, 0.570f, v);
                        float skullPaint = Mathf.Clamp01(skullTop * sideMask * jawBottom);

                        // 2. Angular slanted eye cutouts (brow slopes down toward nose bridge)
                        float ex = ad - 0.072f;
                        float ey = v - (0.319f + (0.072f - ad) * 0.17f);
                        float boxDist = Mathf.Max(Mathf.Abs(ex) / 0.041f, Mathf.Abs(ey) / 0.025f);
                        float ellDist = Mathf.Sqrt((ex / 0.043f) * (ex / 0.043f) + (ey / 0.026f) * (ey / 0.026f));
                        float eyeDist = Mathf.Lerp(ellDist, boxDist, 0.42f);
                        float eyeCut = 1f - Smooth(0.84f, 1.02f, eyeDist);
                        float eyeGrease = (1f - Smooth(0.95f, 1.38f, eyeDist)) * 0.48f;

                        // 3. Anatomical piriform nasal cavity (`v=0.354..0.430`, central vertical bone septum)
                        float noseHeight = Smooth(0.354f, 0.362f, v) * (1f - Smooth(0.422f, 0.432f, v));
                        float noseWidth = Mathf.Lerp(0.004f, 0.0265f, Mathf.Pow(Smooth(0.356f, 0.424f, v), 0.72f));
                        float noseSide = 1f - Smooth(noseWidth - 0.004f, noseWidth + 0.004f, ad);
                        float septum = 1f - Smooth(0.0020f, 0.0046f, ad);
                        float noseCut = noseHeight * noseSide * (1f - septum * 0.90f);

                        // Furrowed glabella frown lines between brows
                        float frown = (1f - Smooth(0.0f, 0.024f, Mathf.Abs(v - 0.296f))) * (1f - Smooth(0.008f, 0.024f, ad)) * 0.55f;

                        // 4. Sculpted anatomical upper & lower skull teeth along snarling occlusion curve vLine(ad)
                        float vLine = 0.482f - 0.009f * Mathf.Pow(Mathf.Min(1f, ad / 0.072f), 2f);
                        float avRel = Mathf.Abs(v - vLine);
                        float mouthZone = (1f - Smooth(0.056f, 0.074f, ad)) * (1f - Smooth(0.022f, 0.032f, avRel));

                        float tNorm = ad / 0.0124f;
                        float tIdx = Mathf.Floor(tNorm);
                        float tFrac = Mathf.Abs((tNorm - tIdx) - 0.5f) * 2f; // 0 = tooth center, 1 = embrasure cleft
                        float toothCrownLen = tIdx <= 1f ? 0.0205f : (tIdx < 2.5f ? 0.0235f : Mathf.Lerp(0.0185f, 0.0115f, Mathf.Clamp01((tIdx - 2f) / 3.5f)));
                        float tipRound = 0.0024f * tFrac * tFrac;
                        float cleftHalfW = Mathf.Lerp(0.84f, 0.54f, Smooth(0.003f, 0.020f, avRel));
                        float inToothMask = mouthZone * Smooth(0.0022f + tipRound, 0.0062f + tipRound, avRel)
                            * (1f - Smooth(toothCrownLen - 0.0035f, toothCrownLen + 0.0035f, avRel))
                            * (1f - Smooth(cleftHalfW - 0.12f, cleftHalfW + 0.08f, tFrac));
                        float toothCylinderShade = 1.07f - 0.30f * tFrac * tFrac - 0.16f * Smooth(0.011f, toothCrownLen, avRel);
                        float mouthShadow = mouthZone * (1f - Smooth(0.008f, 0.024f, avRel)) * (1f - inToothMask * 0.94f);
                        float chinShadow = (1f - Smooth(0.030f, 0.052f, ad)) * (1f - Smooth(0.004f, 0.013f, Mathf.Abs(v - 0.514f))) * 0.42f;

                        // 5. Subtle weathered ballistic paint patina + knit micro-grain (no squiggly spaghetti lines)
                        float patina = 0.90f + 0.10f * Mathf.PerlinNoise(u * 22f + 1.3f, v * 22f + 4.7f);
                        float scuff = Smooth(0.72f, 0.92f, Mathf.PerlinNoise(u * 48f + 7.1f, v * 48f + 2.9f));

                        float cutout = Mathf.Clamp01(Mathf.Max(eyeCut, Mathf.Max(noseCut, mouthShadow)));
                        float faceRelief = Mathf.Clamp(0.88f + (l - 0.35f) * 0.34f, 0.68f, 1.14f);
                        float ribBlend = 0.94f + 0.06f * rib;

                        Color boneCol = boneBase * (faceRelief * ribBlend * patina);
                        // Subtle temple/brow bevel shading & raised cheekbone highlight
                        float cheekRidge = Smooth(0.365f, 0.388f, v) * (1f - Smooth(0.402f, 0.422f, v)) * Smooth(0.045f, 0.085f, ad);
                        float jawCreaseShade = Smooth(0.415f, 0.445f, v) * (1f - Smooth(0.465f, 0.485f, v)) * Smooth(0.055f, 0.078f, ad) * 0.16f;
                        boneCol *= 1f + 0.14f * cheekRidge - 0.24f * eyeGrease - 0.22f * frown - 0.18f * chinShadow - jawCreaseShade;

                        if (hostileFaction)
                        {
                            // Crisp tactical crimson twin claw/chevron war-paint over left cheekbone
                            float slashA = Mathf.Abs((du + 0.072f) * 0.82f + (v - 0.378f) * 0.57f);
                            float slashB = Mathf.Abs((du + 0.088f) * 0.82f + (v - 0.394f) * 0.57f);
                            float cheekSpan = Smooth(0.355f, 0.368f, v) * (1f - Smooth(0.415f, 0.430f, v)) * Smooth(-0.135f, -0.095f, du) * (1f - Smooth(-0.042f, -0.025f, du));
                            float warStripe = Mathf.Max(1f - Smooth(0.0045f, 0.0085f, slashA), 1f - Smooth(0.0045f, 0.0085f, slashB)) * cheekSpan;
                            boneCol = Color.Lerp(boneCol, warPaintRed * faceRelief, warStripe * 0.85f);
                        }

                        Color toothCol = boneBase * (1.03f * toothCylinderShade * faceRelief);
                        Color paintedLayer = Color.Lerp(boneCol, toothCol, inToothMask);

                        float effectiveSkull = Mathf.Clamp01(Mathf.Max(skullPaint, inToothMask)) * (1f - cutout) * (1f - scuff * 0.28f);
                        Color darkSocket = new Color(0.036f, 0.038f, 0.043f) * (0.85f + l * 0.35f);
                        Color baseWithCutout = Color.Lerp(fabric, darkSocket, cutout * skullPaint);

                        Color outc = Color.Lerp(baseWithCutout, paintedLayer, effectiveSkull);
                        float faceS = Mathf.Lerp(0.15f, 0.33f, effectiveSkull);
                        if (wearOn)
                        {
                            // B219: the paint chips where the mask rubs (brow, cheekbones, nose bridge, chin), sweat yellows it unevenly,
                            // breath and dirt darken the mouth and nose, dust sits in the knit (more low on the jaw), a dirty finger smear
                            float raised = Mathf.Clamp01(cheekRidge * 1.2f
                                + (1f - Smooth(0.0f, 0.022f, Mathf.Abs(v - 0.268f))) * Smooth(0.02f, 0.06f, ad) * 0.8f
                                + (1f - Smooth(0.006f, 0.016f, ad)) * Smooth(0.330f, 0.345f, v) * (1f - Smooth(0.352f, 0.362f, v))
                                + (1f - Smooth(0.02f, 0.045f, ad)) * Smooth(0.525f, 0.540f, v) * 0.9f);
                            // chips gather where the paint is rubbed most: a few clusters, mostly on the raised parts
                            float chipN = Mathf.PerlinNoise(u * 150f + fseed * 0.013f, v * 150f + 3.3f) * 0.75f + Mathf.PerlinNoise(u * 41f + 9.1f, v * 41f + fseed * 0.007f) * 0.25f;
                            float cluster = Smooth(0.52f, 0.72f, Mathf.PerlinNoise(u * 16f + 4.4f, v * 16f + fseed * 0.017f)) * (0.35f + 0.65f * raised);
                            float chipAt = 0.80f - 0.14f * raised;
                            float chip = Smooth(chipAt, chipAt + 0.04f, chipN) * cluster * effectiveSkull;
                            outc = Color.Lerp(outc, fabric * 0.92f, chip * 0.9f);
                            float stain = Smooth(0.55f, 0.82f, Mathf.PerlinNoise(u * 11f + 2.1f, v * 11f + fseed * 0.011f)) * effectiveSkull;
                            outc = Color.Lerp(outc, new Color(outc.r * 0.92f, outc.g * 0.84f, outc.b * 0.68f), stain * 0.45f);
                            float mouthG = Mathf.Exp(-Sq(du / 0.055f) - Sq((v - 0.452f) / 0.050f)) * (0.55f + 0.45f * Mathf.PerlinNoise(u * 34f, v * 34f + 5f));
                            outc = Color.Lerp(outc, new Color(outc.r * 0.66f, outc.g * 0.61f, outc.b * 0.55f), mouthG * 0.55f);
                            float knitDust = (1f - effectiveSkull) * Smooth(0.35f, 0.85f, Mathf.PerlinNoise(u * 9f + 1.7f, v * 9f + fseed * 0.019f)) * (0.25f + 0.75f * Smooth(0.45f, 0.62f, v));
                            Color dustC = (hostileFaction ? new Color(0.78f, 0.69f, 0.55f) : new Color(0.70f, 0.63f, 0.51f)) * Mathf.Clamp(0.45f + l * 0.9f, 0.45f, 0.8f);
                            outc = Color.Lerp(outc, dustC, knitDust * 0.22f);
                            float side = hostileFaction ? 1f : -1f;   // the cheek without war paint
                            float smx = du * side - 0.095f, smy = v - 0.405f;
                            float along = smx * 0.94f + smy * 0.34f, across = -smx * 0.34f + smy * 0.94f;
                            // three soft finger streaks, fading toward their ends
                            float stripe = 0.5f + 0.5f * Mathf.Cos(across / 0.013f * Mathf.PI * 2f);
                            float smear = (1f - Smooth(0.018f, 0.046f, Mathf.Abs(along)))
                                * stripe * stripe
                                * (1f - Smooth(0.013f, 0.021f, Mathf.Abs(across)))
                                * (0.55f + 0.45f * Mathf.PerlinNoise(u * 30f, v * 30f + 2f));
                            outc = Color.Lerp(outc, new Color(0.30f, 0.25f, 0.19f), smear * 0.38f);
                            faceS = Mathf.Lerp(faceS, 0.13f, chip * 0.8f);
                            faceS = Mathf.Lerp(faceS, 0.30f, mouthG * 0.5f);
                            faceS = Mathf.Lerp(faceS, 0.10f, knitDust * 0.6f);
                        }
                        faceSmooth[i] = faceS;
                        faceAo[i] = 1f - 0.55f * cutout * skullPaint;
                        outc.a = 1f;
                        px[i] = outc;
                    }
                }
                tex.SetPixels(px);
                tex.Apply();
                outTex = SaveColorTexture(tex, $"{dir}/T_{matName}.png");
                if (wearOn)
                {
                    var mpx = new Color32[w * h];
                    for (int i = 0; i < w * h; i++)
                        mpx[i] = new Color32(0, (byte)(Mathf.Clamp01(faceAo[i]) * 255f + 0.5f), 0, (byte)(Mathf.Clamp01(faceSmooth[i]) * 255f + 0.5f));
                    maskTex = SaveDataTexture(mpx, w, $"{dir}/T_{matName}_Mask.png");
                }
            }
            // Dampen Soldier_head_normal so underlying human lips/eyelids don't emboss through the sculpted skull balaclava on close-ups
            var m = ConfigureCharacterVisibilityMaterial(head, matName, outTex, 0.24f, SoldierLookOff ? 0.042f : 0f, 0.16f);
            if (maskTex != null) UseWearMask(m, maskTex);
            return SaveMaterial(m, $"{dir}/M_{matName}.mat");
        }

        public static void BuildSoldiers()
        {
            if (Robot) { BuildRobotSoldiers(); return; } // B136: the original Kinemation robot
            ConfigureLocomotionSpeed();
            ConfigureUpscaling();
            string soldierSrc = UseKinemationDriver ? DriverPrefab : SwatPrefab;
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(soldierSrc);
            if (src == null)
            {
                Debug.LogError("[LR2] Soldier source prefab not found: " + soldierSrc);
                return;
            }
            var weapon = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/Weapons/LR2_Mk18.prefab");
            var demoCtrlType = FindType("Demo.Scripts.Runtime.Character.FPSController");
            var demoMoveType = FindType("Demo.Scripts.Runtime.Character.FPSMovement");
            var settingsType = FindType("Demo.Scripts.Runtime.Character.FPSControllerSettings");
            var moveSettingsType = FindType("Demo.Scripts.Runtime.Character.FPSMovementSettings");

            // Settings copies (keep the demo assets untouched)
            var probe = src.GetComponent(demoCtrlType);
            var probeMove = src.GetComponent(demoMoveType);
            var srcSettings = probe != null ? new SerializedObject(probe).FindProperty("settings").objectReferenceValue as ScriptableObject : null;
            var srcMove = probeMove != null ? new SerializedObject(probeMove).FindProperty("movementSettings").objectReferenceValue as ScriptableObject : null;
            ScriptableObject soldierSettings = null, moveSettings = null;
            if (srcSettings != null)
            {
                soldierSettings = SaveAsset(Object.Instantiate(srcSettings), DataDir + "/Characters/LR2_SoldierSettings.asset");
                var sso = new SerializedObject(soldierSettings);
                var list = sso.FindProperty("weaponPrefabs");
                list.ClearArray();
                string[] order =
                {
                    PrefabDir + "/Weapons/LR2_Mk18.prefab",
                    PrefabDir + "/Weapons/LR2_Mk23.prefab",
                    PrefabDir + "/Weapons/LR2_AK12.prefab",
                    PrefabDir + "/Weapons/LR2_AK74N.prefab",
                    PrefabDir + "/Weapons/LR2_FAL.prefab",
                    PrefabDir + "/Weapons/LR2_Knife.prefab",
                    PrefabDir + "/Weapons/LR2_Torch.prefab",
                    PrefabDir + "/Weapons/LR2_SVD.prefab",
                };
                int inserted = 0;
                foreach (var wPath in order)
                {
                    var wObj = AssetDatabase.LoadAssetAtPath<GameObject>(wPath);
                    if (wObj == null) continue;
                    list.InsertArrayElementAtIndex(inserted);
                    list.GetArrayElementAtIndex(inserted).objectReferenceValue = wObj;
                    inserted++;
                }
                sso.FindProperty("equipDelay").floatValue = 0.3f;
                var wbIdx = sso.FindProperty("weaponBone.index");
                if (wbIdx != null && !UseKinemationDriver) wbIdx.intValue = 46; // SWAT rig index only
                sso.ApplyModifiedPropertiesWithoutUndo();
            }
            if (srcMove != null)
            {
                moveSettings = SaveAsset(Object.Instantiate(srcMove), DataDir + "/Characters/LR2_MovementSettings.asset");
                var mso = new SerializedObject(moveSettings);
                void Gait(string n, float v, float smooth) { var p = mso.FindProperty(n); if (p == null) return; p.FindPropertyRelative("velocity").floatValue = v; if (smooth > 0f) p.FindPropertyRelative("velocitySmoothing").floatValue = smooth; }
                // B90 (user 11-19 00:13 "movement snappy, now it kinda feels sluggish"): quicker speed response (13/9/13 before)
                Gait("walking", 3.5f, 16f);   // realistic pace, snappy response
                Gait("sprinting", 6.1f, 12f);
                Gait("crouching", 2.0f, 16f);
                Gait("prone", 1.35f, 12f);     // brisk crawl + quick stance response
                void F(string n, float v) { var p = mso.FindProperty(n); if (p != null) p.floatValue = v; }
                F("jumpHeight", 5.2f);
                F("gravity", 17f);
                F("slideSpeed", 8.5f);
                F("proneTransitionDuration", 0.32f);
                var gm = mso.FindProperty("groundMask");
                if (gm != null) gm.intValue = LR2Layers.EnvironmentMask;
                mso.ApplyModifiedPropertiesWithoutUndo();
            }

            var markerMat = AssetDatabase.LoadAssetAtPath<Material>(FxDir + "/Materials/M_FriendlyMarker.mat");
            var regular = AssetDatabase.LoadAssetAtPath<BotDifficulty>(DataDir + "/AI/BotDifficulty_Regular.asset");

            foreach (bool player in new[] { true, false })
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(src);
                PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                go.name = player ? "LR2_Soldier_Player" : "LR2_Soldier_Bot";
                go.layer = LR2Layers.Character;

                var pi = FindType("UnityEngine.InputSystem.PlayerInput");
                if (pi != null) foreach (var c in go.GetComponentsInChildren(pi, true)) Object.DestroyImmediate(c);

                var demoCtrl = go.GetComponent(demoCtrlType);
                var demoMove = go.GetComponent(demoMoveType);
                if (demoCtrl != null) Object.DestroyImmediate(demoCtrl);
                var move = go.AddComponent<SoldierMovement>();
                if (demoMove != null)
                {
                    CopyMatchingFields(demoMove, move);
                    Object.DestroyImmediate(demoMove);
                }
                if (moveSettings != null) SetField(move, "movementSettings", moveSettings);

                var cc = go.GetComponent<CharacterController>();
                cc.height = 1.8f;
                cc.radius = 0.38f;
                cc.center = new Vector3(0f, 0.92f, 0f);
                cc.stepOffset = 0.42f;
                cc.slopeLimit = 50f;
                cc.skinWidth = 0.04f;

                var fpsAnim = go.GetComponent<FPSAnimator>();
                if (fpsAnim != null)
                {
                    // Leave profile unlinked until LR2Firearm.OnEquip() links it with the weapon FPSAnimatorEntity
                    // (matches Kinemation's Swat.prefab so AdsLayerJob always receives a non-null _entity).
                    var faso = new SerializedObject(fpsAnim);
                    var ap = faso.FindProperty("animatorProfile");
                    if (ap != null) ap.objectReferenceValue = null;
                    faso.ApplyModifiedPropertiesWithoutUndo();
                }

                var playablesCtrl = go.GetComponent<FPSPlayablesController>();
                var swatUpperMask = AssetDatabase.LoadAssetAtPath<AvatarMask>(DataDir + "/Weapons/LR2_Swat_UpperBody.mask");
                if (!UseKinemationDriver && playablesCtrl != null && swatUpperMask != null) playablesCtrl.upperBodyMask = swatUpperMask;

                if (go.GetComponent<WeaponAntiClip>() == null) go.AddComponent<WeaponAntiClip>();

                var combatant = go.AddComponent<Combatant>();
                var health = go.AddComponent<Health>();
                health.MaxHealth = 100f;
                health.MaxArmor = 50f; // B74 (user 11-18 04:30): 100 HP + 50 armour = 1.5x effective health, readout stays 100
                var ctrl = go.AddComponent<SoldierController>();
                if (soldierSettings != null) SetField(ctrl, "settings", soldierSettings);

                var anim = go.GetComponent<Animator>();
                if (anim != null) anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                // Visual body: the SWAT model, posed from the (hidden) Kinemation driver every frame.
                Animator bodyAnim = anim;
                Transform bodyRoot = go.transform;
                if (UseKinemationDriver)
                {
                    var swatModel = AssetDatabase.LoadAssetAtPath<GameObject>(SwatModel);
                    if (swatModel != null && anim != null)
                    {
                        var vis = (GameObject)PrefabUtility.InstantiatePrefab(swatModel, go.transform);
                        PrefabUtility.UnpackPrefabInstance(vis, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                        vis.name = "SWAT_Visual";
                        vis.transform.localPosition = Vector3.zero;
                        vis.transform.localRotation = Quaternion.identity;
                        vis.transform.localScale = Vector3.one;
                        var visAnim = (vis.TryGetComponent<Animator>(out var hasAnimator2) ? hasAnimator2 : vis.AddComponent<Animator>());
                        visAnim.runtimeAnimatorController = null;
                        visAnim.applyRootMotion = false;
                        visAnim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                            if (!r.transform.IsChildOf(vis.transform)) r.enabled = false; // driver mannequin stays invisible
                        go.AddComponent<RetargetProxy>().Configure(anim, visAnim);
                        bodyAnim = visAnim;
                        bodyRoot = vis.transform;
                    }
                    else Debug.LogError("[LR2] SWAT visual model missing: " + SwatModel);
                }
                var ragdoll = go.AddComponent<SoldierRagdoll>();
                ragdoll.SetBones(BuildHitboxRagdoll(bodyAnim, health));
                go.AddComponent<HitReactions>();
                go.AddComponent<SoldierFoley>(); // gear/weapon rattle, breathing, effort, pain, trigger reset, mag drops
                var visuals = go.AddComponent<SoldierVisuals>();
                visuals.FriendlyMarkerMaterial = markerMat;
                var gear = MakeGear();
                visuals.SetGear(gear[0], gear[1], gear[2], gear[3]);
                visuals.ApplyMaterialsNow(player); // Pre-bake uniform & balaclava texture onto prefab so frame 0 never flashes old model textures

                var head = bodyAnim.GetBoneTransform(HumanBodyBones.Head);
                var chest = bodyAnim.GetBoneTransform(HumanBodyBones.Chest) ?? bodyAnim.GetBoneTransform(HumanBodyBones.Spine);
                var cam = go.GetComponentInChildren<Camera>(true);
                combatant.SetAimPoints(player && cam != null ? cam.transform : head, head, chest);

                // First-person: hide the head mesh (shadows only).
                var hidden = bodyRoot.GetComponentsInChildren<Renderer>(true).Where(r => r.name.ToLowerInvariant().Contains("head")).ToArray();
                var cso = new SerializedObject(ctrl);
                var hp = cso.FindProperty("firstPersonHidden");
                hp.arraySize = hidden.Length;
                for (int i = 0; i < hidden.Length; i++) hp.GetArrayElementAtIndex(i).objectReferenceValue = hidden[i];
                cso.FindProperty("eyeSocket").objectReferenceValue = head;
                cso.ApplyModifiedPropertiesWithoutUndo();

                foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) r.updateWhenOffscreen = true;

                if (cam != null)
                {
                    if (!UseKinemationDriver) cam.transform.localPosition = new Vector3(0.001f, 0.037f, 0.065f); // driver keeps Kinemation's ADS-aligned camera
                    var camCtrl = cam.GetComponent<FPSCameraController>();
                    if (camCtrl != null)
                    {
                        var ccso = new SerializedObject(camCtrl);
                        var fovSpd = ccso.FindProperty("fovSpeed");
                        if (fovSpd != null) fovSpd.floatValue = 8f;
                        var easeFunc = ccso.FindProperty("fovEaseMode.easeFunc");
                        // Start-up value only: LR2Firearm.UpdateFieldOfView sets the speed and LR2's fast-start curve on every aim change.
                        if (easeFunc != null) easeFunc.enumValueIndex = 1; // EEaseFunc.Sine
                        ccso.ApplyModifiedPropertiesWithoutUndo();
                    }
                    if (cam.GetComponent<BodycamRig>() == null) cam.gameObject.AddComponent<BodycamRig>(); // B186: bots run BodycamRig too

                    var hd = (cam.TryGetComponent<HDAdditionalCameraData>(out var hasHDAdditionalCameraData3) ? hasHDAdditionalCameraData3 : cam.gameObject.AddComponent<HDAdditionalCameraData>());
                    hd.allowDynamicResolution = true;
                    hd.allowDeepLearningSuperSampling = true;
                    hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;
                    hd.TAAQuality = HDAdditionalCameraData.TAAQualityLevel.High;
                    hd.taaSharpenStrength = 0.65f;
                    hd.stopNaNs = true;
                    hd.dithering = true;
                    cam.fieldOfView = 90f;
                    cam.nearClipPlane = 0.015f; // B180: same as the robot soldier (LR2ContentBuilder.Robot)
                    if (player)
                    {
                        cam.gameObject.tag = "MainCamera";
                        if (cam.GetComponent<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();
                        cam.gameObject.SetActive(true);
                        cam.enabled = true;
                    }
                    else
                    {
                        var al = cam.GetComponent<AudioListener>();
                        if (al != null) Object.DestroyImmediate(al);
                        cam.gameObject.SetActive(true);
                        cam.enabled = false;
                    }
                }

                if (player)
                {
                    go.AddComponent<PlayerInputSource>();
                    combatant.IsLocalPlayer = true;
                }
                else
                {
                    var agent = go.AddComponent<NavMeshAgent>();
                    agent.radius = 0.35f;
                    agent.height = 1.8f;
                    agent.speed = 5f;
                    agent.acceleration = 40f;
                    agent.angularSpeed = 720f;
                    agent.stoppingDistance = 0.5f;
                    agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
                    var bot = go.AddComponent<BotController>();
                    bot.Difficulty = regular;
                    combatant.IsBot = true;
                }

                SavePrefab(go, $"{PrefabDir}/Characters/{(player ? "LR2_Soldier_Player" : "LR2_Soldier_Bot")}.prefab");
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[LR2] Soldier prefabs built (player + bot share the SWAT FPS rig, hitbox ragdoll, AK-12).");
        }

        private static List<RagdollBone> BuildHitboxRagdoll(Animator anim, Health health)
        {
            var result = new List<RagdollBone>();
            if (anim == null) return result;
            var bodies = new Dictionary<HumanBodyBones, Rigidbody>();

            Transform B(HumanBodyBones b) => LR2Bones.Get(anim, b); // B136: humanoid or the generic robot
            void Add(HumanBodyBones bone, HumanBodyBones childBone, HitZone zone, float mass, float radiusMeters, bool box)
            {
                var t = B(bone);
                if (t == null) return;
                var child = B(childBone);
                float scale = Mathf.Max(0.0001f, t.lossyScale.x);
                Vector3 toChild = child != null ? t.InverseTransformPoint(child.position) : new Vector3(0f, 0.15f / scale, 0f);
                Collider col;
                if (bone == HumanBodyBones.Head)
                {
                    var s = t.gameObject.AddComponent<SphereCollider>();
                    s.radius = 0.115f / scale;
                    s.center = new Vector3(0f, 0.07f / scale, 0.015f / scale);
                    col = s;
                }
                else if (box)
                {
                    var bx = t.gameObject.AddComponent<BoxCollider>();
                    float len = toChild.magnitude;
                    bx.center = toChild * 0.5f;
                    bx.size = new Vector3(0.34f / scale, Mathf.Max(len, 0.12f / scale), 0.22f / scale);
                    col = bx;
                }
                else
                {
                    var cap = t.gameObject.AddComponent<CapsuleCollider>();
                    Vector3 a = new Vector3(Mathf.Abs(toChild.x), Mathf.Abs(toChild.y), Mathf.Abs(toChild.z));
                    cap.direction = a.x > a.y ? (a.x > a.z ? 0 : 2) : (a.y > a.z ? 1 : 2);
                    cap.center = toChild * 0.5f;
                    cap.height = toChild.magnitude + radiusMeters * 2f / scale;
                    cap.radius = radiusMeters / scale;
                    col = cap;
                }
                t.gameObject.layer = LR2Layers.Hitbox;
                var rb = t.gameObject.AddComponent<Rigidbody>();
                rb.mass = mass;
                rb.isKinematic = true;
                rb.interpolation = RigidbodyInterpolation.None;
                var hb = t.gameObject.AddComponent<Hitbox>();
                hb.Configure(health, zone);
                bodies[bone] = rb;
                result.Add(new RagdollBone { body = rb, collider = col });
            }

            Add(HumanBodyBones.Hips, HumanBodyBones.Spine, HitZone.LowerTorso, 12f, 0.12f, true);
            Add(HumanBodyBones.Chest, HumanBodyBones.Neck, HitZone.UpperTorso, 14f, 0.14f, true);
            Add(HumanBodyBones.Head, HumanBodyBones.Head, HitZone.Head, 5f, 0.11f, false);
            Add(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HitZone.Arm, 2.5f, 0.055f, false);
            Add(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HitZone.Arm, 2.5f, 0.055f, false);
            Add(HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, HitZone.Arm, 1.8f, 0.045f, false);
            Add(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, HitZone.Arm, 1.8f, 0.045f, false);
            Add(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HitZone.Leg, 7f, 0.085f, false);
            Add(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HitZone.Leg, 7f, 0.085f, false);
            Add(HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HitZone.Leg, 4f, 0.065f, false);
            Add(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HitZone.Leg, 4f, 0.065f, false);

            // Joints: connect each body to its nearest parent body.
            foreach (var kv in bodies)
            {
                if (kv.Key == HumanBodyBones.Hips) continue;
                Transform p = kv.Value.transform.parent;
                Rigidbody parentBody = null;
                while (p != null && parentBody == null)
                {
                    parentBody = p.GetComponent<Rigidbody>();
                    p = p.parent;
                }
                if (parentBody == null) continue;
                var j = kv.Value.gameObject.AddComponent<CharacterJoint>();
                j.connectedBody = parentBody;
                j.enableProjection = true;
                bool limb = kv.Key != HumanBodyBones.Chest && kv.Key != HumanBodyBones.Head;
                j.lowTwistLimit = new SoftJointLimit { limit = limb ? -70f : -20f };
                j.highTwistLimit = new SoftJointLimit { limit = limb ? 40f : 20f };
                j.swing1Limit = new SoftJointLimit { limit = limb ? 60f : 25f };
                j.swing2Limit = new SoftJointLimit { limit = limb ? 30f : 25f };
            }
            return result;
        }

        // =====================================================================================================
        // 6. Data presets: bot difficulties, match settings, UI theme + fonts
        // =====================================================================================================
        public static void BuildData()
        {
            void Diff(string name, Vector2 reaction, float aimSpeed, float err, float settle, float decay, float head, float tol,
                float aggr, float strafe, float slide, float flank, float crouch, Vector2Int burst, float detect = 1f, float composure = 0.25f,
                float overshoot = 0.16f, float preFire = 0.05f)
            {
                var d = LoadOrCreate<BotDifficulty>($"{DataDir}/AI/BotDifficulty_{name}.asset");
                d.displayName = name;
                d.reactionTime = reaction;
                d.aimSpeed = aimSpeed;
                d.initialAimError = err;
                d.settledAimError = settle;
                d.errorDecay = decay;
                d.headshotChance = head;
                d.fireTolerance = tol;
                d.aggression = aggr;
                d.strafeChance = strafe;
                d.slideChance = slide;
                d.flankChance = flank;
                d.crouchPeekChance = crouch;
                d.burstSize = burst;
                d.visionRange = 75f;
                d.detectionSpeed = detect;
                d.composure = composure;
                d.overshootChance = overshoot;
                d.preFireChance = preFire;
                EditorUtility.SetDirty(d);
            }
            // D61 (user 11-18 "even the veteran bot seems too easy ... it rarely wins"): the detection meter needed ~0.75 s at
            // 20 m before a Veteran even reacted, and stress/strafe/movement stacked ~5 deg of error in a real fight. Per-preset
            // detection speed and composure; Veteran also reacts a little faster and settles tighter.
            // 5-tier humanlike + Robot ladder: Recruit (genuine beginner/noob human, wide flicks & slow reaction) -> Veteran (1:1 Tokey) -> God (pro-human reflexes >=155ms, still 100% humanlike)
            Diff("Recruit", new Vector2(0.58f, 0.86f), 4.2f, 6.8f, 1.55f, 1.25f, 0.06f, 4.8f, 0.35f, 0.14f, 0f, 0.08f, 0.04f, new Vector2Int(2, 4), 0.72f, 0.06f, 0.1f, 0f);
            Diff("Regular", new Vector2(0.4f, 0.58f), 6.1f, 4.6f, 0.88f, 2.1f, 0.13f, 3.8f, 0.51f, 0.35f, 0.09f, 0.22f, 0.12f, new Vector2Int(3, 5), 1.13f, 0.25f, 0.15f, 0.13f);
            Diff("Hardened", new Vector2(0.29f, 0.43f), 7.8f, 3.4f, 0.54f, 2.8f, 0.2f, 3f, 0.69f, 0.61f, 0.19f, 0.38f, 0.2f, new Vector2Int(3, 7), 1.45f, 0.45f, 0.22f, 0.27f);
            Diff("Veteran", new Vector2(0.19f, 0.30f), 9.6f, 2.5f, 0.32f, 3.5f, 0.28f, 2.2f, 0.88f, 0.88f, 0.3f, 0.55f, 0.28f, new Vector2Int(4, 8), 1.9f, 0.66f, 0.28f, 0.42f);
            Diff("God", new Vector2(0.155f, 0.215f), 11.8f, 1.6f, 0.18f, 4.4f, 0.34f, 1.5f, 0.94f, 0.92f, 0.38f, 0.68f, 0.34f, new Vector2Int(5, 10), 2.35f, 0.92f, 0.34f, 0.52f);
            // B123 (user 11-19 "vet is vastly more superior ... let the skill gap between each setting be somewhat similar"):
            // one skill dial from Recruit (a little less helpless) to Veteran (trimmed a little); Regular and Hardened sit where
            // a duel model of these formulas gives every adjacent pair the same edge (~91 %), not 96/94/92 %.
            // B89 (user 11-19 00:13): overshoot chance and pre-fire chance (last two values): pros flick faster, so they
            // overshoot more often, and they pre-fire corners and time shots to the arrival of a flick.

            void Match(string file, string display, string desc, GameModeType mode, int limit, float time, int friendly, int enemy, float countdown = 5f, float respawn = 3f, int orbs = 2, float orbInt = 30f)
            {
                var m = LoadOrCreate<MatchSettings>($"{DataDir}/Game/{file}.asset");
                m.displayName = display;
                m.description = desc;
                m.mode = mode;
                m.scoreLimit = limit;
                m.timeLimitSeconds = time;
                m.countdownSeconds = countdown;
                m.respawnDelay = respawn;
                m.friendlyBots = friendly;
                m.enemyBots = enemy;
                m.spawnOrbs = true;
                m.maxOrbs = orbs;
                m.orbSpawnInterval = orbInt;
                EditorUtility.SetDirty(m);
            }
            Match("MatchSettings_Duel", "1v1 Deathmatch", "1v1 Deathmatch against an adaptive enemy operator. First to 15 kills.", GameModeType.Duel, 15, 480f, 0, 1);
            Match("MatchSettings_CTF", "Capture The Flag", "Rotating strategic flag mode with proximity capture boost and team options (Half & Half 50/50, Squads, FFA, Pack, Co-op).", GameModeType.CaptureTheFlag, 25, 480f, 1, 3);
            Match("MatchSettings_FFA", "Free For All", "You against three bots. First to 20 kills.", GameModeType.FreeForAll, 20, 600f, 0, 3);
            Match("MatchSettings_TDM", "Team Deathmatch", "You and a bot squadmate against two bots. First team to 40.", GameModeType.TeamDeathmatch, 40, 600f, 1, 2);
            Match("MatchSettings_AimLab", "Aim Lab", "Stationary side-by-side drone shootout against a rival bot. Most drone kills wins.", GameModeType.AimLab, 30, 60f, 0, 1, 3f, 1f, 5, 0.25f);

            // Fonts + theme
            var theme = LoadOrCreate<UITheme>(ResDir + "/UITheme.asset");
            theme.headingFont = MakeFont("Assets/Level/Bebas-Regular.otf", "Assets/LR2/UI/Fonts/LR2_Bebas SDF.asset");
            theme.bodyFont = MakeFont("Assets/LR2/UI/Fonts/BarlowCondensed-SemiBold.ttf", "Assets/LR2/UI/Fonts/LR2_Barlow SDF.asset");
            theme.numberFont = MakeFont("Assets/LR2/UI/Fonts/Rajdhani-Bold.ttf", "Assets/LR2/UI/Fonts/LR2_Rajdhani SDF.asset");
            EditorUtility.SetDirty(theme);
            AssetDatabase.SaveAssets();
            Debug.Log("[LR2] Data presets built (4 bot difficulties, 3 match modes, UI theme + fonts).");
        }

        private static TMP_FontAsset MakeFont(string fontPath, string assetPath)
        {
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
            if (existing != null) return existing;
            var font = AssetDatabase.LoadAssetAtPath<Font>(fontPath);
            if (font == null)
            {
                Debug.LogWarning("[LR2] Font not found: " + fontPath);
                return null;
            }
            var fa = TMP_FontAsset.CreateFontAsset(font);
            if (fa == null) return null;
            EnsureFolder(System.IO.Path.GetDirectoryName(assetPath));
            AssetDatabase.CreateAsset(fa, assetPath);
            if (fa.atlasTextures != null)
                foreach (var tex in fa.atlasTextures)
                    if (tex != null)
                    {
                        tex.name = fa.name + " Atlas";
                        AssetDatabase.AddObjectToAsset(tex, fa);
                    }
            if (fa.material != null)
            {
                fa.material.name = fa.name + " Material";
                AssetDatabase.AddObjectToAsset(fa.material, fa);
            }
            EditorUtility.SetDirty(fa);
            return fa;
        }

        // =====================================================================================================
        // 7. Gameplay prefabs: seeker drone (legacy orb) + ammo crate
        // =====================================================================================================
        public static void BuildGameplayPrefabs()
        {
            string matDir = FxDir + "/Materials";
            var body = SaveMaterial(NewLit(new Color(0.09f, 0.1f, 0.11f), 0.62f, 1f), matDir + "/M_Drone_Body.mat");
            var eye = SaveMaterial(NewEmissive(new Color(1f, 0.4f, 0.1f), new Color(1f, 0.35f, 0.08f), 9000f), matDir + "/M_Drone_Eye.mat");
            var crateMat = SaveMaterial(NewLit(new Color(0.19f, 0.24f, 0.15f), 0.36f, 0.34f), matDir + "/M_AmmoCrate.mat");
            var crateDarkMat = SaveMaterial(NewLit(new Color(0.13f, 0.16f, 0.11f), 0.30f, 0.28f), matDir + "/M_AmmoCrate_Dark.mat");
            var cratePolymerMat = SaveMaterial(NewLit(new Color(0.08f, 0.09f, 0.095f), 0.24f, 0.12f), matDir + "/M_AmmoCrate_Polymer.mat");
            var crateLatchMat = SaveMaterial(NewLit(new Color(0.32f, 0.34f, 0.36f), 0.52f, 0.82f), matDir + "/M_AmmoCrate_Latch.mat");
            var crateStencilTex = EnsureAmmoCrateStencilTexture();
            var crateStencilMatRaw = NewLit(Color.white, 0.34f, 0.28f);
            if (crateStencilTex != null) crateStencilMatRaw.SetTexture("_BaseColorMap", crateStencilTex);
            var crateStencilMat = SaveMaterial(crateStencilMatRaw, matDir + "/M_AmmoCrate_Stencil.mat");
            var stripMat = SaveMaterial(NewEmissive(new Color(0.18f, 1f, 0.42f), new Color(0.18f, 1f, 0.38f), 2200f), matDir + "/M_AmmoCrate_Strip.mat");

            // Seeker drone
            var drone = new GameObject("LR2_OrbDrone");
            drone.layer = LR2Layers.Hitbox; // raycast-hittable, never blocks movement
            var sphere = drone.AddComponent<SphereCollider>();
            sphere.radius = 0.32f;
            var shell = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(shell.GetComponent<Collider>());
            shell.name = "Shell";
            shell.transform.SetParent(drone.transform, false);
            shell.transform.localScale = Vector3.one * 0.55f;
            shell.GetComponent<Renderer>().sharedMaterial = body;
            var spinner = new GameObject("Spinner").transform;
            spinner.SetParent(drone.transform, false);
            for (int i = 0; i < 4; i++)
            {
                var e = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(e.GetComponent<Collider>());
                e.name = "Eye" + i;
                e.transform.SetParent(spinner, false);
                float a = i * 90f * Mathf.Deg2Rad;
                e.transform.localPosition = new Vector3(Mathf.Cos(a) * 0.27f, 0f, Mathf.Sin(a) * 0.27f);
                e.transform.localRotation = Quaternion.Euler(0f, -i * 90f, 0f);
                e.transform.localScale = new Vector3(0.05f, 0.05f, 0.16f);
                e.GetComponent<Renderer>().sharedMaterial = eye;
            }
            var glowGo = new GameObject("Glow");
            glowGo.transform.SetParent(drone.transform, false);
            var glow = glowGo.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.45f, 0.15f);
            glow.range = 6f;
            glow.lightUnit = LightUnit.Lumen;
            glow.intensity = 2500f;
            glow.shadows = LightShadows.None;
            glowGo.AddComponent<HDAdditionalLightData>();
            var c = drone.AddComponent<Combatant>();
            c.DisplayName = "SEEKER DRONE";
            c.Team = TeamId.Hostile;
            var h = drone.AddComponent<Health>();
            h.MaxHealth = 60f;
            h.Regenerate = false;
            var orb = drone.AddComponent<OrbDrone>();
            orb.ExplosionPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/FX/FX_Explosion_Small.prefab");
            SetField(orb, "spinner", spinner);
            SetField(orb, "glow", glow);
            SavePrefab(drone, PrefabDir + "/Enemies/LR2_OrbDrone.prefab");

            // Ammo crate — NATO olive-drab steel & reinforced polymer tactical munitions hard-case (no wooden box)
            var crate = new GameObject("LR2_AmmoCrate");
            crate.layer = LR2Layers.IgnoreRaycast;
            var trigger = crate.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(1.8f, 1.6f, 1.8f);
            trigger.center = new Vector3(0f, 0.8f, 0f);
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = "Box";
            box.transform.SetParent(crate.transform, false);
            box.transform.localPosition = new Vector3(0f, 0.245f, 0f);
            box.transform.localScale = new Vector3(0.94f, 0.49f, 0.52f);
            var boxRenderer = box.GetComponent<Renderer>();
            boxRenderer.sharedMaterial = crateMat;
            boxRenderer.enabled = false;
            box.layer = LR2Layers.Default;

            var visual = new GameObject("CrateMesh");
            visual.transform.SetParent(crate.transform, false);
            visual.layer = LR2Layers.Default;
            GameObject CratePart(string partName, PrimitiveType prim, Vector3 pos, Vector3 scale, Material mat, Vector3 euler = default)
            {
                var p = GameObject.CreatePrimitive(prim);
                p.name = partName;
                Object.DestroyImmediate(p.GetComponent<Collider>());
                p.transform.SetParent(visual.transform, false);
                p.transform.localPosition = pos;
                p.transform.localRotation = Quaternion.Euler(euler);
                p.transform.localScale = scale;
                p.layer = LR2Layers.Default;
                var r = p.GetComponent<Renderer>();
                if (r != null) r.sharedMaterial = mat;
                return p;
            }

            // 1. Four rubber feet flush at y = 0.000
            foreach (float fx in new[] { -0.39f, 0.39f })
            foreach (float fz in new[] { -0.20f, 0.20f })
                CratePart($"Foot_{fx:0}_{fz:0}", PrimitiveType.Cube, new Vector3(fx, 0.015f, fz), new Vector3(0.11f, 0.03f, 0.10f), cratePolymerMat);

            // 2. Lower olive-drab steel hull + lower/upper stiffening flanges
            CratePart("HullBody", PrimitiveType.Cube, new Vector3(0f, 0.195f, 0f), new Vector3(0.88f, 0.33f, 0.46f), crateMat);
            CratePart("LowerRim", PrimitiveType.Cube, new Vector3(0f, 0.045f, 0f), new Vector3(0.91f, 0.030f, 0.49f), crateDarkMat);
            CratePart("UpperRim", PrimitiveType.Cube, new Vector3(0f, 0.352f, 0f), new Vector3(0.915f, 0.026f, 0.495f), crateDarkMat);
            // Weatherproof black rubber gasket seal between hull and lid
            CratePart("LidGasket", PrimitiveType.Cube, new Vector3(0f, 0.370f, 0f), new Vector3(0.905f, 0.014f, 0.485f), cratePolymerMat);

            // 3. Stepped overhanging reinforced lid + top crown + recessed stacking channels
            CratePart("LidMain", PrimitiveType.Cube, new Vector3(0f, 0.422f, 0f), new Vector3(0.935f, 0.092f, 0.515f), crateMat);
            CratePart("LidCrown", PrimitiveType.Cube, new Vector3(0f, 0.476f, 0f), new Vector3(0.76f, 0.018f, 0.38f), crateDarkMat);
            foreach (float rx in new[] { -0.32f, 0.32f })
                CratePart($"LidRib_{rx:0.0}", PrimitiveType.Cube, new Vector3(rx, 0.476f, 0f), new Vector3(0.055f, 0.022f, 0.47f), cratePolymerMat);

            // 4. Eight molded black polymer corner bumpers (bottom & lid corners)
            foreach (float cx in new[] { -0.455f, 0.455f })
            foreach (float cz in new[] { -0.248f, 0.248f })
            {
                CratePart($"CornerBot_{cx:0.0}_{cz:0.0}", PrimitiveType.Cube, new Vector3(cx, 0.068f, cz), new Vector3(0.062f, 0.095f, 0.062f), cratePolymerMat);
                CratePart($"CornerTop_{cx:0.0}_{cz:0.0}", PrimitiveType.Cube, new Vector3(cx, 0.432f, cz), new Vector3(0.068f, 0.088f, 0.068f), cratePolymerMat);
            }

            // 5. Structural vertical stiffening ribs on front/back and sides
            foreach (float rx in new[] { -0.32f, 0.32f })
            foreach (float rz in new[] { -0.236f, 0.236f })
                CratePart($"SideRib_{rx:0.0}_{rz:0.0}", PrimitiveType.Cube, new Vector3(rx, 0.195f, rz), new Vector3(0.042f, 0.285f, 0.022f), crateDarkMat);
            foreach (float rx in new[] { -0.445f, 0.445f })
            foreach (float rz in new[] { -0.14f, 0.14f })
                CratePart($"EndRib_{rx:0.0}_{rz:0.0}", PrimitiveType.Cube, new Vector3(rx, 0.195f, rz), new Vector3(0.020f, 0.285f, 0.042f), crateDarkMat);

            // 6. Front heavy steel draw-latches + rear piano hinges
            foreach (float lx in new[] { -0.26f, 0.26f })
            {
                CratePart($"LatchBack_{lx:0.0}", PrimitiveType.Cube, new Vector3(lx, 0.355f, -0.256f), new Vector3(0.072f, 0.135f, 0.024f), cratePolymerMat);
                CratePart($"LatchClasp_{lx:0.0}", PrimitiveType.Cube, new Vector3(lx, 0.352f, -0.268f), new Vector3(0.046f, 0.105f, 0.018f), crateLatchMat);
                CratePart($"LatchPull_{lx:0.0}", PrimitiveType.Cube, new Vector3(lx, 0.295f, -0.274f), new Vector3(0.056f, 0.022f, 0.022f), crateLatchMat);
                CratePart($"RearHinge_{lx:0.0}", PrimitiveType.Cube, new Vector3(lx, 0.368f, 0.256f), new Vector3(0.085f, 0.075f, 0.026f), crateLatchMat);
            }

            // 7. Two folding steel + rubber-grip side carry handles
            foreach (float sx in new[] { -1f, 1f })
            {
                float bx = sx * 0.452f;
                float gx = sx * 0.478f;
                CratePart($"HandleMount_{sx:0}", PrimitiveType.Cube, new Vector3(bx, 0.265f, 0f), new Vector3(0.026f, 0.055f, 0.22f), cratePolymerMat);
                CratePart($"HandleArmF_{sx:0}", PrimitiveType.Cube, new Vector3(sx * 0.468f, 0.228f, -0.085f), new Vector3(0.028f, 0.088f, 0.018f), crateLatchMat);
                CratePart($"HandleArmB_{sx:0}", PrimitiveType.Cube, new Vector3(sx * 0.468f, 0.228f, 0.085f), new Vector3(0.028f, 0.088f, 0.018f), crateLatchMat);
                CratePart($"HandleGrip_{sx:0}", PrimitiveType.Cylinder, new Vector3(gx, 0.188f, 0f), new Vector3(0.026f, 0.095f, 0.026f), cratePolymerMat, new Vector3(90f, 0f, 0f));
            }

            // 8. Crisp NATO stenciled placard plates (top lid + front + back)
            CratePart("StencilTop", PrimitiveType.Quad, new Vector3(0f, 0.487f, 0f), new Vector3(0.56f, 0.28f, 1f), crateStencilMat, new Vector3(90f, 0f, 0f));
            CratePart("StencilFront", PrimitiveType.Quad, new Vector3(0f, 0.185f, -0.233f), new Vector3(0.52f, 0.24f, 1f), crateStencilMat, Vector3.zero);
            CratePart("StencilBack", PrimitiveType.Quad, new Vector3(0f, 0.185f, 0.233f), new Vector3(0.52f, 0.24f, 1f), crateStencilMat, new Vector3(0f, 180f, 0f));

            // 9. Compact recessed front status LED bezel + ready indicator light
            CratePart("StatusBezel", PrimitiveType.Cube, new Vector3(0f, 0.365f, -0.256f), new Vector3(0.24f, 0.044f, 0.024f), cratePolymerMat);
            var strip = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(strip.GetComponent<Collider>());
            strip.name = "Strip";
            strip.transform.SetParent(crate.transform, false);
            strip.transform.localPosition = new Vector3(0f, 0.365f, -0.268f);
            strip.transform.localScale = new Vector3(0.18f, 0.016f, 0.012f);
            strip.GetComponent<Renderer>().sharedMaterial = stripMat;
            var lgo = new GameObject("Indicator");
            lgo.transform.SetParent(crate.transform, false);
            lgo.transform.localPosition = new Vector3(0f, 0.52f, -0.34f);
            var il = lgo.AddComponent<Light>();
            il.type = LightType.Point;
            il.color = new Color(0.25f, 1f, 0.45f);
            il.range = 2.2f;
            il.lightUnit = LightUnit.Lumen;
            il.intensity = 220f;
            il.shadows = LightShadows.None;
            lgo.AddComponent<HDAdditionalLightData>();
            var ac = crate.AddComponent<AmmoCrate>();
            SetField(ac, "indicator", il);
            SetField(ac, "indicatorRenderer", strip.GetComponent<Renderer>());
            box.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Metal;
            var cratePrefab = SavePrefab(crate, PrefabDir + "/Props/LR2_AmmoCrate.prefab");
            BuildGrenadeStationPrefab(cratePrefab, matDir);
            AssetDatabase.SaveAssets();
            Debug.Log("[LR2] Gameplay prefabs built (seeker drone, NATO tactical ammo crate, grenade station).");
        }

        /// <summary>
        /// B331: the one grenade recharge station per map. The ammo crate body with an amber strip and light and a FRAG
        /// stencil, so it reads apart from the green-lit ammo crates at range; AmmoCrate kind Grenade, 45 s shared cooldown.
        /// </summary>
        private static void BuildGrenadeStationPrefab(GameObject cratePrefab, string matDir)
        {
            if (cratePrefab == null) return;
            var go = (GameObject)Object.Instantiate(cratePrefab);
            go.name = "LR2_GrenadeStation";
            var amberStrip = SaveMaterial(NewEmissive(new Color(1f, 0.62f, 0.12f), new Color(1f, 0.55f, 0.1f), 2400f), matDir + "/M_GrenadeStation_Strip.mat");
            var stencilTex = EnsureAmmoCrateStencilTexture(grenade: true);
            var stencilRaw = NewLit(Color.white, 0.34f, 0.28f);
            if (stencilTex != null) stencilRaw.SetTexture("_BaseColorMap", stencilTex);
            var stencilMat = SaveMaterial(stencilRaw, matDir + "/M_GrenadeStation_Stencil.mat");
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name == "Strip") r.sharedMaterial = amberStrip;
                else if (r.name.StartsWith("Stencil")) r.sharedMaterial = stencilMat;
            }
            var light = go.GetComponentInChildren<Light>(true);
            if (light != null) light.color = new Color(1f, 0.6f, 0.18f);
            var ac = go.GetComponent<AmmoCrate>();
            if (ac != null)
            {
                var so = new SerializedObject(ac);
                so.FindProperty("kind").enumValueIndex = (int)AmmoCrate.Kind.Grenade;
                so.FindProperty("rounds").intValue = 0;
                so.FindProperty("armor").floatValue = 0f;
                so.FindProperty("cooldown").floatValue = 45f;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            SavePrefab(go, PrefabDir + "/Props/LR2_GrenadeStation.prefab");
        }

        /// <summary>Generates a crisp 512x256 weathered olive-steel NATO stencil placard for LR2_AmmoCrate.</summary>
        private static Texture2D EnsureAmmoCrateStencilTexture(bool grenade = false)
        {
            const string dir = "Assets/LR2/Materials/Generated";
            string path = dir + (grenade ? "/T_GrenadeStation_Stencil.png" : "/T_AmmoCrate_Stencil.png");
            EnsureFolder(dir);

            const int W = 512, H = 256;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, true);
            var px = new Color32[W * H];
            Color oliveBase = new Color(0.17f, 0.22f, 0.14f, 1f);
            Color oliveLight = new Color(0.22f, 0.27f, 0.18f, 1f);
            Color stencilYellow = new Color(0.90f, 0.78f, 0.34f, 1f);
            Color stencilCream = new Color(0.86f, 0.84f, 0.72f, 1f);
            Color borderDark = new Color(0.10f, 0.13f, 0.08f, 1f);

            // Brushed weathered olive steel base
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float u = x / (float)W, v = y / (float)H;
                float grain = Mathf.PerlinNoise(u * 42f, v * 10f) * 0.55f + Mathf.PerlinNoise(u * 14f + 5f, v * 14f + 2f) * 0.45f;
                Color c = Color.Lerp(oliveBase, oliveLight, grain);
                // subtle edge wear darkening
                float edge = Mathf.Min(Mathf.Min(x, W - 1 - x), Mathf.Min(y, H - 1 - y));
                if (edge < 10) c = Color.Lerp(borderDark, c, edge / 10f);
                px[y * W + x] = c;
            }

            void FillRect(int x0, int y0, int w, int h, Color col, float alpha = 1f)
            {
                int x1 = Mathf.Clamp(x0 + w, 0, W), y1 = Mathf.Clamp(y0 + h, 0, H);
                x0 = Mathf.Clamp(x0, 0, W); y0 = Mathf.Clamp(y0, 0, H);
                for (int yy = y0; yy < y1; yy++)
                for (int xx = x0; xx < x1; xx++)
                {
                    float wear = Mathf.PerlinNoise(xx * 0.11f + 3.1f, yy * 0.11f + 7.7f);
                    float a = alpha * (wear < 0.18f ? 0.45f : 1f);
                    Color dst = px[yy * W + xx];
                    px[yy * W + xx] = Color.Lerp(dst, col, a);
                }
            }

            // Stencil outer double frame with corner gaps
            FillRect(18, 18, W - 36, 5, stencilYellow, 0.90f);
            FillRect(18, H - 23, W - 36, 5, stencilYellow, 0.90f);
            FillRect(18, 18, 5, H - 36, stencilYellow, 0.90f);
            FillRect(W - 23, 18, 5, H - 36, stencilYellow, 0.90f);
            // Top/bottom yellow tactical hazard bar strips
            for (int hx = 34; hx < W - 54; hx += 28)
                FillRect(hx, 30, 16, 6, stencilYellow, 0.72f);

            // Three vertical NATO rifle cartridge silhouettes on the left panel
            void DrawCartridge(int cx, int cy)
            {
                FillRect(cx - 8, cy, 16, 4, stencilYellow, 0.95f);       // rim
                FillRect(cx - 7, cy + 5, 14, 48, stencilYellow, 0.95f);  // brass case
                FillRect(cx - 5, cy + 53, 10, 10, stencilYellow, 0.95f); // shoulder
                FillRect(cx - 4, cy + 63, 8, 14, stencilCream, 0.95f);   // neck
                FillRect(cx - 3, cy + 77, 6, 12, stencilCream, 0.95f);   // bullet ogive
                FillRect(cx - 2, cy + 89, 4, 9, stencilCream, 0.95f);
                FillRect(cx - 1, cy + 98, 2, 6, stencilCream, 0.95f);    // tip
            }
            // B331 grenade station: three frag silhouettes (round body, spoon, ring) in place of the cartridges
            void DrawFrag(int cx, int cy)
            {
                for (int yy = -26; yy <= 26; yy++)
                {
                    int half = Mathf.RoundToInt(Mathf.Sqrt(Mathf.Max(0f, 26f * 26f - yy * yy)) * 0.62f);
                    FillRect(cx - half, cy + 34 + yy, half * 2, 1, stencilYellow, 0.95f);
                }
                FillRect(cx - 5, cy + 60, 10, 8, stencilCream, 0.95f);   // fuze head
                FillRect(cx + 3, cy + 22, 5, 44, stencilCream, 0.95f);   // spoon down the side
                FillRect(cx - 12, cy + 66, 7, 3, stencilCream, 0.95f);   // pull ring
                FillRect(cx - 14, cy + 60, 3, 8, stencilCream, 0.95f);
            }
            if (grenade) { DrawFrag(66, 70); DrawFrag(102, 70); DrawFrag(138, 70); }
            else
            {
                DrawCartridge(66, 76);
                DrawCartridge(98, 76);
                DrawCartridge(130, 76);
            }
            // Vertical divider between icon and stencil typography
            FillRect(160, 56, 4, 148, stencilYellow, 0.78f);

            // 5x7 pixel stencil font renderer (y grows upward in Texture2D)
            string[] Glyph(char ch) => ch switch
            {
                'A' => new[] { ".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" },
                'M' => new[] { "#...#", "##.##", "#.#.#", "#...#", "#...#", "#...#", "#...#" },
                'O' => new[] { ".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." },
                'R' => new[] { "####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#" },
                'E' => new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#####" },
                'S' => new[] { ".####", "#....", "#....", ".###.", "....#", "....#", "####." },
                'U' => new[] { "#...#", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." },
                'P' => new[] { "####.", "#...#", "#...#", "####.", "#....", "#....", "#...." },
                'L' => new[] { "#....", "#....", "#....", "#....", "#....", "#....", "#####" },
                'Y' => new[] { "#...#", "#...#", ".#.#.", "..#..", "..#..", "..#..", "..#.." },
                'N' => new[] { "#...#", "##..#", "#.#.#", "#..##", "#...#", "#...#", "#...#" },
                'T' => new[] { "#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.." },
                'F' => new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#...." },
                'G' => new[] { ".###.", "#...#", "#....", "#.###", "#...#", "#...#", ".###." },
                'H' => new[] { "#...#", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" },
                'D' => new[] { "####.", "#...#", "#...#", "#...#", "#...#", "#...#", "####." },
                '5' => new[] { "#####", "#....", "####.", "....#", "....#", "#...#", ".###." },
                '6' => new[] { ".###.", "#....", "####.", "#...#", "#...#", "#...#", ".###." },
                '4' => new[] { "#...#", "#...#", "#...#", "#####", "....#", "....#", "....#" },
                '.' => new[] { ".....", ".....", ".....", ".....", ".....", ".##..", ".##.." },
                '/' => new[] { "....#", "...#.", "...#.", "..#..", ".#...", ".#...", "#...." },
                '-' => new[] { ".....", ".....", ".....", "#####", ".....", ".....", "....." },
                _ => new[] { ".....", ".....", ".....", ".....", ".....", ".....", "....." }
            };

            void DrawText(string text, int startX, int topY, int scale, Color col)
            {
                int cursor = startX;
                foreach (char ch in text)
                {
                    var g = Glyph(ch);
                    for (int row = 0; row < 7; row++)
                    for (int colIdx = 0; colIdx < 5; colIdx++)
                        if (g[row][colIdx] == '#')
                            FillRect(cursor + colIdx * scale, topY - (row + 1) * scale, scale, scale, col, 0.94f);
                    cursor += (ch == '.' ? 4 : 6) * scale;
                }
            }

            if (grenade)
            {
                DrawText("FRAG", 184, 214, 11, stencilYellow);
                DrawText("HAND GRENADE - HE", 184, 122, 3, stencilCream);
                DrawText("RESUPPLY", 184, 86, 4, stencilYellow);
            }
            else
            {
                DrawText("AMMO", 184, 214, 11, stencilYellow);
                DrawText("5.56 / 5.45 NATO", 184, 122, 3, stencilCream);
                DrawText("RESUPPLY", 184, 86, 4, stencilYellow);
            }

            tex.SetPixels32(px);
            tex.Apply(true, false);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp != null)
            {
                imp.sRGBTexture = true;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.filterMode = FilterMode.Bilinear;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>B429: logs procedural part counts for all 5 special weapons without modifying existing Guns[] or scenes.</summary>
        public static void ReportSpecialWeaponParts()
        {
            for (int i = 1; i <= LR2.Weapons.Special.LR2SpecialWeapons.Count; i++)
            {
                var kind = (LR2.Weapons.Special.SpecialWeaponKind)i;
                var built = LR2.Weapons.Special.LR2SpecialGunMeshes.GetGun(kind);
                Debug.Log($"[LR2] B429 {LR2.Weapons.Special.LR2SpecialWeapons.DisplayName(kind)}: {built.partCount} parts, donor {LR2.Weapons.Special.LR2SpecialWeapons.DonorPoseName(kind)}");
            }
        }
    }
}
