using System.IO;
using LR2.Combat;
using LR2.FX;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using LR2.Rendering;
using static LR2.EditorTools.LR2EditorUtil;

namespace LR2.EditorTools
{
    /// <summary>
    /// B254: bullet damage with depth. Makes one material per kind of surface from the textures of Tools/gen_bullet_holes.py
    /// (shader LR2/DecalHole) and the stronger impact effects that go with them, and writes both into the surface library.
    /// The old holes and effects stay in the library: they are used when the weapon effects v2 are off (scripted runs).
    /// </summary>
    public static class LR2BulletHoleBuilder
    {
        private const string TexDir = "Assets/LR2/FX/Textures/Holes", MatDir = "Assets/LR2/FX/Materials", PrefabFolder = "Assets/LR2/Prefabs/FX";

        /// <summary>The same numbers as the table SETS in Tools/gen_bullet_holes.py: width of one hit in mm, deepest and highest point in mm.</summary>
        private static (float width, float low, float high) Range(string set)
        {
            switch (set)
            {
                case "Concrete": return (340f, 26f, 2f);
                case "Spall": return (660f, 50f, 3f);
                case "Metal": return (170f, 20f, 5f);
                case "Wood": return (260f, 26f, 4f);
                case "Dirt": return (460f, 28f, 20f);
                // B255: large damage for the walls of the maps
                case "WallRender": return (2400f, 90f, 5f);
                case "WallBreak": return (2200f, 100f, 4f);
                case "WallBrick": return (2100f, 122f, 4f);
                case "WallBurst": return (1600f, 40f, 3f);
                case "WallSheet": return (1800f, 70f, 14f);
                default: return (320f, 12f, 2f); // Glass
            }
        }

