#if UNITY_EDITOR
using System.Collections.Generic;
using Demo.Scripts.Runtime.AttachmentSystem;
using LR2.FX;
using LR2.Weapons;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using static LR2.EditorTools.LR2EditorUtil;

namespace LR2.EditorTools
{
    /// <summary>
    /// B242: everything the weapon effects v2 need from the editor, so that a player build keeps it (D60: materials made with
    /// "new Material" at runtime lose their shader variants; these are saved assets). Called from LR2ContentBuilder:
    /// <see cref="AddMuzzleFlashV2"/> from BuildFx (adds the "V2" group to the FX_MuzzleFlash prefab) and
    /// <see cref="FillLibrary"/> from BuildRuntimeFxLibrary (fills the new fields of LR2FxLibrary).
    /// Needs LR2FxTextures.cs and LR2FxTextures.Unity.cs (the procedural texture generator) in this folder.
    /// </summary>
    public static class LR2WeaponFxBuilder
    {
        public const string TexDir = "Assets/LR2/Generated/FX";
        private const string ResDir = "Assets/LR2/Resources/LR2/FX";

        // ---------------------------------------------------------------------------------------------- textures

        public static Texture2D Tex(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "/" + name + ".png");

        /// <summary>Writes the effect atlases once (about 1.3 s of maths, 3 to 5 times that under Mono). Skips when they exist.</summary>
        public static void EnsureTextures(bool force = false)
        {
            if (!force && Tex("T_MuzzleFlashAtlas") != null && Tex("T_GasAtlas") != null && Tex("T_SparkStreak") != null && Tex("T_HeatGlowRamp") != null)
                return;
            LR2FxTexturesUnity.BuildAll(TexDir);
            AssetDatabase.Refresh();
        }

        [MenuItem("LR2/FX/Rebuild weapon FX textures and library")]
        public static void MenuRebuild()
        {
            EnsureTextures(true);
            var lib = LoadOrCreate<LR2FxLibrary>("Assets/LR2/Resources/LR2/FXLibrary.asset");
            FillLibrary(lib);
            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();
            Debug.Log("[LR2] Weapon FX v2 textures and library rebuilt. Run LR2/Build FX to refresh the muzzle flash prefab.");
        }

        // ---------------------------------------------------------------------------------------------- library

