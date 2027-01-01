using LR2.Weapons;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// B242: the effects that follow a gun's heat (user 12-15: "if held fire for 15-17 bullets, make the barrel glow red", "from
    /// the barrel do heatwaves, not smoke", and "physically moving ornaments"). One component per firearm, added by
    /// <see cref="LR2Firearm"/> when <see cref="LR2WeaponFxSettings.Enabled"/> is true. It reads the gun's heat and shot count
    /// and owns three things:
    /// <list type="bullet">
    /// <item>the glow of hot metal, drawn on the gun's own surface: the meshes around the muzzle (a fitted suppressor, or the
    /// parts the bare barrel belongs to) are drawn a second time with the LR2/HeatGlow shader, which adds light where the
    /// metal is hot (see the shader for the three versions and why the first two were dropped);</item>
    /// <item>the heat waves over the hot part of the barrel (<see cref="LR2BarrelShimmer"/>);</item>
    /// <item>the smoke (<see cref="LR2GunSmoke"/>, B280, user 12-17): fast jets to the sides at every shot and a thin wisp off
    /// the metal while it glows. The slow smoke of the first versions stays gone;</item>
    /// <item>the charm on a chain (<see cref="LR2GunOrnament"/>), for the local player's gun only.</item>
    /// </list>
    /// Why a second draw and not an emissive tint: an emissive property block lights the whole part in one colour (run
    /// b242_fx4: the suppressor read as red paint), and the bare barrel is part of the gun's one mesh.
    /// Runs after the animation (execution order 400), so the muzzle position it emits at is the final one. Everything is created
    /// once; no allocation per frame.
    /// </summary>
    [DefaultExecutionOrder(400)]
    [DisallowMultipleComponent]
    public sealed class LR2GunFx : MonoBehaviour
    {
        private static readonly int HeatId = Shader.PropertyToID("_Heat");
        private static readonly int AxisRearId = Shader.PropertyToID("_AxisRear");
        private static readonly int AxisTipId = Shader.PropertyToID("_AxisTip");
        private static readonly int RadiusId = Shader.PropertyToID("_Radius");
        private static readonly int ProfileId = Shader.PropertyToID("_Profile");
        private static readonly int TipDropId = Shader.PropertyToID("_TipDrop");
        private static readonly int PeakId = Shader.PropertyToID("_Peak");
        private static readonly int BrightnessId = Shader.PropertyToID("_Brightness");
        private static readonly int AxisUpId = Shader.PropertyToID("_AxisUp");
        private static readonly int AxisSpaceId = Shader.PropertyToID("_AxisSpace");

        [Header("Barrel glow")]
        [SerializeField] private bool glowEnabled = true;
        [Tooltip("Bare barrel: metal within this distance of the barrel line glows, metres (the barrel and its muzzle device; "
                 + "the handguard and rails further out stay cold).")]
        [SerializeField, Min(0.002f)] private float barrelGlowRadius = 0.0125f;
        [Tooltip("Bare barrel: length of the hot part behind the muzzle, metres. The handguard hides the rear part.")]
        [SerializeField, Min(0.02f)] private float barrelGlowLength = 0.15f;
        [Tooltip("Heat waves and smoke on a gun with the long barrel (the MK18: 19 cm of it show past the handguard). They stay "
                 + "ahead of the hand and the face.")]
        [SerializeField, Min(0.02f)] private float longBarrelGlowLength = 0.21f;
        [Tooltip("The glow on that gun: its handguard is open, so the hot metal shows through it.")]
        [SerializeField, Min(0.02f)] private float openHandguardGlowLength = 0.40f;
        [Tooltip("Where that glow is hottest, as a share of its length from the rear (0.345 = the front half of the handguard).")]
        [SerializeField, Range(0.05f, 0.95f)] private float openHandguardGlowPeak = 0.345f;
        [Tooltip("Its radius: the barrel glows, the gas block and the brake's thick body less, the handguard's walls not at all.")]
        [SerializeField, Min(0.002f)] private float openHandguardGlowRadius = 0.0096f;
        [Tooltip("The glow starts after this many rounds of held fire in a row (user 12-15: \"make it come after 20 sustained fire\"). " +
                 "A gun with a small magazine uses 80 % of its magazine if that is less.")]
        [SerializeField, Range(1, 60)] private int glowAfterShots = 20;
        [Tooltip("Heat (0..1) below which the metal is not glowing: the glow fades out as the heat falls to this. 0.62 is 15 rounds.")]
        [SerializeField, Range(0f, 0.95f)] private float glowStartHeat = 0.62f;
        [Tooltip("Heat shown when the glow just starts (dull red); full heat shows 1 (orange).")]
        [SerializeField, Range(0f, 1f)] private float glowStartLevel = 0.3f;
        [Tooltip("Brightness of the glow; on screen the same in the dark and in sunlight.")]
        [SerializeField, Min(0f)] private float glowBrightness = 1f;
        [Tooltip("How fast the glow level follows the heat, per second.")]
        [SerializeField, Min(0.1f)] private float glowFollowRate = 2f;
        [Tooltip("Lumens of the warm light the glowing metal throws on the gun, the hands and what is close (0 = none). From the own "
                 + "view the sight hides most of the hot barrel (user 12-17: \"i dont see the barrel going red\"); this light shows it.")]
        [SerializeField, Range(0f, 400f)] private float glowLightLumens = 80f;

        [Header("Heat waves")]
        [Tooltip("Hot air over the barrel that bends what is behind it (see LR2BarrelShimmer). User 12-15: "
                 + "\"from the barrel do heatwaves, not smoke\".")]
        [SerializeField] private bool shimmerEnabled = true;

        [Header("Smoke")]
        [Tooltip("Fast jets to the sides at every shot and a thin wisp off the glowing barrel (see LR2GunSmoke, B280).")]
        [SerializeField] private bool smokeEnabled = true;

        [Header("Ornament (local player's gun)")]
        [SerializeField] private bool ornamentEnabled = true;
        [Tooltip("Place of the pin along the bore: metres ahead of the ejection port on a rifle (a pistol is shorter and gets less).")]
        [SerializeField, Min(0f)] private float ornamentAhead = 0.10f;
        [Tooltip("The pin sits on the highest edge of the gun's left side, but not more than this above the bore line, metres.")]
        [SerializeField] private float ornamentHighest = 0.045f;
        [SerializeField, Min(1f)] private float ornamentGravity = 9.81f;
        [Tooltip("Share of the chain's speed kept after one second. Lower = stops swinging sooner.")]
        [SerializeField, Range(0.0001f, 0.9f)] private float ornamentDamping = 0.0005f;
        [Tooltip("Share of the gun's acceleration that swings the charm (user 12-15: \"make it wobble 10x less\"); 1 = the real one.")]
        [SerializeField, Range(0f, 1f)] private float ornamentSwingShare = 0.07f;
        [Tooltip("Strongest sideways pull on the charm, m/s2 (1.8 holds it 10 degrees from hanging straight down).")]
        [SerializeField, Min(0f)] private float ornamentSwingLimit = 1.8f;
        [SerializeField, Range(0.5f, 2f)] private float ornamentScale = 1.2f;

        /// <summary>Name of the MK18's barrel part past the handguard (made by LR2Mk18BarrelBuilder).</summary>
        public const string LongBarrelName = "Mk18_LongBarrel";

        private LR2Firearm _gun;
        private float _bareGlowLength;       // the hot length of this gun's bare barrel (heat waves, smoke)
        private bool _openHandguard;         // the MK18: the barrel shows through the handguard, and glows there too
        private Transform _muzzle;
        private Transform _port;
        private Material _glowMat;
        private MaterialPropertyBlock _mpb;
        private LR2BarrelShimmer _shimmer;
        private LR2GunOrnament _ornament;
        private LR2GunSmoke _smoke;
        private int _smokeShot;
        private LR2FxLibrary _lib;
        private float _glow;
        private float _nextOwnerCheck;
        private bool _ornamentTried;

        /// <summary>True when the heat glow is available; the gun then leaves its old glow billboard off.</summary>
        public bool HasGlow => _glowMat != null;
        /// <summary>0..1: how far the glow has come up (0 = cold).</summary>
        public float GlowLevel => _glow;
        /// <summary>True while a fitted suppressor is the part that glows, false while it is the bare barrel.</summary>
        public bool GlowsOnSuppressor => _hotPartsOn && _glowOnSuppressor;
        /// <summary>Number of gun parts drawn with the heat glow in this frame (0 = no glow on screen).</summary>
        public int GlowingParts => _hotPartsOn ? _hotParts.Count : 0;
        /// <summary>The charm on the local player's gun, null on every other gun.</summary>
        public LR2GunOrnament Ornament => _ornament;
        /// <summary>The heat waves over the barrel, null when their shader is not in the build.</summary>
        public LR2BarrelShimmer Shimmer => _shimmer;
        /// <summary>The smoke of the gun, null when the lit smoke is not in the build or the smoke is switched off.</summary>
        public LR2GunSmoke Smoke => _smoke;

        /// <summary>Adds the component to a gun. Returns null when the library or the effects are not available.</summary>
        public static LR2GunFx Attach(LR2Firearm gun, Transform muzzle, Transform ejectionPort)
        {
            if (gun == null || muzzle == null || !LR2WeaponFxSettings.Enabled) return null;
            // A dropped weapon is an Instantiate of the live gun, so its copy already carries this component when the copy's
            // Awake calls Attach again. A second AddComponent would return null (DisallowMultipleComponent).
            if (gun.GetComponent<LR2GunFx>() != null) return null;
            var lib = LR2FxLibrary.Instance;
            if (lib == null) return null;
            // Builder not run: with neither the glow material nor the heat wave material the gun keeps its old heat effects.
            if (lib.barrelGlowMat == null && lib.heatHaze == null) return null;
            var fx = gun.gameObject.AddComponent<LR2GunFx>();
            if (fx == null) return null;
            fx.Init(gun, muzzle, ejectionPort, lib);
            return fx;
        }

        private void Init(LR2Firearm gun, Transform muzzle, Transform port, LR2FxLibrary lib)
        {
            _gun = gun;
            _openHandguard = gun.transform.Find(LongBarrelName) != null;
            _bareGlowLength = _openHandguard ? longBarrelGlowLength : barrelGlowLength;
            _muzzle = muzzle;
            _port = port != null ? port : muzzle;
            _lib = lib;
            LR2ParticleLightSync.Ensure();       // also gives the camera's place
            if (glowEnabled) BuildGlow();
            if (shimmerEnabled)
            {
                var body = gun.GetComponentInChildren<Renderer>();
                _shimmer = LR2BarrelShimmer.Create(_muzzle, body != null ? body.renderingLayerMask : 1u);
            }
            if (smokeEnabled) _smoke = LR2GunSmoke.Create(lib, _muzzle.gameObject.layer);
            _smokeShot = gun.ShotCounter;
        }

        // ------------------------------------------------------------------------------------------ heat glow

        /// <summary>One part of the gun that is drawn a second time, with the heat shader, while the gun is hot.</summary>
        private struct HotPart
        {
            public Renderer source;
            public Renderer copy;
        }

        // SoldierController removes children of this name from a dropped gun.
        private const string HotPartName = "Barrel Heat Glow";
        private static readonly System.Collections.Generic.List<Renderer> Scratch = new System.Collections.Generic.List<Renderer>(64);

        private readonly System.Collections.Generic.List<HotPart> _hotParts = new System.Collections.Generic.List<HotPart>(8);
        private Renderer[] _hotPartsFor;     // the suppressor list the parts were collected for
        private bool _hotPartsBuilt;
        private bool _hotPartsOn;
        private bool _glowOnSuppressor;
        private bool _glowUnlocked;

        /// <summary>Rounds of held fire after which this gun's metal starts to glow.</summary>
        public int GlowAfterShots => _gun.Definition != null && _gun.Definition.glowAfterShots > 0
            ? _gun.Definition.glowAfterShots
            : Mathf.Min(glowAfterShots, Mathf.Max(8, Mathf.RoundToInt(_gun.MagazineSize * 0.8f)));
        /// <summary>For checks: 0..1, how hot the air over the barrel is drawn.</summary>
        public float HeatWaveLevel => _shimmer != null ? _shimmer.Level : 0f;

        /// <summary>For the effects check: the parts that are drawn with the glow, by name and kind.</summary>
        public string DescribeHotParts()
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < _hotParts.Count; i++)
            {
                var p = _hotParts[i];
                if (p.source == null || p.copy == null) continue;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(p.source.name).Append(p.copy is SkinnedMeshRenderer ? " (skinned" : " (rigid")
                  .Append(p.copy.enabled ? ", drawn)" : ", off)");
            }
            return sb.Length > 0 ? sb.ToString() : "none";
        }

        private void BuildGlow()
        {
            if (_lib.barrelGlowMat == null) return;
            _glowMat = _lib.barrelGlowMat;
            _mpb = new MaterialPropertyBlock();
        }

        /// <summary>
        /// Collects the parts that can glow. With a suppressor fitted: the suppressor's own meshes (a suppressor is the first
        /// part of a gun to glow in held fire, and it covers the muzzle). Without: every solid part of the gun that reaches
        /// into the last centimetres of the barrel; the shader then lights only what lies close to the barrel line.
        /// Called when a glow starts and when the barrel attachment changed, not per frame.
        /// </summary>
        private void CollectHotParts(Renderer[] suppressor)
        {
            DestroyHotParts();
            _hotPartsFor = suppressor;
            _hotPartsBuilt = true;
            _glowOnSuppressor = _gun.SuppressorRadius > 0f && suppressor != null && suppressor.Length > 0;
            if (_glowOnSuppressor)
            {
                foreach (var r in suppressor) AddHotPart(r);
                return;
            }
            float hot = GlowLength(false);
            Vector3 mid = _muzzle.position - _muzzle.forward * (hot * 0.5f);
            float reach = hot * 0.5f + barrelGlowRadius * 1.5f;
            _gun.GetComponentsInChildren(false, Scratch);
            foreach (var r in Scratch)
                if (r != null && r.bounds.SqrDistance(mid) <= reach * reach && !IsLaserDevice(r.transform)) AddHotPart(r);
            Scratch.Clear();
        }

        /// <summary>The laser module hangs beside the barrel and does not get hot.</summary>
        private bool IsLaserDevice(Transform t)
        {
            for (; t != null && t != _gun.transform; t = t.parent)
                if (t.name == "LR2_LaserDevice") return true;
            return false;
        }

        private void AddHotPart(Renderer r) => AddHotPartTo(r, _hotParts);

        private void AddHotPartTo(Renderer r, System.Collections.Generic.List<HotPart> into)
        {
            if (r == null || !r.enabled || r.name == HotPartName || r.name == GunBloodFX.RunoffName) return;
            if (r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) return;
            var mat = r.sharedMaterial;
            if (mat == null || mat.renderQueue > 2500) return;       // glass, sight marks, flash: not metal
            Renderer copy;
            int slots;
            if (r is MeshRenderer)
            {
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) return;
                var go = NewHotPartObject(r);
                go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                copy = go.AddComponent<MeshRenderer>();
                slots = mf.sharedMesh.subMeshCount;
            }
            else if (r is SkinnedMeshRenderer smr)
            {
                if (smr.sharedMesh == null) return;
                var go = NewHotPartObject(r);
                var c = go.AddComponent<SkinnedMeshRenderer>();
                c.sharedMesh = smr.sharedMesh;
                c.bones = smr.bones;
                c.rootBone = smr.rootBone;
                c.localBounds = smr.localBounds;
                c.quality = smr.quality;
                c.updateWhenOffscreen = smr.updateWhenOffscreen;
                copy = c;
                slots = smr.sharedMesh.subMeshCount;
            }
            else return;                                             // particles, lines, trails
            if (slots <= 1) copy.sharedMaterial = _glowMat;
            else
            {
                var mats = new Material[slots];
                for (int i = 0; i < slots; i++) mats[i] = _glowMat;
                copy.sharedMaterials = mats;
            }
            copy.shadowCastingMode = ShadowCastingMode.Off;
            copy.receiveShadows = false;
            copy.lightProbeUsage = LightProbeUsage.Off;
            copy.reflectionProbeUsage = ReflectionProbeUsage.Off;
            copy.renderingLayerMask = r.renderingLayerMask;
            copy.enabled = false;
            into.Add(new HotPart { source = r, copy = copy });
        }

        private static GameObject NewHotPartObject(Renderer source)
        {
            var go = new GameObject(HotPartName);
            go.layer = source.gameObject.layer;
            go.transform.SetParent(source.transform, false);   // the same place, turn and size as the part itself
            return go;
        }

        private void DestroyHotParts()
        {
            for (int i = 0; i < _hotParts.Count; i++)
                if (_hotParts[i].copy != null) Destroy(_hotParts[i].copy.gameObject);
            _hotParts.Clear();
            _hotPartsBuilt = false;
            _hotPartsOn = false;
        }

        private void HideHotParts()
        {
            if (_glowLight != null && _glowLight.enabled) _glowLight.enabled = false;
            if (!_hotPartsOn) return;
            _hotPartsOn = false;
            // heat 0 as well: other code may switch every renderer of a gun back on (killcam, loading curtain)
            _mpb.SetFloat(HeatId, 0f);
            for (int i = 0; i < _hotParts.Count; i++)
            {
                var copy = _hotParts[i].copy;
                if (copy == null) continue;
                copy.SetPropertyBlock(_mpb);
                copy.enabled = false;
            }
        }

        private Light _glowLight;

        /// <summary>The warm light of the glowing metal: dull red to orange like the glow, brighter with the heat, no shadows. Not a
        /// child of the gun (a dropped gun is a copy of the live one); placed every frame, switched off with the glow.</summary>
        private void SetGlowLight(float heat, Vector3 at)
        {
            if (glowLightLumens <= 0f) return;
            if (_glowLight == null)
            {
                var go = new GameObject("Barrel Glow Light");
                _glowLight = go.AddComponent<Light>();
                _glowLight.type = LightType.Point;
                _glowLight.range = 0.7f;
                _glowLight.shadows = LightShadows.None;
                _glowLight.lightUnit = LightUnit.Lumen;
                if (!go.TryGetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>(out _))
                    go.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
            }
            _glowLight.transform.position = at;
            _glowLight.color = Color.Lerp(new Color(1f, 0.22f, 0.04f), new Color(1f, 0.5f, 0.15f), heat);
            _glowLight.intensity = glowLightLumens * heat * heat;
            if (!_glowLight.enabled) _glowLight.enabled = true;
        }

        /// <summary>Length of the hot metal behind the muzzle point, metres.</summary>
        private float HotLength(bool suppressor)
        {
            return suppressor ? Mathf.Clamp(_gun.SuppressorLength + _gun.SuppressorBack, 0.05f, 0.4f) : _bareGlowLength;
        }

        /// <summary>Length the glow itself covers: longer than <see cref="HotLength"/> where the handguard is open.</summary>
        private float GlowLength(bool suppressor) => !suppressor && _openHandguard ? openHandguardGlowLength : HotLength(suppressor);

        private void UpdateGlow(float dt)
        {
            if (_glowMat == null) return;
            // The glow needs more held fire than the heat waves: it starts after GlowAfterShots rounds in a row, and then follows
            // the heat until the barrel has cooled (a pause does not switch a glowing barrel off).
            if (!_gun.HeatFxUnlocked) _glowUnlocked = false;
            else if (_gun.SustainedShots >= GlowAfterShots) _glowUnlocked = true;
            float target = _glowUnlocked
                ? Mathf.Clamp01((_gun.BarrelHeat - glowStartHeat) / Mathf.Max(0.05f, 1f - glowStartHeat))
                : 0f;
            _glow = Mathf.MoveTowards(_glow, target, glowFollowRate * dt);
            if (_glow <= 0.01f)
            {
                HideHotParts();
                return;
            }
            Renderer[] suppressor = _gun.SuppressorRenderers;
            // collected when a glow starts (attachments may have changed since the last one) and when the barrel attachment changes
            bool starts = !_hotPartsOn;
            if (!_hotPartsBuilt || !ReferenceEquals(suppressor, _hotPartsFor) || (starts && !_glowOnSuppressor))
                CollectHotParts(suppressor);
            _hotPartsOn = true;
            float heat = DrawGlow(_hotParts, _muzzle, _glow);
            // over the top of the gun, a little ahead of the hottest place; on the open handguard near its front end
            bool open = _openHandguard && !_glowOnSuppressor;
            Vector3 tip = _muzzle.position;
            Vector3 rear = tip - _muzzle.forward * GlowLength(_glowOnSuppressor);
            SetGlowLight(heat, Vector3.Lerp(rear, tip, open ? 0.55f : 0.6f) + _muzzle.up * 0.035f);
        }

        /// <summary>Sets the heat on the parts drawn with the glow, along the barrel line that ends in <paramref name="muzzle"/>.</summary>
        private float DrawGlow(System.Collections.Generic.List<HotPart> parts, Transform muzzle, float glow)
        {
            // dull red when the glow starts, orange at full heat; the first tenth fades in from nothing
            float heat = Mathf.Lerp(glowStartLevel, 1f, glow) * Mathf.Clamp01(glow / 0.12f);
            // A suppressor's hot length is the suppressor itself, from its rear end on the barrel to its tip (in run b242_fx5
            // it was measured from the bare muzzle point: on the AK-12 only the front rim glowed).
            float length = GlowLength(_glowOnSuppressor);
            bool open = _openHandguard && !_glowOnSuppressor;
            Vector3 tip = muzzle.position;
            Vector3 rear = tip - muzzle.forward * length;
            _mpb.SetFloat(HeatId, heat);
            _mpb.SetFloat(BrightnessId, glowBrightness);
            _mpb.SetFloat(ProfileId, _glowOnSuppressor ? 1f : 0f);
            _mpb.SetFloat(TipDropId, open ? 0.6f : 0.52f);
            _mpb.SetFloat(PeakId, open ? openHandguardGlowPeak : 0.5f);
            // a suppressor glows over its whole width; on a bare barrel only the metal close to the barrel line does
            _mpb.SetFloat(RadiusId, _glowOnSuppressor ? 1f : open ? openHandguardGlowRadius : barrelGlowRadius);
            for (int i = 0; i < parts.Count; i++)
            {
                var part = parts[i];
                if (part.copy == null) continue;
                bool on = part.source != null && part.source.enabled && part.source.shadowCastingMode != ShadowCastingMode.ShadowsOnly;
                if (part.copy.enabled != on) part.copy.enabled = on;
                if (!on) continue;
                if (part.copy is SkinnedMeshRenderer)
                {
                    // A skinned mesh comes out of the skinning in a space of its own (its root bone's, without the import
                    // scale), so its barrel line is given in the world. In run b242_fx7 the bare barrel of the AK-12, part of
                    // the skinned gun mesh, stayed dark with the line given in the renderer's space.
                    _mpb.SetFloat(AxisSpaceId, 1f);
                    _mpb.SetVector(AxisRearId, rear);
                    _mpb.SetVector(AxisTipId, tip);
                    _mpb.SetVector(AxisUpId, muzzle.up);
                }
                else
                {
                    // The barrel line in the part's own space: the shader moves it with the part, so the glow cannot lag
                    // behind the mesh, whatever moves the gun after this point of the frame.
                    Matrix4x4 toLocal = part.copy.worldToLocalMatrix;
                    _mpb.SetFloat(AxisSpaceId, 0f);
                    _mpb.SetVector(AxisRearId, toLocal.MultiplyPoint3x4(rear));
                    _mpb.SetVector(AxisTipId, toLocal.MultiplyPoint3x4(tip));
                    _mpb.SetVector(AxisUpId, toLocal.MultiplyVector(muzzle.up));
                }
                part.copy.SetPropertyBlock(_mpb);
            }
            return heat;
        }

        // ------------------------------------------------------------------------------------------ the killcam's copy

        /// <summary>How far this gun glows now (0..1), 0 when it is not drawn glowing.</summary>
        public float GlowNow => _hotPartsOn ? _glow : 0f;

        /// <summary>The glow of this gun on a render copy of it (the killcam's). The copy has no scripts: <see cref="Show"/> is
        /// called for it with the glow of the moment that is shown.</summary>
        public sealed class CopyGlow
        {
            private readonly LR2GunFx _fx;
            private readonly Transform _muzzle;
            private readonly System.Collections.Generic.List<HotPart> _parts = new System.Collections.Generic.List<HotPart>(8);

            internal CopyGlow(LR2GunFx fx, Transform copy)
            {
                _fx = fx;
                _muzzle = Twin(fx._gun.transform, fx._muzzle, copy);
                foreach (var part in fx._hotParts)
                {
                    if (part.source == null) continue;
                    var twin = Twin(fx._gun.transform, part.source.transform, copy);
                    var r = twin != null ? twin.GetComponent<Renderer>() : null;
                    if (r == null) continue;
                    // the copy may carry the live glow objects, which hold no heat of their own
                    for (int i = twin.childCount - 1; i >= 0; i--)
                        if (twin.GetChild(i).name == HotPartName) twin.GetChild(i).gameObject.SetActive(false);
                    var own = new System.Collections.Generic.List<HotPart>(1);
                    fx.AddHotPartTo(r, own);
                    _parts.AddRange(own);
                }
            }

            public int Count => _muzzle != null ? _parts.Count : 0;

            public void Show(float glow)
            {
                if (_muzzle == null || _fx == null) return;
                bool on = glow > 0.01f;
                if (on) _fx.DrawGlow(_parts, _muzzle, glow);
                else for (int i = 0; i < _parts.Count; i++) if (_parts[i].copy != null) _parts[i].copy.enabled = false;
            }

            private static Transform Twin(Transform root, Transform t, Transform copy)
            {
                if (t == root) return copy;
                if (t == null || t.parent == null) return null;
                var parent = Twin(root, t.parent, copy);
                if (parent == null) return null;
                // the same place among the children of the same name
                int nth = 0;
                for (int i = 0; i < t.GetSiblingIndex(); i++) if (t.parent.GetChild(i).name == t.name) nth++;
                for (int i = 0; i < parent.childCount; i++)
                    if (parent.GetChild(i).name == t.name && nth-- == 0) return parent.GetChild(i);
                return null;
            }
        }

        public CopyGlow GlowOnCopy(GameObject copy) => copy != null && _glowMat != null && _mpb != null && _muzzle != null ? new CopyGlow(this, copy.transform) : null;

        // ------------------------------------------------------------------------------------------ ornament

        private void TryBuildOrnament()
        {
            if (_ornamentTried || !ornamentEnabled) return;
            // no charm on the gatling: its chain lay across the front, before the barrels
            if (_gun != null && _gun.TryGetComponent(out LR2.Weapons.Special.LR2SpecialWeaponController special) && special.Kind == LR2.Weapons.Special.SpecialWeaponKind.Gatling) return;
            var owner = _gun.Owner;
            if (owner == null) return;               // not equipped yet: ask again
            _ornamentTried = true;
            if (!owner.IsLocalPlayer) return;        // cost: the local player's gun only
            var src = _gun.GetComponentInChildren<Renderer>();
            _ornament = LR2GunOrnament.Create(_lib, _gun.transform, _gun.BareMuzzlePosition, _muzzle.rotation, _port != _muzzle ? _port : null, src,
                ornamentAhead, ornamentHighest, ornamentGravity, ornamentDamping, ornamentSwingShare, ornamentSwingLimit, ornamentScale);
        }

        // ------------------------------------------------------------------------------------------ frame

        private void OnEnable()
        {
            if (_ornament != null) _ornament.SetActive(true);
        }

        private void OnDisable()
        {
            if (_ornament != null) _ornament.SetActive(false);
            if (_mpb != null) HideHotParts();
        }

        private void LateUpdate()
        {
            if (_gun == null) return;
            float dt = Time.deltaTime;

            if (!_ornamentTried && Time.unscaledTime >= _nextOwnerCheck)
            {
                _nextOwnerCheck = Time.unscaledTime + 0.5f;
                TryBuildOrnament();
            }

            float ads = 0f;
            var owner = _gun.Owner;
            if (owner != null && owner.IsLocalPlayer) ads = Mathf.Clamp01(_gun.AdsEased);

            UpdateGlow(dt);
            if (_shimmer != null)
            {
                bool suppressed = _gun.SuppressorRadius > 0f;
                _shimmer.Tick(dt, _gun.BarrelHeat, HotLength(suppressed), suppressed ? _gun.SuppressorRadius : barrelGlowRadius, ads, _glow);
            }
            if (_ornament != null) _ornament.Tick(dt);
            if (_smoke != null)
            {
                int shot = _gun.ShotCounter;
                float strength = 1f - 0.5f * ads;
                bool suppressed = _gun.IsSuppressed;
                if (shot != _smokeShot) _smoke.Shots(shot > _smokeShot ? shot - _smokeShot : 1, _muzzle, _port, suppressed, strength);
                _smokeShot = shot;
                bool hotSuppressor = _gun.SuppressorRadius > 0f;
                _smoke.Tick(dt, _glow, _muzzle, HotLength(hotSuppressor), hotSuppressor ? _gun.SuppressorRadius : barrelGlowRadius, strength);
            }
        }

        /// <summary>After the gun was drawn elsewhere for his own view (LR2BodyLife).</summary>
        internal void FollowDrawn() => _ornament?.Follow();

        /// <summary>Called when the gun's heat is cleared (new life): heat waves and glow go at once.</summary>
        public void ResetFx()
        {
            _glow = 0f;
            _glowUnlocked = false;
            if (_shimmer != null) _shimmer.Clear();
            if (_mpb != null) HideHotParts();
            if (_ornament != null) _ornament.Reset();
            if (_smoke != null) { _smoke.Clear(); _smokeShot = _gun != null ? _gun.ShotCounter : 0; }
        }

        private void OnDestroy()
        {
            if (_glowLight != null) Destroy(_glowLight.gameObject);
            DestroyHotParts();
            if (_ornament != null) _ornament.Destroy();
            if (_smoke != null) _smoke.Destroy();
        }
    }
}