        /// <summary>All effects again, in batch mode (-executeMethod, with -quit).</summary>
        public static void BuildFxBatch()
        {
            try { LR2ContentBuilder.BuildFx(); }
            catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        public static void Fill(SurfaceLibrary lib)
        {
            if (lib == null) return;
            if (!File.Exists(TexDir + "/T_LR2_Hole_Concrete_BC.png"))
            {
                Debug.LogError("[LR2] B254: no textures in " + TexDir + ". Run Tools/gen_bullet_holes.py.");
                return;
            }
            var concrete = HoleMaterial("M_Hole_Concrete", "Concrete", Color.white, 1f);
            var spall = HoleMaterial("M_Hole_Spall", "Spall", Color.white, 1f);
            var metal = HoleMaterial("M_Hole_Metal", "Metal", Color.white, 1f);
            var plastic = HoleMaterial("M_Hole_Plastic", "Metal", new Color(0.62f, 0.62f, 0.60f), 0f);
            var wood = HoleMaterial("M_Hole_Wood", "Wood", Color.white, 0f);
            var dirt = HoleMaterial("M_Hole_Dirt", "Dirt", Color.white, 0f);
            var glass = HoleMaterial("M_Hole_Glass", "Glass", Color.white, 0f);
            lib.glassCrackMaterial = GlassCrackMaterial();

            LR2WeaponFxBuilder.EnsureTextures();
            var smoke = LR2WeaponFxBuilder.SmokeLitMaterial();
            var chips = SaveMaterial(NewParticle(LR2WeaponFxBuilder.Tex("T_DebrisAtlas"), new Color(0.95f, 0.95f, 0.95f), 1.5f, false), MatDir + "/M_FX_ImpactChips.mat");
            var spark = SaveMaterial(NewParticle(LR2WeaponFxBuilder.Tex("T_SparkStreak"), new Color(1f, 0.76f, 0.44f), 4f, true), MatDir + "/M_FX_ImpactSpark.mat");

            GameObject Build(string name, System.Action<Transform> fill)
            {
                var root = new GameObject(name);
                fill(root.transform);
                return SavePrefab(root, PrefabFolder + "/" + name + ".prefab");
            }
            var fxConcrete = Build("FX_Impact2_Concrete", t =>
            {
                Dust(t, "Jet", smoke, 12, new Vector2(0.8f, 9f), new Vector2(0.045f, 0.10f), new Vector2(0.45f, 0.95f), 15f, new Color(0.74f, 0.71f, 0.65f, 0.50f), 0.02f);
                Dust(t, "Cloud", smoke, 5, new Vector2(0.4f, 2.0f), new Vector2(0.08f, 0.15f), new Vector2(0.9f, 1.6f), 55f, new Color(0.68f, 0.65f, 0.60f, 0.30f), 0.05f);
                Chips(t, "Chips", chips, 0, 22, new Vector2(2.2f, 9f), new Vector2(0.032f, 0.080f), 44f, new Color(1f, 0.96f, 0.88f), new Color(0.62f, 0.60f, 0.55f));
                Chips(t, "Lumps", chips, 0, 6, new Vector2(1.4f, 4.4f), new Vector2(0.085f, 0.150f), 38f, new Color(1f, 0.96f, 0.88f), new Color(0.62f, 0.60f, 0.55f));
                Chips(t, "Grit", chips, 0, 12, new Vector2(0.1f, 1.1f), new Vector2(0.018f, 0.040f), 80f, new Color(1f, 0.96f, 0.88f), new Color(0.62f, 0.60f, 0.55f));
                Sparks(t, spark, 4, new Vector2(4f, 9f), 40f);
            });
            var fxMetal = Build("FX_Impact2_Metal", t =>
            {
                Sparks(t, spark, 18, new Vector2(5f, 15f), 48f);
                Dust(t, "Jet", smoke, 5, new Vector2(0.8f, 6f), new Vector2(0.03f, 0.06f), new Vector2(0.3f, 0.7f), 14f, new Color(0.55f, 0.55f, 0.56f, 0.34f), 0.01f);
                Chips(t, "Flakes", chips, 3, 9, new Vector2(1.5f, 5.5f), new Vector2(0.018f, 0.044f), 55f, new Color(0.50f, 0.50f, 0.50f), new Color(0.20f, 0.20f, 0.20f));
            });
            var fxWood = Build("FX_Impact2_Wood", t =>
            {
                Dust(t, "Jet", smoke, 7, new Vector2(0.8f, 7f), new Vector2(0.04f, 0.08f), new Vector2(0.4f, 0.9f), 16f, new Color(0.70f, 0.58f, 0.43f, 0.46f), 0.02f);
                Chips(t, "Splinters", chips, 1, 18, new Vector2(1.8f, 7f), new Vector2(0.065f, 0.170f), 44f, new Color(1f, 0.95f, 0.85f), new Color(0.70f, 0.62f, 0.52f));
                Chips(t, "Bits", chips, 1, 10, new Vector2(1f, 4.5f), new Vector2(0.024f, 0.050f), 55f, new Color(1f, 0.92f, 0.80f), new Color(0.65f, 0.56f, 0.46f));
            });
            var fxDirt = Build("FX_Impact2_Dirt", t =>
            {
                Dust(t, "Jet", smoke, 12, new Vector2(0.9f, 9f), new Vector2(0.06f, 0.13f), new Vector2(0.5f, 1.1f), 12f, new Color(0.46f, 0.38f, 0.28f, 0.66f), 0.10f);
                Dust(t, "Cloud", smoke, 4, new Vector2(0.4f, 1.8f), new Vector2(0.10f, 0.18f), new Vector2(0.9f, 1.8f), 60f, new Color(0.50f, 0.42f, 0.32f, 0.36f), 0.03f);
                Chips(t, "Clods", chips, 2, 24, new Vector2(2f, 8f), new Vector2(0.026f, 0.090f), 26f, new Color(1f, 0.95f, 0.85f), new Color(0.55f, 0.50f, 0.44f));
            });
            var fxGlass = Build("FX_Impact2_Glass", t =>
            {
                Chips(t, "Shards", chips, 3, 20, new Vector2(1.5f, 6.5f), new Vector2(0.022f, 0.062f), 50f, new Color(0.95f, 1f, 1f), new Color(0.60f, 0.68f, 0.72f));
                Dust(t, "Powder", smoke, 3, new Vector2(1.5f, 5f), new Vector2(0.03f, 0.06f), new Vector2(0.3f, 0.6f), 18f, new Color(0.86f, 0.90f, 0.92f, 0.30f), 0.02f);
            });

            foreach (var fx in lib.surfaces) Assign(fx);
            Assign(lib.fallback);
            void Assign(SurfaceFx fx)
            {
                if (fx == null) return;
                switch (fx.surface)
                {
                    case SurfaceType.Metal: Set(metal, fxMetal, 0.23f, 0.29f, false); break;
                    case SurfaceType.Plastic: Set(plastic, fxMetal, 0.18f, 0.23f, false); fx.impactPrefabV2 = fxConcrete; break;
                    case SurfaceType.Wood: Set(wood, fxWood, 0.33f, 0.43f, true); break;
                    case SurfaceType.Dirt: Set(dirt, fxDirt, 0.46f, 0.62f, false); break;
                    case SurfaceType.Glass: Set(glass, fxGlass, 0.34f, 0.46f, false); break;
                    case SurfaceType.Concrete:
                    case SurfaceType.Default: Set(concrete, fxConcrete, 0.42f, 0.55f, false); break;
                }
                void Set(Material m, GameObject prefab, float min, float max, bool grain)
                {
                    fx.holeMaterial = m;
                    fx.impactPrefabV2 = prefab;
                    fx.holeSize = new Vector2(min, max);
                    fx.holeKeepsGrain = grain;
                }
            }
            lib.spallMaterial = spall;
            lib.spallSize = 0.82f;
            EditorUtility.SetDirty(lib);
            Debug.Log("[LR2] B254 bullet damage: 7 hole materials, 5 impact effects.");
        }

        private static Texture2D _none;

        /// <summary>A clear picture for the places where HDRP reads a decal's textures on its own (glass, ray tracing).</summary>
        private static Texture2D Clear()
        {
            if (_none != null) return _none;
            string path = TexDir + "/T_LR2_Hole_None.png";
            if (!File.Exists(path))
            {
                var t = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                t.SetPixels32(new Color32[16]);
                t.Apply();
                File.WriteAllBytes(path, t.EncodeToPNG());
                Object.DestroyImmediate(t);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }
            return _none = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>B255: large damage of a map's wall (WallRender, WallBreak, WallBrick, WallBurst, WallSheet or Spall).</summary>
        public static Material WallDamage(string set, string suffix, Color tint)
            => File.Exists($"{TexDir}/T_LR2_Hole_{set}_BC.png") ? HoleMaterial("M_Wall_" + set + suffix, set, tint, 1f, set == "Spall" ? 20f : 34f) : null;

        /// <summary>A flat mark (soot, mud, oil): only the colour is drawn, the surface keeps its relief.</summary>
        public static Material Mark(string path, Texture2D colour)
        {
            var m = new Material(Shader.Find("LR2/DecalHole"));
            m.SetTexture("_BaseColorMap", Clear());
            m.SetTexture("_HoleColorMap", colour);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_HoleDepth", 0f);
            m.SetFloat("_HoleRise", 0f);
            m.SetFloat("_DecalBlend", 1f);
            m.SetFloat("_AffectAlbedo", 1f);
            foreach (string p in new[] { "_AffectNormal", "_AffectMetal", "_AffectAO", "_AffectSmoothness", "_AffectEmission" }) m.SetFloat(p, 0f);
            foreach (string k in new[] { "_COLORMAP", "_MATERIAL_AFFECTS_ALBEDO" }) m.EnableKeyword(k);
            m.SetInt("_DecalColorMask0", (int)ColorWriteMask.All);
            for (int i = 1; i < 4; i++) m.SetInt("_DecalColorMask" + i, 0);
            m.SetInt("_DecalStencilWriteMask", 16);
            m.SetInt("_DecalStencilRef", 16);
            foreach (string pass in new[] { "DecalProjectorForwardEmissive", "DecalMeshForwardEmissive" }) m.SetShaderPassEnabled(pass, false);
            m.SetInt("_DrawOrder", -1);
            m.renderQueue = (int)RenderQueue.Geometry;
            m.enableInstancing = true;
            return SaveMaterial(m, path);
        }

        /// <summary>Cracks in glass: a decal cannot lie on something transparent, so they are small see-through quads in front of the pane.</summary>
        private static Material GlassCrackMaterial()
        {
            var m = new Material(Shader.Find("LR2/Lit")) { name = "M_Hole_GlassQuad" };
            m.SetTexture("_BaseColorMap", Tex("Glass", "BC", false, true, TextureImporterFormat.BC7));
            m.SetTexture("_NormalMap", Tex("Glass", "N", true, false, TextureImporterFormat.BC5));
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", 0.45f);
            m.SetFloat("_SurfaceType", 1f);
            m.SetFloat("_BlendMode", 0f);
            m.SetFloat("_DoubleSidedEnable", 1f);
            m.SetFloat("_AlphaCutoffEnable", 0f);
            m.SetFloat("_TransparentSortPriority", 20f);
            m.SetFloat("_EnableBlendModePreserveSpecularLighting", 0f);   // otherwise the clear part of the quad still shines and shows its outline
            LR2Material.ValidateMaterial(m);
            return SaveMaterial(m, MatDir + "/M_Hole_GlassQuad.mat");
        }

        private static Material HoleMaterial(string name, string set, Color tint, float metallic, float fade = 14f)
        {
            var shader = Shader.Find("LR2/DecalHole");
            if (shader == null) throw new System.InvalidOperationException("[LR2] Shader LR2/DecalHole not found (Assets/LR2/Shaders/LR2_DecalHole.shader).");
            var (width, low, high) = Range(set);
            var m = new Material(shader) { name = name };
            m.SetTexture("_BaseColorMap", Clear());
            m.SetTexture("_HoleColorMap", Tex(set, "BC", false, true, TextureImporterFormat.BC7));
            m.SetTexture("_HoleNormalMap", Tex(set, "N", true, false, TextureImporterFormat.BC5));
            m.SetTexture("_HoleMaskMap", Tex(set, "Mask", false, false, TextureImporterFormat.BC7));
            m.SetTexture("_HoleHeightMap", Tex(set, "H", false, false, TextureImporterFormat.R8));
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_HoleDepth", low / width);
            m.SetFloat("_HoleRise", high / width);
            m.SetFloat("_HoleFade", fade);
            m.SetFloat("_MetallicRemapMax", metallic);
            m.SetFloat("_DecalBlend", 1f);
            m.SetFloat("_NormalBlendSrc", 1f);   // the normal covers where the mask's blue says so, the rest follows the colour's alpha
            m.SetFloat("_MaskBlendSrc", 0f);
            m.SetFloat("_AffectAlbedo", 1f);
            // these only tell HDRP what to copy for glass and ray tracing (nothing); what this shader writes is in the colour masks
            foreach (string p in new[] { "_AffectNormal", "_AffectMetal", "_AffectAO", "_AffectSmoothness", "_AffectEmission" }) m.SetFloat(p, 0f);
            // what HDRP's own material check sets for its decals (DecalAPI.SetupCommonDecalMaterialKeywordsAndPass)
            foreach (string k in new[] { "_COLORMAP", "_NORMALMAP", "_MASKMAP", "_MATERIAL_AFFECTS_ALBEDO", "_MATERIAL_AFFECTS_NORMAL", "_MATERIAL_AFFECTS_MASKMAP" }) m.EnableKeyword(k);
            m.SetInt("_DecalColorMask0", (int)ColorWriteMask.All);
            m.SetInt("_DecalColorMask1", (int)ColorWriteMask.All);
            m.SetInt("_DecalColorMask2", (int)ColorWriteMask.All);
            m.SetInt("_DecalColorMask3", (int)(ColorWriteMask.Red | ColorWriteMask.Green));
            m.SetInt("_DecalStencilWriteMask", 16);
            m.SetInt("_DecalStencilRef", 16);
            foreach (string pass in new[] { "DecalProjectorForwardEmissive", "DecalMeshForwardEmissive" }) m.SetShaderPassEnabled(pass, false);
            m.SetInt("_DrawOrder", set == "Spall" || set.StartsWith("Wall") ? 0 : 1);                // a fresh hole lies on top of the broken patch
            m.renderQueue = (int)RenderQueue.Geometry + m.GetInt("_DrawOrder");
            m.enableInstancing = true;
            return SaveMaterial(m, MatDir + "/" + name + ".mat");
        }

        private static Texture2D Tex(string set, string kind, bool normal, bool srgb, TextureImporterFormat format)
        {
            string path = $"{TexDir}/T_LR2_Hole_{set}_{kind}.png";
            if (AssetImporter.GetAtPath(path) == null) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) throw new FileNotFoundException("[LR2] B254 texture is missing", path);
            var type = normal ? TextureImporterType.NormalMap : kind == "H" ? TextureImporterType.SingleChannel : TextureImporterType.Default;
            var want = imp.GetPlatformTextureSettings("Standalone");
            int size = set.StartsWith("Wall") ? 2048 : 1024;
            if (imp.textureType != type || imp.sRGBTexture != srgb || want.format != format || imp.wrapMode != TextureWrapMode.Clamp || imp.anisoLevel != 8 || want.maxTextureSize != size)
            {
                imp.textureType = type;
                if (kind == "H")
                {
                    var s = new TextureImporterSettings();
                    imp.ReadTextureSettings(s);
                    s.singleChannelComponent = TextureImporterSingleChannelComponent.Red;
                    imp.SetTextureSettings(s);
                }
                imp.sRGBTexture = srgb;
                imp.alphaSource = kind == "H" ? TextureImporterAlphaSource.None : TextureImporterAlphaSource.FromInput;
                imp.alphaIsTransparency = false;
                imp.mipmapEnabled = true;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.filterMode = FilterMode.Trilinear;
                imp.anisoLevel = 8;
                imp.maxTextureSize = size;
                want.overridden = true;
                want.maxTextureSize = size;
                want.format = format;
                imp.SetPlatformTextureSettings(want);
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ---------------------------------------------------------------------------------------------- particles

        private static ParticleSystem Burst(Transform parent, string name, Material mat, int count, Vector2 speed, Vector2 size, Vector2 life,
            float cone, float gravity, Color a, Color b)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.6f;
            main.loop = false;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life.x, life.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.startColor = new ParticleSystem.MinMaxGradient(a, b);
            main.gravityModifier = gravity;
            main.maxParticles = count * 2 + 4;
            main.stopAction = ParticleSystemStopAction.None;
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Max(1, count - count / 4), (short)(count + count / 4)) });
            var sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = cone;
            sh.radius = 0.012f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        private static void Frames(ParticleSystem ps, float from, float to)
        {
            var s = ps.textureSheetAnimation;
            s.enabled = true;
            s.mode = ParticleSystemAnimationMode.Grid;
            s.numTilesX = 4;
            s.numTilesY = 4;
            s.animation = ParticleSystemAnimationType.WholeSheet;
            s.startFrame = new ParticleSystem.MinMaxCurve(from, to);
            s.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
        }

