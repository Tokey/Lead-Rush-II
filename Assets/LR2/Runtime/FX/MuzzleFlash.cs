using UnityEngine;

namespace LR2.FX
{
    /// <summary>
    /// Muzzle flash: particle burst + a very short light pulse that lights up the surroundings.
    /// B242: the prefab now carries two looks. "Legacy" is the old one (one soft quad, two streaks, four puffs). "V2" is a
    /// flipbook flash (side jets and a front star, a different frame on every shot), a few spark streaks, and a
    /// small dim pop for a suppressed gun; no smoke. V2 is used when <see cref="LR2WeaponFxSettings.Enabled"/> is true; in
    /// legacy-lighting and scripted runs the old look plays exactly as before. A prefab built before B242 has no roots and
    /// behaves as it always did.
    /// </summary>
    public class MuzzleFlash : MonoBehaviour
    {
        /// <summary>One v2 particle system and how many particles each shot emits (random in the range, both ends included).</summary>
        [System.Serializable]
        public struct EmitSlot
        {
            public ParticleSystem system;
            public Vector2Int count;
        }

        [SerializeField] private ParticleSystem[] particles;
        [SerializeField] private Light flashLight;
        [SerializeField, Min(0.005f)] private float lightDuration = 0.028f;
        [SerializeField] private Vector2 intensityRange = new Vector2(0.70f, 1.00f);
        [SerializeField] private bool randomRoll = true;

        [Header("Weapon FX v2 (B242)")]
        [SerializeField] private GameObject legacyRoot;
        [SerializeField] private GameObject v2Root;
        [SerializeField] private EmitSlot[] normalSlots;
        [SerializeField] private EmitSlot[] suppressedSlots;
        [Tooltip("Size of the v2 flash at full ADS, as a share of its hip size. Keeps the sight picture clear for the local player.")]
        [SerializeField, Range(0.2f, 1f)] private float adsFlashScale = 0.5f;
        [Tooltip("Light pulse at full ADS, as a share of the hip pulse (local player only).")]
        [SerializeField, Range(0.1f, 1f)] private float adsLightScale = 0.4f;
        [Tooltip("Light pulse of a suppressed shot, as a share of an unsuppressed one.")]
        [SerializeField, Range(0f, 0.5f)] private float suppressedLightScale = 0.07f;
        [SerializeField, Min(0.005f)] private float suppressedLightDuration = 0.02f;

        [Header("Suppressed flash (B291)")]
        [Tooltip("The first shot after a pause: air is back in the suppressor, the powder gas burns in it and a flash comes out of the front.")]
        [SerializeField] private EmitSlot[] suppressedFirstSlots;
        [Tooltip("Seconds without a shot after which the next one is such a first shot.")]
        [SerializeField, Min(0.1f)] private float firstPopAfter = 1.2f;
        [Tooltip("Light pulse of that first shot, as a share of an unsuppressed one.")]
        [SerializeField, Range(0f, 1f)] private float firstPopLightScale = 0.3f;

        private float _baseIntensity;
        private float _baseRange;
        private float _lightOffAt;
        private float _lightOnAt;
        private float _lightPeak;
        private bool _lightDecays;
        private bool _useV2;
        private float _lastSuppressedAt = -99f;
        private float _lastPlayedAt = -99f;
        private int _inRow;
        private LR2.Weapons.LR2Firearm _firearm;
        // the shooter's own gun: how much the dark may raise its flash's light (others' guns keep the full raise, to be seen by)
        private const float OwnDarkMost = 8f;

        /// <summary>Strength of the last shot's flash before the sight scale: 1 for an open muzzle, less for a suppressed shot
        /// (LR2ShooterGlow lights the shooter with it).</summary>
        public float LastShare { get; private set; } = 1f;

        /// <summary>True when this flash plays the v2 look.</summary>
        public bool UsesV2 => _useV2;

        /// <summary>Editor builder only: wires the legacy and v2 child groups (see LR2WeaponFxBuilder.AddMuzzleFlashV2).</summary>
        public void ConfigureV2(GameObject legacy, GameObject v2, EmitSlot[] normal, EmitSlot[] suppressed)
        {
            legacyRoot = legacy;
            v2Root = v2;
            normalSlots = normal;
            suppressedSlots = suppressed;
        }

        /// <summary>Editor builder only (B291): the systems of the first suppressed shot after a pause.</summary>
        public void ConfigureSuppressedFirst(EmitSlot[] first) => suppressedFirstSlots = first;