        public static Material SmokeLitMaterial()
        {
            EnsureTextures();
            var shader = Shader.Find("LR2/ParticleLit");
            if (shader == null)
            {
                Debug.LogError("[LR2] Shader LR2/ParticleLit not found: add Assets/LR2/Shaders/LR2_ParticleLit.shader first.");
                return null;
            }
            var m = new Material(shader) { name = "M_FX_SmokeLit" };
            m.SetTexture("_MainTex", Tex("T_GasAtlas"));   // sixteen different soft puffs; the smoke atlas is one puff over time
            m.SetColor("_Color", new Color(0.88f, 0.88f, 0.90f, 1f));
            m.SetFloat("_AlphaScale", 1.0f);       // the gas atlas is dense (about 0.8 in the middle of a puff); tune here
            m.SetFloat("_SunScale", 1f);
            m.SetFloat("_AmbientScale", 1f);
            m.SetFloat("_SoftFade", 0.08f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.renderQueue = 3000;
            return SaveMaterial(m, ResDir + "/M_FX_SmokeLit.mat");
        }

        public static void FillLibrary(LR2FxLibrary lib)
        {
            if (lib == null) return;
            EnsureTextures();

            lib.smokeLit = SmokeLitMaterial();
            lib.smokeLitTiles = new Vector2Int(4, 4);
            // B352: what a broken wall shows inside
            const string env = "Assets/LR2/Materials/Environment/M_LR2_";
            Material Env(string n) => AssetDatabase.LoadAssetAtPath<Material>(env + n + ".mat");
            lib.wallCoreRed = Env("WallCoreBrick");
            lib.wallCoreGrey = Env("WallCoreGrey");
            lib.wallMortar = Env("WallMortar");
            lib.wallPiece = Env("WallPiece");
            lib.wallCoat = Env("WT_RubbleCoat");
            lib.wallBareBrick = Env("WT_Brick");
            lib.wallSplinter = Env("RS_FloorPlanks");
            BuildScopeGlass(lib);   // B294
            BuildSightMirror(lib);  // B297
            BuildSuppressorSteel(lib);  // B298

            // Heat glow: LR2GunFx draws the gun's own meshes around the muzzle a second time with LR2/HeatGlow (see the shader).
            // The tube mesh of the first version is not used any more; the library keeps the reference so old assets load.
            lib.barrelGlowMesh = SaveAsset(MakeTube(14), ResDir + "/Mesh_BarrelGlowTube.asset");
            var glowShader = Shader.Find("LR2/HeatGlow");
            if (glowShader != null)
                lib.barrelGlowMat = SaveMaterial(new Material(glowShader), ResDir + "/M_FX_BarrelGlow.mat");
            else
                Debug.LogError("[LR2WeaponFxBuilder] Shader LR2/HeatGlow not found: no barrel glow.");

            FillTracer(lib);

            // ornament: oval chain link (also the pin ring), a tag, steel and brass
            lib.ornamentLinkMesh = SaveAsset(MakeLink(), ResDir + "/Mesh_OrnamentLink.asset");
            lib.ornamentTagMesh = SaveAsset(MakeTag(), ResDir + "/Mesh_OrnamentTag.asset");
            lib.ornamentChainMat = SaveMaterial(NewLit(new Color(0.58f, 0.59f, 0.62f), 0.78f, 1f), ResDir + "/M_Ornament_Chain.mat");
            lib.ornamentTagMat = SaveMaterial(NewLit(new Color(0.46f, 0.35f, 0.16f), 0.52f, 0.9f), ResDir + "/M_Ornament_Tag.mat");
            EditorUtility.SetDirty(lib);
        }

        /// <summary>B273: the material of the burning rounds. Its numbers are the defaults of the shader.</summary>
        public static void FillTracer(LR2FxLibrary lib)
        {
            var shader = Shader.Find("LR2/Tracer");
            if (shader == null) { Debug.LogError("[LR2WeaponFxBuilder] Shader LR2/Tracer not found: the old tracers stay."); return; }
            lib.tracer = SaveMaterial(new Material(shader), ResDir + "/M_FX_Tracer2.mat");
            EditorUtility.SetDirty(lib);
        }

        /// <summary>Batch entry (with -quit): only the tracer material and the numbers of the guns, without building anything else anew.</summary>
        public static void RefreshTracersAndHandling()
        {
            FillTracer(LoadOrCreate<LR2FxLibrary>("Assets/LR2/Resources/LR2/FXLibrary.asset"));
            AssetDatabase.SaveAssets();
            LR2ContentBuilder.RefreshHandlingData();
        }

        // ---------------------------------------------------------------------------------------------- muzzle point

        /// <summary>
        /// B242/B237: puts a gun's "Muzzle" point on the barrel line. LR2ContentBuilder places it from the gun's bounding
        /// box (front end, a quarter of the half height above the middle); on the rifles that is about 3 cm under the barrel
        /// (run b242_fx6, side views), so the flash, the tracer, the smoke and the heat glow started under the barrel.
        /// Here the front 12 mm of the bare gun (no attachments, no LR2 add-ons) are read from the meshes: that is the last
        /// ring of the muzzle device, and its middle is the bore. A pistol's front end is the slide, the barrel and the frame
        /// together, so its bore is taken 12 mm (at most 35 % of the height) under the top of the slide.
        /// Only looks move: shots are traced from the eye, and the laser has its own emitter.
        /// </summary>
        public static bool SeatMuzzleOnBore(GameObject gunGo, Transform muzzle, bool pistol, out string report)
        {
            report = "no gun or no muzzle";
            if (gunGo == null || muzzle == null) return false;
            Vector3 fwd = muzzle.forward;
            Vector3 up = Vector3.ProjectOnPlane(gunGo.transform.up, fwd).normalized;
            Vector3 right = Vector3.Cross(up, fwd).normalized;
            Vector3 origin = gunGo.transform.position;
            var points = new List<Vector3>(8192);
            foreach (var r in gunGo.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                if (r.GetComponentInParent<BaseAttachment>(true) != null || r.transform.IsChildOf(muzzle)) continue;
                bool addOn = false;
                for (Transform t = r.transform; t != null && t != gunGo.transform; t = t.parent)
                    if (t.name.StartsWith("LR2_", System.StringComparison.Ordinal)) { addOn = true; break; }
                if (addOn) continue;
                try
                {
                    if (r is SkinnedMeshRenderer smr)
                    {
                        if (smr.sharedMesh == null) continue;
                        // Baked with the scale, the vertices are in the renderer's own space: the full matrix takes them to the
                        // world. (With position and rotation only, a mesh under a 100x import scale came out at a hundredth of
                        // its size: run b242_fx7 put four of the five muzzle points in wrong places.)
                        var bake = new Mesh();
                        smr.BakeMesh(bake, true);
                        var m = smr.transform.localToWorldMatrix;
                        foreach (var v in bake.vertices) points.Add(m.MultiplyPoint3x4(v));
                        Object.DestroyImmediate(bake);
                    }
                    else
                    {
                        var mf = r.GetComponent<MeshFilter>();
                        if (mf == null || mf.sharedMesh == null) continue;
                        var m = r.transform.localToWorldMatrix;
                        using (var data = Mesh.AcquireReadOnlyMeshData(mf.sharedMesh))
                        {
                            var verts = new Unity.Collections.NativeArray<Vector3>(data[0].vertexCount, Unity.Collections.Allocator.Temp);
                            data[0].GetVertices(verts);
                            foreach (var v in verts) points.Add(m.MultiplyPoint3x4(v));
                            verts.Dispose();
                        }
                    }
                }
                catch (System.Exception e) { Debug.LogWarning($"[LR2WeaponFxBuilder] muzzle point: cannot read {r.name}: {e.Message}"); }
            }
            if (points.Count < 50)
            {
                report = $"only {points.Count} vertices read";
                return false;
            }
            float front = float.NegativeInfinity, rear = float.PositiveInfinity;
            foreach (var p in points)
            {
                float along = Vector3.Dot(p - origin, fwd);
                front = Mathf.Max(front, along);
                rear = Mathf.Min(rear, along);
            }
            float gunLength = front - rear;
            if (gunLength < (pistol ? 0.12f : 0.35f) || gunLength > 1.4f)
            {
                report = $"the meshes read are {gunLength * 1000f:0} mm long along the barrel, not a gun: kept";
                return false;
            }
            float minR = float.PositiveInfinity, maxR = float.NegativeInfinity, minU = float.PositiveInfinity, maxU = float.NegativeInfinity;
            int count = 0;
            foreach (var p in points)
            {
                Vector3 rel = p - origin;
                if (Vector3.Dot(rel, fwd) < front - 0.012f) continue;
                float pr = Vector3.Dot(rel, right), pu = Vector3.Dot(rel, up);
                minR = Mathf.Min(minR, pr); maxR = Mathf.Max(maxR, pr);
                minU = Mathf.Min(minU, pu); maxU = Mathf.Max(maxU, pu);
                count++;
            }
            float w = maxR - minR, h = maxU - minU;
            // a muzzle device is 12 to 50 mm across; a pistol's front end (slide over frame) is up to 70 mm high
            if (count < 8 || w < 0.010f || h < 0.010f || w > 0.05f || h > (pistol ? 0.07f : 0.05f))
            {
                report = $"front end not a muzzle device ({count} vertices, {w * 1000f:0} x {h * 1000f:0} mm): kept";
                return false;
            }
            float boreU = pistol ? maxU - Mathf.Min(0.012f, h * 0.35f) : (minU + maxU) * 0.5f;
            Vector3 bore = origin + fwd * front + right * ((minR + maxR) * 0.5f) + up * boreU;
            Vector3 moved = bore - muzzle.position;
            muzzle.position = bore;
            report = $"moved {Vector3.Dot(moved, right) * 1000f:+0.0;-0.0} mm right, {Vector3.Dot(moved, up) * 1000f:+0.0;-0.0} mm up, " +
                     $"{Vector3.Dot(moved, fwd) * 1000f:+0.0;-0.0} mm forward; front end {w * 1000f:0} x {h * 1000f:0} mm from {count} vertices";
            return true;
        }

        /// <summary>Runs <see cref="SeatMuzzleOnBore"/> on every weapon prefab (for prefabs built before it existed).</summary>
        [MenuItem("LR2/FX/Seat muzzle points on the barrel")]
        public static void SeatMuzzlesOnBore()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/LR2/Prefabs/Weapons" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var contents = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var gun = contents != null ? contents.GetComponent<LR2Firearm>() : null;
                    if (gun == null || gun.Muzzle == null || gun.Muzzle == gun.transform) continue;
                    bool pistol = gun.Definition != null && gun.Definition.weaponClass == WeaponClass.Pistol;
                    bool ok = SeatMuzzleOnBore(contents, gun.Muzzle, pistol, out string report);
                    Debug.Log($"[LR2WeaponFxBuilder] {System.IO.Path.GetFileNameWithoutExtension(path)} muzzle point: {report}");
                    if (ok) PrefabUtility.SaveAsPrefabAsset(contents, path);
                }
                finally
                {
                    if (contents != null) PrefabUtility.UnloadPrefabContents(contents);
                }
            }
        }

        // ---------------------------------------------------------------------------------------------- muzzle flash v2

        /// <summary>
        /// Adds the "V2" group to the FX_MuzzleFlash prefab under construction and wires the MuzzleFlash component. The old
        /// particle systems are in <paramref name="legacyRoot"/>; the light stays on the root and is shared.
        /// Atlas rows (top row first): A side jets, B front stars, C round blobs, D tiny dim puffs. Frame number is
        /// row * 4 + column; a system names its row and shows one frame of it per particle (see Sheet).
        /// </summary>
        // B291: 2.2 and a front star of 13 to 20 cm until 12-18. In the pictures of hud16 the flash of a bare muzzle was a few thin
        // orange shards beside the sight; the user had not seen a flash at all.
        private const float FlashIntensity = 4.5f;
        private static readonly Vector2 FrontStarSize = new Vector2(0.20f, 0.30f);
        // B291: at the hip the muzzle is behind the handguard and the left arm for the player's eye (pictures of hud17: only the
        // side jets were seen). The star sits ahead of the muzzle device and is wide enough to rise over the gun's outline.
        private const float FrontStarAhead = 0.06f;

        public static void AddMuzzleFlashV2(GameObject flashRoot, MuzzleFlash component, GameObject legacyRoot, string matDir)
        {
            EnsureTextures();
            var mFlash = SaveMaterial(NewParticle(Tex("T_MuzzleFlashAtlas"), new Color(1f, 0.9f, 0.76f), FlashIntensity, true), matDir + "/M_FX_MuzzleFlashV2.mat");
            var mSpark = SaveMaterial(NewParticle(Tex("T_SparkStreak"), new Color(1f, 0.8f, 0.5f), 3.5f, true), matDir + "/M_FX_SparkV2.mat");

            var v2 = new GameObject("V2");
            v2.transform.SetParent(flashRoot.transform, false);
            var normal = new List<MuzzleFlash.EmitSlot>();
            var suppressed = new List<MuzzleFlash.EmitSlot>();

            // front star (row B), faces the camera, rolls with the prefab's random roll and its own start rotation
            var front = NewPS(v2.transform, "FlashFront", mFlash, true, new Vector2(0.026f, 0.034f), Vector2.zero, FrontStarSize, 0f);
            front.transform.localPosition = new Vector3(0f, 0f, FrontStarAhead);
            SetStartRotationRandom(front);
            Sheet(front, 4, 1);
            FadeOut(front, 0.55f);
            normal.Add(Slot(front, 1, 1));

            // two side jets (row A) in planes through the bore, a quarter turn apart; the muzzle is at x = 40/256 of the frame,
            // so the quad centre sits 0.344 of its size ahead of the muzzle (size about 0.30 m -> 0.10 m)
            for (int k = 0; k < 2; k++)
            {
                var jet = NewPS(v2.transform, k == 0 ? "FlashJetA" : "FlashJetB", mFlash, true, new Vector2(0.024f, 0.030f), Vector2.zero, new Vector2(0.26f, 0.34f), 0f);
                jet.transform.localPosition = new Vector3(0f, 0f, 0.10f);
                jet.transform.localRotation = Quaternion.AngleAxis(90f * k, Vector3.forward) * Quaternion.Euler(0f, -90f, 0f);
                jet.GetComponent<ParticleSystemRenderer>().alignment = ParticleSystemRenderSpace.Local;
                Sheet(jet, 4, 0);
                FadeOut(jet, 0.5f);
                normal.Add(Slot(jet, 1, 1));
            }

            // 3 to 5 spark streaks
            var sparks = NewPS(v2.transform, "Sparks", mSpark, false, new Vector2(0.06f, 0.14f), new Vector2(6f, 14f), new Vector2(0.012f, 0.022f), 0.5f);
            Cone(sparks, 16f, 0.006f);
            FadeOut(sparks, 0.3f);
            var sr = sparks.GetComponent<ParticleSystemRenderer>();
            sr.renderMode = ParticleSystemRenderMode.Stretch;
            sr.velocityScale = 0.03f;
            sr.lengthScale = 2.2f;
            normal.Add(Slot(sparks, 3, 5));

            // No smoke puff (user 12-15: "its blocking the view", "not smoke"); run the effects builder to drop it from the prefab.

            AddSuppressedFlash(v2.transform, mFlash, mSpark, suppressed, out var first);
            component.ConfigureV2(legacyRoot, v2, normal.ToArray(), suppressed.ToArray());
            component.ConfigureSuppressedFirst(first);
        }

        /// <summary>
        /// B291: what a suppressed shot shows. Every shot: a small orange pop (row C, 8 to 12 cm) and at most one spark. The first
        /// shot after a pause: a dull orange ball (row C, 16 to 22 cm) and two to four sparks. A bare muzzle shows 26 to 34 cm.
        /// The first sizes (5 to 8 cm and 10 to 14 cm, from written descriptions) could not be seen in the pictures of hud16.
        /// </summary>
        private static void AddSuppressedFlash(Transform v2, Material mFlash, Material mSpark, List<MuzzleFlash.EmitSlot> every, out MuzzleFlash.EmitSlot[] first)
        {
            var pop = NewPS(v2, "SuppressedPop", mFlash, true, new Vector2(0.020f, 0.028f), Vector2.zero, new Vector2(0.08f, 0.12f), 0f);
            pop.transform.localPosition = new Vector3(0f, 0f, 0.04f);
            var popMain = pop.main;
            popMain.startColor = new Color(1f, 0.6f, 0.3f, 0.8f);
            SetStartRotationRandom(pop);
            Sheet(pop, 4, 2);
            FadeOut(pop, 0.6f);
            every.Add(Slot(pop, 1, 1));

            var sparks = NewPS(v2, "SuppressedSparks", mSpark, false, new Vector2(0.05f, 0.11f), new Vector2(5f, 11f), new Vector2(0.010f, 0.017f), 0.5f);
            Cone(sparks, 9f, 0.004f);
            FadeOut(sparks, 0.3f);
            var sr = sparks.GetComponent<ParticleSystemRenderer>();
            sr.renderMode = ParticleSystemRenderMode.Stretch;
            sr.velocityScale = 0.03f;
            sr.lengthScale = 2.2f;
            every.Add(Slot(sparks, 0, 1));

            var ball = NewPS(v2, "SuppressedFirst", mFlash, true, new Vector2(0.026f, 0.034f), Vector2.zero, new Vector2(0.16f, 0.22f), 0f);
            ball.transform.localPosition = new Vector3(0f, 0f, 0.06f);
            var main = ball.main;
            main.startColor = new Color(1f, 0.66f, 0.36f, 0.9f);   // burns cooler and poorer in air than at a bare muzzle: orange, not white
            SetStartRotationRandom(ball);
            Sheet(ball, 4, 2);
            FadeOut(ball, 0.6f);
            first = new[] { Slot(ball, 1, 1), Slot(pop, 1, 1), Slot(sparks, 2, 4) };
        }

        /// <summary>
        /// B291 batch entry (with -quit not needed, it exits): rebuilds only the suppressed part of the saved FX_MuzzleFlash
        /// prefab, so nothing else of the effects is built anew:
        /// <c>-batchmode -executeMethod LR2.EditorTools.LR2WeaponFxBuilder.RefreshSuppressedFlashBatch</c>.
        /// </summary>
        public static void RefreshSuppressedFlashBatch()
        {
            int code = 0;
            try
            {
                string path = null;
                foreach (var guid in AssetDatabase.FindAssets("FX_MuzzleFlash t:Prefab", new[] { "Assets/LR2" }))
                {
                    string p = AssetDatabase.GUIDToAssetPath(guid);
                    if (System.IO.Path.GetFileNameWithoutExtension(p) == "FX_MuzzleFlash") { path = p; break; }
                }
                if (path == null) throw new System.Exception("FX_MuzzleFlash.prefab not found");
                var root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    var flash = root.GetComponent<MuzzleFlash>();
                    var v2 = root.transform.Find("V2");
                    if (flash == null || v2 == null) throw new System.Exception("the prefab has no MuzzleFlash or no V2 group");
                    Material mFlash = null, mSpark = null;
                    var old = v2.Find("SuppressedPop");
                    if (old != null) mFlash = old.GetComponent<ParticleSystemRenderer>().sharedMaterial;
                    var oldSparks = v2.Find("Sparks");
                    if (oldSparks != null) mSpark = oldSparks.GetComponent<ParticleSystemRenderer>().sharedMaterial;
                    if (mFlash == null || mSpark == null) throw new System.Exception("the materials of the flash were not found in the prefab");
                    foreach (string n in new[] { "SuppressedPop", "SuppressedSparks", "SuppressedFirst" })
                    {
                        var t = v2.Find(n);
                        if (t != null) Object.DestroyImmediate(t.gameObject);
                    }
                    // the bare muzzle: brighter, and a wider front star
                    mFlash.SetFloat("_Intensity", FlashIntensity);
                    EditorUtility.SetDirty(mFlash);
                    var front = v2.Find("FlashFront");
                    if (front != null)
                    {
                        front.localPosition = new Vector3(0f, 0f, FrontStarAhead);
                        Sheet(front.GetComponent<ParticleSystem>(), 4, 1);
                        foreach (string jn in new[] { "FlashJetA", "FlashJetB" })
                        {
                            var jt = v2.Find(jn);
                            if (jt != null) Sheet(jt.GetComponent<ParticleSystem>(), 4, 0);
                        }
                        var fm = front.GetComponent<ParticleSystem>().main;
                        fm.startSize = new ParticleSystem.MinMaxCurve(FrontStarSize.x, FrontStarSize.y);
                        fm.startLifetime = new ParticleSystem.MinMaxCurve(0.026f, 0.034f);
                    }
                    var every = new List<MuzzleFlash.EmitSlot>();
                    AddSuppressedFlash(v2, mFlash, mSpark, every, out var first);
                    var so = new SerializedObject(flash);
                    WriteSlots(so.FindProperty("suppressedSlots"), every.ToArray());
                    WriteSlots(so.FindProperty("suppressedFirstSlots"), first);
                    so.ApplyModifiedPropertiesWithoutUndo();
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    Debug.Log($"[LR2] B291 suppressed flash: {path}, every shot {every.Count} systems, first shot {first.Length}");
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
                AssetDatabase.SaveAssets();
            }
            catch (System.Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        /// <summary>
        /// B294 (user 12-18: "when not ads, make the acog sight reflect stuff. like glass", "not too much, faint realistic
        /// reflection.", "raytraced."): the glass of a scope lens as a lit surface, so it takes the reflections HDRP makes for
        /// every lit surface (ray traced in the modes that trace them). Nearly black (one looks into a dark tube), very smooth,
        /// and it mirrors about 8 % of the light head-on, more at a slant, a little violet (3 % could not be seen). Uncoated glass
        /// mirrors 4 %; a lens with good coatings under 1 %, which would not be seen at all.
        /// </summary>
        public static void BuildScopeGlass(LR2FxLibrary lib)
        {
            if (lib == null) return;
            var (discImg, domeImg) = LR2FxTextures.ScopeGlass();
            var disc = LR2FxTexturesUnity.Save(discImg, TexDir + "/T_ScopeGlassDisc.png", LR2FxTexturesUnity.Kind.ColorAlpha);
            var dome = LR2FxTexturesUnity.Save(domeImg, TexDir + "/T_ScopeGlassDome.png", LR2FxTexturesUnity.Kind.NormalMap);
            var m = NewLit(new Color(0.006f, 0.007f, 0.009f, 1f), 0.94f, 0f, disc, dome);
            m.name = "M_FX_ScopeGlass";
            m.SetFloat("_MaterialID", 4f);                                  // specular colour
            m.SetColor("_SpecularColor", new Color(0.30f, 0.25f, 0.34f, 1f));   // 0.032 (hud17) and 0.085 (hud18): the lens was a black hole in every picture.
            // One glass face gives 4 %; a scope has many faces and a coating that sends back violet, and the sky it mirrors at dusk is dim
            m.SetFloat("_EnergyConservingSpecularColor", 1f);
            m.SetFloat("_AlphaCutoffEnable", 1f);
            m.SetFloat("_AlphaCutoff", 1f - 0.482f / 0.75f);              // LR2ScopeView sets it per scope from the lens radius
            m.SetFloat("_DoubleSidedEnable", 1f);
            m.SetFloat("_DoubleSidedNormalMode", 0f);                       // flip: lit right from both sides of the plane
            m.SetFloat("_ReceivesSSR", 1f);
            m.SetFloat("_SupportDecals", 0f);                               // no blood or bullet marks on the lens
            m.enableInstancing = true;
            UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(m);
            lib.scopeGlass = SaveMaterial(m, ResDir + "/M_FX_ScopeGlass.mat");
            EditorUtility.SetDirty(lib);
            Debug.Log($"[LR2] B294 scope glass: {AssetDatabase.GetAssetPath(lib.scopeGlass)}, keywords {string.Join(" ", lib.scopeGlass.shaderKeywords)}");
        }

        /// <summary>
        /// B297: the mirror on the pane of a see-through sight (<see cref="LR2.Weapons.LR2SightMirror"/>). HDRP Lit, transparent,
        /// with nothing of its own colour (alpha 0.02) and its mirror light kept whatever the alpha ("preserve specular
        /// lighting"): the pane stays clear and adds what it mirrors. Drawn after the tint of the pane (+18) and before the
        /// aiming mark (+20).
        /// </summary>
        public static void BuildSightMirror(LR2FxLibrary lib)
        {
            if (lib == null) return;
            var m = NewLit(new Color(0f, 0f, 0f, 0.02f), 0.95f, 0f);
            m.name = "M_FX_SightMirror";
            m.SetFloat("_MaterialID", 4f);                                  // specular colour
            m.SetColor("_SpecularColor", new Color(0.16f, 0.22f, 0.42f, 1f));   // blue, as an anti-reflective coating (hud30); LR2SightMirror sets it per sight by the eye's distance
            m.SetFloat("_EnergyConservingSpecularColor", 1f);
            m.SetFloat("_SurfaceType", 1f);                                 // transparent
            m.SetFloat("_BlendMode", 0f);                                   // alpha
            m.SetFloat("_EnableBlendModePreserveSpecularLighting", 1f);
            m.SetFloat("_EnableFogOnTransparent", 0f);
            m.SetFloat("_TransparentZWrite", 0f);
            m.SetFloat("_AlphaCutoffEnable", 0f);
            m.SetFloat("_DoubleSidedEnable", 1f);
            m.SetFloat("_DoubleSidedNormalMode", 0f);
            // hud23 (user 12-18: "the tracers are visible when shot at the sky ... but not visible in short dis specially while ads"):
            // a transparent that receives SSR gets HDRP's transparent depth prepass, which writes the depth of the pane; every
            // tracer, flash, spark and drop behind the window then failed the depth test. The pane mirrors the sky and the probes.
            m.SetFloat("_ReceivesSSRTransparent", 0f);
            m.SetFloat("_TransparentDepthPrepassEnable", 0f);
            m.SetFloat("_SupportDecals", 0f);
            m.SetFloat("_TransparentSortPriority", 19f);
            m.enableInstancing = true;
            UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(m);
            m.SetShaderPassEnabled("TransparentDepthPrepass", false);
            lib.sightMirror = SaveMaterial(m, ResDir + "/M_FX_SightMirror.mat");
            EditorUtility.SetDirty(lib);
            Debug.Log($"[LR2] B297 sight mirror: {AssetDatabase.GetAssetPath(lib.sightMirror)}, queue {lib.sightMirror.renderQueue}, depth prepass {lib.sightMirror.GetShaderPassEnabled("TransparentDepthPrepass")}, keywords {string.Join(" ", lib.sightMirror.shaderKeywords)}");
        }

        /// <summary>
        /// B298: the steel of the suppressor that LR2SuppressorPart builds for the guns without one of their own (AK-74N, FAL, SVD):
        /// dark phosphated steel, as rough as the pack's own suppressors, no pictures (the part is a turned tube with its own grooves).
        /// </summary>
        public static void BuildSuppressorSteel(LR2FxLibrary lib)
        {
            if (lib == null) return;
            var m = NewLit(new Color(0.052f, 0.052f, 0.056f, 1f), 0.38f, 0.82f);
            m.name = "M_FX_SuppressorSteel";
            m.enableInstancing = true;
            UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(m);
            lib.suppressorSteel = SaveMaterial(m, ResDir + "/M_FX_SuppressorSteel.mat");
            EditorUtility.SetDirty(lib);
            Debug.Log($"[LR2] B298 suppressor steel: {AssetDatabase.GetAssetPath(lib.suppressorSteel)}");
        }

        /// <summary>B297 and B298 batch entry: <c>-batchmode -executeMethod LR2.EditorTools.LR2WeaponFxBuilder.BuildSightMirrorBatch</c>.</summary>
        public static void BuildSightMirrorBatch()
        {
            int code = 0;
            try
            {
                var lib = AssetDatabase.LoadAssetAtPath<LR2FxLibrary>("Assets/LR2/Resources/LR2/FXLibrary.asset");
                if (lib == null) throw new System.Exception("FXLibrary.asset not found");
                BuildSightMirror(lib);
                BuildSuppressorSteel(lib);
                AssetDatabase.SaveAssets();
                if (lib.suppressorSteel == null) { Debug.LogError("[LR2] B298: suppressor steel missing"); code = 1; }
                if (lib.sightMirror == null) { Debug.LogError("[LR2] B297: sight mirror material missing"); code = 1; }
            }
            catch (System.Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        /// <summary>B294 batch entry: the scope glass alone:
        /// <c>-batchmode -executeMethod LR2.EditorTools.LR2WeaponFxBuilder.BuildScopeGlassBatch</c>.</summary>
        public static void BuildScopeGlassBatch()
        {
            int code = 0;
            try
            {
                var lib = AssetDatabase.LoadAssetAtPath<LR2FxLibrary>("Assets/LR2/Resources/LR2/FXLibrary.asset");
                if (lib == null) throw new System.Exception("FXLibrary.asset not found");
                BuildScopeGlass(lib);
                AssetDatabase.SaveAssets();
                if (lib.scopeGlass == null) { Debug.LogError("[LR2] B294: scope glass material missing"); code = 1; }
            }
            catch (System.Exception e) { Debug.LogException(e); code = 1; }
            EditorApplication.Exit(code);
        }

        private static void WriteSlots(SerializedProperty list, MuzzleFlash.EmitSlot[] slots)
        {
            list.arraySize = slots.Length;
            for (int i = 0; i < slots.Length; i++)
            {
                var e = list.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("system").objectReferenceValue = slots[i].system;
                e.FindPropertyRelative("count").vector2IntValue = slots[i].count;
            }
        }

        private static MuzzleFlash.EmitSlot Slot(ParticleSystem ps, int min, int max)
        {
            return new MuzzleFlash.EmitSlot { system = ps, count = new Vector2Int(min, max) };
        }

        /// <summary>A looping system with no emission of its own (MuzzleFlash calls Emit on every shot).</summary>
        private static ParticleSystem NewPS(Transform parent, string name, Material mat, bool localSpace, Vector2 life, Vector2 speed,
            Vector2 size, float gravity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 1f;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = localSpace ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;    // MuzzleFlash shrinks the V2 group in ADS
            main.startLifetime = new ParticleSystem.MinMaxCurve(life.x, life.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.startRotation = 0f;
            main.startColor = Color.white;
            main.gravityModifier = gravity;
            main.maxParticles = 24;
            var em = ps.emission;
            em.rateOverTime = 0f;
            var shape = ps.shape;
            shape.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        private static void Cone(ParticleSystem ps, float angle, float radius)
        {
            var sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = angle;
            sh.radius = radius;
        }

        private static void SetStartRotationRandom(ParticleSystem ps)
        {
            var main = ps.main;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        }

        /// <summary>One row of the sheet (0 = the top row); every particle shows one frame of that row, picked at random, for its
        /// whole life. B291: until 12-18 the row was picked with startFrame as a share of the whole sheet (0.25 to 0.495 for row B).
        /// In the pictures of hud17 and hud19 (Unity 7 beta) every system showed a frame of row A whatever its share was: the
        /// front star and the suppressed pop drew a side flash, so no star was ever seen. A row index and a frame share within the
        /// row leave nothing to read two ways.</summary>
        private static void Sheet(ParticleSystem ps, int tiles, int row)
        {
            var s = ps.textureSheetAnimation;
            s.enabled = true;
            s.mode = ParticleSystemAnimationMode.Grid;
            s.numTilesX = tiles;
            s.numTilesY = tiles;
            s.animation = ParticleSystemAnimationType.SingleRow;
            s.rowMode = ParticleSystemAnimationRowMode.Custom;
            s.rowIndex = row;
            s.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
            s.startFrame = new ParticleSystem.MinMaxCurve(0f);
            s.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0.999f);   // two constants: one frame per particle
            s.cycleCount = 1;
        }

        /// <summary>Alpha 1 at birth, 0 at death; size 1 at birth, <paramref name="endSize"/> at death.</summary>
        private static void FadeOut(ParticleSystem ps, float endSize)
        {
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.4f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, endSize));
        }

        // ---------------------------------------------------------------------------------------------- meshes

        /// <summary>Collects triangles and fixes their winding from the expected outward normal, so no winding is guessed.</summary>
        private sealed class MeshBuilder
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<Vector3> N = new List<Vector3>();
            public readonly List<Vector2> UV = new List<Vector2>();
            public readonly List<int> T = new List<int>();

            public int Add(Vector3 p, Vector3 n, Vector2 uv)
            {
                V.Add(p); N.Add(n); UV.Add(uv);
                return V.Count - 1;
            }

            public void Tri(int a, int b, int c)
            {
                Vector3 cross = Vector3.Cross(V[b] - V[a], V[c] - V[a]);
                if (Vector3.Dot(cross, N[a] + N[b] + N[c]) < 0f) { int t = b; b = c; c = t; }
                T.Add(a); T.Add(b); T.Add(c);
            }

            public void Quad(int a, int b, int c, int d)   // a-b-c-d around the quad
            {
                Tri(a, b, c);
                Tri(a, c, d);
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(V);
                m.SetNormals(N);
                m.SetUVs(0, UV);
                m.SetTriangles(T, 0);
                m.RecalculateBounds();
                return m;
            }
        }

        /// <summary>Open tube of radius 1 from z = -1 (rear, u = 0) to z = 0 (muzzle, u = 1).</summary>
        private static Mesh MakeTube(int sides)
        {
            var b = new MeshBuilder();
            for (int i = 0; i <= sides; i++)
            {
                float a = i / (float)sides * Mathf.PI * 2f;
                var dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                b.Add(dir + new Vector3(0f, 0f, -1f), dir, new Vector2(0f, i / (float)sides));
                b.Add(dir, dir, new Vector2(1f, i / (float)sides));
            }
            for (int i = 0; i < sides; i++)
            {
                int r0 = i * 2, r1 = (i + 1) * 2;
                b.Quad(r0, r0 + 1, r1 + 1, r1);
            }
            return b.ToMesh("BarrelGlowTube");
        }

        /// <summary>Oval chain link lying in the XZ plane, long axis along z, 15 mm long, wire 2.4 mm. Also used as the pin ring.</summary>
        private static Mesh MakeLink()
        {
            const int around = 20, wire = 6;
            const float a = 0.0075f, bb = 0.0036f, r = 0.0012f;
            var b = new MeshBuilder();
            for (int i = 0; i < around; i++)
            {
                float t = i / (float)around * Mathf.PI * 2f;
                var c = new Vector3(bb * Mathf.Cos(t), 0f, a * Mathf.Sin(t));
                var tan = new Vector3(-bb * Mathf.Sin(t), 0f, a * Mathf.Cos(t)).normalized;
                var outward = Vector3.Cross(Vector3.up, tan);
                for (int j = 0; j < wire; j++)
                {
                    float ph = j / (float)wire * Mathf.PI * 2f;
                    var dir = Mathf.Cos(ph) * outward + Mathf.Sin(ph) * Vector3.up;
                    b.Add(c + dir * r, dir, new Vector2(i / (float)around, j / (float)wire));
                }
            }
            for (int i = 0; i < around; i++)
            {
                int i1 = (i + 1) % around;
                for (int j = 0; j < wire; j++)
                {
                    int j1 = (j + 1) % wire;
                    b.Quad(i * wire + j, i1 * wire + j, i1 * wire + j1, i * wire + j1);
                }
            }
            return b.ToMesh("OrnamentLink");
        }

        /// <summary>Flat tag 20 x 34 x 1.4 mm with rounded corners. Origin at the top centre, the body hangs toward -y, faces look along +-z.</summary>
        private static Mesh MakeTag()
        {
            const float w = 0.020f, h = 0.034f, t = 0.0014f, rc = 0.005f;
            const int arc = 5;
            var centers = new[]
            {
                new Vector2(w * 0.5f - rc, -rc), new Vector2(-(w * 0.5f - rc), -rc),
                new Vector2(-(w * 0.5f - rc), -(h - rc)), new Vector2(w * 0.5f - rc, -(h - rc)),
            };
            var pts = new List<Vector2>();
            var norms = new List<Vector2>();
            for (int c = 0; c < 4; c++)
                for (int k = 0; k <= arc; k++)
                {
                    float a = (c * 90f + k / (float)arc * 90f) * Mathf.Deg2Rad;
                    var n = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    pts.Add(centers[c] + n * rc);
                    norms.Add(n);
                }
            var b = new MeshBuilder();
            int count = pts.Count;
            int fc = b.Add(new Vector3(0f, -h * 0.5f, t * 0.5f), Vector3.forward, new Vector2(0.5f, 0.5f));
            int bc = b.Add(new Vector3(0f, -h * 0.5f, -t * 0.5f), Vector3.back, new Vector2(0.5f, 0.5f));
            var front = new int[count];
            var back = new int[count];
            for (int i = 0; i < count; i++)
            {
                var uv = new Vector2(pts[i].x / w + 0.5f, -pts[i].y / h);
                front[i] = b.Add(new Vector3(pts[i].x, pts[i].y, t * 0.5f), Vector3.forward, uv);
                back[i] = b.Add(new Vector3(pts[i].x, pts[i].y, -t * 0.5f), Vector3.back, uv);
            }
            var rimF = new int[count];
            var rimB = new int[count];
            for (int i = 0; i < count; i++)
            {
                var n3 = new Vector3(norms[i].x, norms[i].y, 0f);
                rimF[i] = b.Add(new Vector3(pts[i].x, pts[i].y, t * 0.5f), n3, new Vector2(0f, 0f));
                rimB[i] = b.Add(new Vector3(pts[i].x, pts[i].y, -t * 0.5f), n3, new Vector2(0f, 0f));
            }
            for (int i = 0; i < count; i++)
            {
                int j = (i + 1) % count;
                b.Tri(fc, front[i], front[j]);
                b.Tri(bc, back[i], back[j]);
                b.Quad(rimF[i], rimF[j], rimB[j], rimB[i]);
            }
            return b.ToMesh("OrnamentTag");
        }
    }
}
#endif