        private static void Alpha(ParticleSystem ps, params GradientAlphaKey[] keys)
        {
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, keys);
            col.color = g;
        }

        /// <summary>Lit dust: thrown out fast, braked by the air, spreads and thins out.</summary>
        private static void Dust(Transform parent, string name, Material mat, int count, Vector2 speed, Vector2 size, Vector2 life, float cone, Color c, float gravity)
        {
            var ps = Burst(parent, name, mat, count, speed, size, life, cone, gravity, c, new Color(c.r * 0.86f, c.g * 0.86f, c.b * 0.86f, c.a * 0.8f));
            Frames(ps, 0f, 0.999f);
            Alpha(ps, new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.06f), new GradientAlphaKey(0.55f, 0.35f), new GradientAlphaKey(0f, 1f));
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f, 0f, 10f), new Keyframe(0.25f, 3f, 4f, 4f), new Keyframe(1f, 5f, 1.2f, 0f)));
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.speedModifier = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 1f, 0f, -6f), new Keyframe(0.18f, 0.35f, -1.6f, -1.6f), new Keyframe(0.5f, 0.10f, -0.2f, -0.2f), new Keyframe(1f, 0.04f, 0f, 0f)));
        }

        /// <summary>Broken pieces from the debris atlas (row 0 stone, 1 splinters, 2 clods, 3 plates and shards); a piece fills about half of its frame, tumbling and falling.</summary>
        private static void Chips(Transform parent, string name, Material mat, int row, int count, Vector2 speed, Vector2 size, float cone, Color a, Color b)
        {
            var ps = Burst(parent, name, mat, count, speed, size, new Vector2(0.45f, 1.05f), cone, 1.7f, a, b);
            var main = ps.main;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            Frames(ps, row * 0.25f, row * 0.25f + 0.245f);
            Alpha(ps, new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f));
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-14f, 14f);
        }

        private static void Sparks(Transform parent, Material mat, int count, Vector2 speed, float cone)
        {
            var ps = Burst(parent, "Sparks", mat, count, speed, new Vector2(0.007f, 0.014f), new Vector2(0.07f, 0.26f), cone, 1.1f, Color.white, new Color(1f, 0.78f, 0.5f));
            Alpha(ps, new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f));
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.028f;
            r.lengthScale = 2f;
        }
    }
}