        private void Awake()
        {
            _useV2 = v2Root != null && normalSlots != null && normalSlots.Length > 0 && LR2WeaponFxSettings.Enabled;
            if (v2Root != null) v2Root.SetActive(_useV2);
            if (legacyRoot != null) legacyRoot.SetActive(!_useV2);

            if (_useV2)
            {
                // the puff and the gas use the lit particle shader: without the sun and ambient values every shot would puff black
                LR2ParticleLightSync.Ensure();
                // the v2 systems loop with no emission of their own: every shot calls Emit, so a second shot inside the
                // duration of the first still gets its flash (Play on a system that is still playing would not restart it)
                StartAll(normalSlots);
                StartAll(suppressedSlots);
                StartAll(suppressedFirstSlots);
                if (LR2RealFx.Flash) ShortStar(normalSlots);
                if (LR2RealFx.Big) LR2MuzzleStar.Ensure();        // its pictures are drawn now, not at the first shot
            }
            else if (particles == null || particles.Length == 0)
            {
                particles = legacyRoot != null ? legacyRoot.GetComponentsInChildren<ParticleSystem>(true) : GetComponentsInChildren<ParticleSystem>(true);
            }
            if (flashLight == null) flashLight = GetComponentInChildren<Light>(true);
            if (flashLight != null)
            {
                _baseIntensity = Mathf.Min(flashLight.intensity, 3600f);
                flashLight.intensity = _baseIntensity;
                _baseRange = flashLight.range;
                flashLight.enabled = false;
                // the flash's light lit the rain and fog so much that the whole view went pale: hardly any of it in the air
                if (_useV2 && LR2RealFx.Big && flashLight.TryGetComponent(out UnityEngine.Rendering.HighDefinition.HDAdditionalLightData air)) air.volumetricDimmer = 0.005f;
            }
        }

        /// <param name="ads">0 at the hip to 1 in the sight; only the local player passes a value above 0.</param>
        public void Play(float ads = 0f)
        {
            if (randomRoll) transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            LastShare = 1f;
            if (_useV2)
            {
                ads = Mathf.Clamp01(ads);
                v2Root.transform.localScale = Vector3.one * Mathf.Lerp(1f, adsFlashScale, ads);
                if (!LR2RealFx.FireBall) EmitAll(normalSlots, ads);      // the prefab's star, jets and sparks are thin bright lines
                float dark = 1f, held = 1f;
                if (LR2RealFx.Flash)
                {
                    // the hot gas at the muzzle, a different shape on every shot; not in front of the own sight
                    if (ads < 0.5f) LR2FlashCore.Emit(transform, 1f - ads);
                    // the same flash lights far more of what is round it when the eye is used to the dark
                    float t = Mathf.InverseLerp(Mathf.Log10(4000f), Mathf.Log10(150f), Mathf.Log10(Mathf.Max(1f, LR2ParticleLightSync.SceneLux)));
                    dark = Mathf.Lerp(1f, 4.5f, t);
                    held = Mathf.Lerp(1f, 1.5f, t);       // and the eye holds it a little longer
                    if (flashLight != null) flashLight.range = Mathf.Lerp(_baseRange, _baseRange * 1.7f, t);
                }
                if (LR2RealFx.Big)
                {
                    bool sighted = ads > 0.5f || LR2MuzzleStar.Sighted(transform);
                    LR2MuzzleStar.Emit(transform, ads);
                    if (ads < 0.5f && !LR2RealFx.FireBall) LR2TracerFx.MuzzleSparks(transform.position, transform.forward);
                    // the prefab's light is some 250 candela: it could not be seen on a wall. Much more in the dark, a little more by
                    // day, and held for three frames
                    float night = Mathf.InverseLerp(Mathf.Log10(20000f), Mathf.Log10(2500f), Mathf.Log10(Mathf.Max(1f, LR2ParticleLightSync.SceneLux)));
                    // down the own sight hardly more than before: the glass and the whole picture went bright yellow
                    dark *= sighted ? Mathf.Lerp(1.5f, 16f, night) : Mathf.Lerp(3f, 48f, night);
                    held *= 1.8f;
                    if (flashLight != null)
                    {
                        flashLight.range = Mathf.Lerp(_baseRange * 1.3f, _baseRange * 2.1f, night);
                        if (flashLight.transform != transform)
                        {
                            float ahead = Physics.Raycast(transform.position, transform.forward, out var wall, 1.1f, LR2.Core.LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                                ? Mathf.Max(0.05f, wall.distance - 0.15f) : 1.1f;
                            flashLight.transform.position = transform.position + transform.forward * ahead + Vector3.up * 0.2f;
                        }
                    }
                }
                if (_firearm == null) _firearm = GetComponentInParent<LR2.Weapons.LR2Firearm>(true);
                bool own = _firearm != null && _firearm.Owner != null && _firearm.Owner.IsViewedFirstPerson;
                if (own) dark = Mathf.Min(dark, OwnDarkMost);
                // a gun above some 900 rounds a minute never lets the light go out: one pulse for every third round
                _inRow = Time.time - _lastPlayedAt < 0.065f ? _inRow + 1 : 0;
                _lastPlayedAt = Time.time;
                if (_inRow % 3 == 0) PulseLight(Mathf.Lerp(1f, adsLightScale, ads) * dark, lightDuration * held);
                return;
            }
            if (particles != null)
                foreach (var p in particles)
                    if (p != null) p.Play(true);

            if (flashLight != null)
            {
                flashLight.intensity = _baseIntensity * Random.Range(intensityRange.x, intensityRange.y);
                flashLight.enabled = true;
                _lightOffAt = Time.time + lightDuration;
                _lightDecays = false;
            }
        }

        /// <summary>
        /// A shot from a suppressed gun. Does nothing with the legacy look. B291 (user 12-18: "supressor should also have some
        /// muzzle flash"): a suppressor does not remove the flash, it hides most of it. The first shot after a pause burns the air
        /// that is back in the can ("first round pop"): a dull orange ball of about 12 cm at the front cap and a few sparks.
        /// The shots after it burn in their own spent gas: a small dim pop, now and then a spark.
        /// </summary>
        public void PlaySuppressed(float ads = 0f)
        {
            LastShare = 0f;
            if (!_useV2 || suppressedSlots == null || suppressedSlots.Length == 0) return;
            if (randomRoll) transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            if (flashLight != null && flashLight.transform != transform) flashLight.transform.localPosition = Vector3.zero;
            v2Root.transform.localScale = Vector3.one * Mathf.Lerp(1f, adsFlashScale, Mathf.Clamp01(ads));
            float now = Time.time;
            bool first = suppressedFirstSlots != null && suppressedFirstSlots.Length > 0 && now - _lastSuppressedAt >= firstPopAfter;
            _lastSuppressedAt = now;
            LastShare = first ? 0.33f : 0.1f;
            if (LR2RealFx.FireBall) LR2MuzzleStar.Emit(transform, ads, first ? 0.42f : 0.24f, first ? 0.4f : 0.2f);
            else EmitAll(first ? suppressedFirstSlots : suppressedSlots, Mathf.Clamp01(ads));
            PulseLight(first ? firstPopLightScale : suppressedLightScale, first ? lightDuration : suppressedLightDuration);
        }

        private static void StartAll(EmitSlot[] slots)
        {
            if (slots == null) return;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i].system != null && !slots[i].system.isPlaying) slots[i].system.Play(false);
        }

        /// <summary>No long streaks: the sparks of the flash are a few centimetres, its side jets shorter.</summary>
        private static void ShortStar(EmitSlot[] slots)
        {
            foreach (var s in slots)
            {
                if (s.system == null) continue;
                if (s.system.name == "Sparks")
                {
                    var r = s.system.GetComponent<ParticleSystemRenderer>();
                    r.velocityScale = 0.004f;
                    r.lengthScale = 1.2f;
                }
                else if (s.system.name.StartsWith("FlashJet", System.StringComparison.Ordinal))
                {
                    var main = s.system.main;
                    var size = main.startSize;
                    main.startSize = new ParticleSystem.MinMaxCurve(size.constantMin * 0.65f, size.constantMax * 0.65f);
                }
            }
        }

        private static void EmitAll(EmitSlot[] slots, float ads)
        {
            if (slots == null) return;
            for (int i = 0; i < slots.Length; i++)
            {
                var s = slots[i];
                if (s.system == null) continue;
                int n = Random.Range(s.count.x, s.count.y + 1);
                if (n > 0) s.system.Emit(n);
            }
        }

        private void PulseLight(float scale, float duration)
        {
            if (flashLight == null) return;
            _lightPeak = _baseIntensity * Random.Range(intensityRange.x, intensityRange.y) * scale;
            flashLight.intensity = _lightPeak;
            flashLight.enabled = _lightPeak > 1f;
            _lightOnAt = Time.time;
            _lightOffAt = _lightOnAt + duration;
            _lightDecays = true;
        }

        private void Update()
        {
            if (flashLight == null || !flashLight.enabled) return;
            float now = Time.time;
            if (now >= _lightOffAt)
            {
                flashLight.enabled = false;
                return;
            }
            // v2: the pulse starts at its peak and falls off, instead of a flat block
            if (_lightDecays) flashLight.intensity = _lightPeak * (1f - (now - _lightOnAt) / (_lightOffAt - _lightOnAt));
        }

        private void OnDisable()
        {
            if (flashLight != null) flashLight.enabled = false;
        }
    }
}
