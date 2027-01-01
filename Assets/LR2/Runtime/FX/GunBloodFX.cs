using System.Collections.Generic;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LR2.FX
{
    /// <summary>
    /// Wet crimson 3D blood droplets welded tightly onto the held weapon's receiver/barrel (parented to ActiveItem,
    /// strictly forward of camera near plane) plus subtle peripheral lens specks on taking damage.
    /// </summary>
    [DefaultExecutionOrder(910)]    // 12-24: the runoff is drawn (LateUpdate) once the gun is in its final pose
    public partial class GunBloodFX : MonoBehaviour
    {
        public static GunBloodFX Instance { get; private set; }

        private const int MaxScreenDroplets = 12;
        private const int MaxGunDroplets = 28;
        /// <summary>12-19: water beads in the rain have their own cap, so the rain does not wash a hit's blood away.</summary>
        private const int MaxGunWater = 44;
        /// <summary>The beads a running drop leaves behind may go this far past the two caps; then it leaves none.</summary>
        private const int TrailRoom = 24;
        private const float WaterPerSecond = 6f;

        private struct ScreenDroplet
        {
            public RectTransform rt;
            public RawImage img;
            public float age;
            public float lifetime;
            public float baseWidth;
            public float baseHeight;
            public float dripSpeed;
            public float maxAlpha;
            public bool active;
        }

        private struct GunDroplet
        {
            public GameObject go;
            public Transform host;
            public Vector3 baseLocalPos;
            public Vector3 localSlipDir;
            public float baseScale;
            public float slideSpeed;
            public float maxSlide;
            public float age;
            public float lifetime;
            // 12-19 (user: "do same physics for the on screen water stuff on the gun"): the drop as the lens drops behave
            public bool water, bead, onGrid;
            public Vector3 localNormal;
            public float size;          // metres (the sphere's and the splat's scale)
            public float invScale;      // host units per metre
            public float runUntil, waitUntil, runSpeed;
            public Vector3 trailFrom;
            public float stretch;       // the bead's own oval (kept when it grows or shrinks)
            public Renderer r;          // q139: blood dries on the gun as on the sleeves
            public bool pinned;         // review q143: held at a lip, off the known surface or left as a trail bead; no jolt frees it early
        }

        private Combatant _player;
        private SoldierController _soldier;
        private Object _lastItem;
        private float _nextLowHealthDrip;
        private bool _wasDead;

        private Canvas _screenCanvas;
        private readonly ScreenDroplet[] _screenPool = new ScreenDroplet[MaxScreenDroplets];
        private readonly List<GunDroplet> _gunDrops = new List<GunDroplet>(MaxGunDroplets);

        private Texture2D[] _screenTexs;
        private Texture2D _gunSplatTex;
        private Material _gunBeadMat;
        private Material _gunSplatMat;
        private Material _gunWaterMat;
        private float _waterDue, _nextWater, _shakeUntil;
        // review q133: the landmarks, the top envelope and the layer of the gun in hand, kept for 5 s (the rain lands a batch every
        // 0.5 s and each look-up walked the whole gun)
        private Transform _cRoot, _cMuzzle, _cEject, _cAim;
        private float _cUntil, _cTopY, _cHullX, _cZMin = float.NaN, _cZMax = float.NaN;
        private int _cLayer = -1;
        private Mesh _quadMesh;
        private Mesh _sphereMesh;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBoot()
        {
            if (Combatant.FindLocalPlayer() != null) EnsureInstance();
        }

        public static GunBloodFX EnsureInstance()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("[LR2 GunBloodFX]");
            Instance = go.AddComponent<GunBloodFX>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            BuildTexturesAndMaterials();
            BuildScreenCanvas();
            GameEvents.Hit += OnHit;
            GameEvents.ShotFired += OnShot;
            GameEvents.Killed += OnKilled;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            GameEvents.Hit -= OnHit;
            GameEvents.ShotFired -= OnShot;
            GameEvents.Killed -= OnKilled;

            ClearGunDroplets();
            ClearClothDrops();
            DestroyRunoff();
            if (_clothBloodMat != null) Destroy(_clothBloodMat);
            if (_clothWetMat != null) Destroy(_clothWetMat);
            if (_screenCanvas != null) Destroy(_screenCanvas.gameObject);
            if (_gunBeadMat != null) Destroy(_gunBeadMat);
            if (_gunSplatMat != null) Destroy(_gunSplatMat);
            if (_gunWaterMat != null) Destroy(_gunWaterMat);
            if (_gunSplatTex != null) Destroy(_gunSplatTex);
            if (_splatMeshes != null) foreach (var m in _splatMeshes) if (m != null) Destroy(m);
            if (_soakMeshes != null) foreach (var m in _soakMeshes) if (m != null) Destroy(m);
            if (_runMeshes != null) foreach (var m in _runMeshes) if (m != null) Destroy(m);
            if (_gridBake != null) Destroy(_gridBake);
            if (_screenTexs != null)
            {
                foreach (var t in _screenTexs)
                    if (t != null) Destroy(t);
            }
        }

        private void Update()
        {
            BindPlayer();
            float dt = Time.unscaledDeltaTime;

            if (_player != null)
            {
                bool dead = !_player.IsAlive;
                if (dead && !_wasDead)
                {
                    ClearGunDroplets();
                    ClearClothDrops();
                }
                else if (!dead && _wasDead)
                {
                    ClearGunDroplets();
                    ClearClothDrops();
                    _armsOf = null;      // measure the arms again for the new life
                    ClearScreenDroplets();
                }
                _wasDead = dead;

                var curItem = _soldier != null ? _soldier.ActiveItem : null;
                if (curItem != _lastItem)
                {
                    ClearGunDroplets();
                    _lastItem = curItem;
                }

                // Very subtle edge drip when critically wounded
                if (!LR2Dismember.ReducedBlood && !dead && _player.Health != null && _player.Health.Normalized < 0.35f && Time.unscaledTime >= _nextLowHealthDrip)
                {
                    _nextLowHealthDrip = Time.unscaledTime + Random.Range(2.2f, 3.6f);
                    float edgeX = Random.value < 0.5f ? -1f : 1f;
                    SplashScreenDroplets(1, 0.25f, edgeX, Random.Range(-0.8f, 0.8f));
                }
            }

            RainOnGun();
            UpdateScreenDroplets(dt);
            UpdateGunDroplets(Time.deltaTime);
            UpdateClothDrops(Time.deltaTime);
        }

        /// <summary>
        /// 12-19 (user: "why did u not do the blood drop and water droplets stuff on cloths and guns yet? that must be done", B306 item 5,
        /// B269): under an open sky in the rain, beads of water land on the top of the gun, about six a second in a downpour, fewer in
        /// a drizzle; under a roof none come and those there run off or dry. Landed in batches twice a second (the gun's height map
        /// is measured once per batch).
        /// </summary>
        private static bool GunDropsEnabled => s_dropsOn ??=        // asked every frame: a look through the command line is garbage
            (!LR2RunFlags.HasFlag("-lr2AimBench") && !LR2GraphicsCli.LegacyLighting)
            || LR2RunFlags.HasFlag("-lr2GunDrops")
            || LR2RunFlags.HasFlag("-lr2PairShots");
        private static bool? s_dropsOn;

        private void RainOnGun()
        {
            if (!GunDropsEnabled || RunoffOn) { _waterDue = 0f; return; }       // the runoff rains on the real surface itself
            var ws = LR2.World.WeatherSystem.Instance;
            bool open = ws != null && !ws.CameraIndoors && ws.EffectiveRain > 0.1f && _player != null && _player.IsAlive
                        && _soldier != null && _soldier.ActiveItem != null && !LR2.World.KillcamDirector.IsPlaying;
            if (!open) { _waterDue = 0f; return; }
            _waterDue += Time.deltaTime * ws.EffectiveRain * WaterPerSecond;
            if (Time.time < _nextWater || _waterDue < 1f) return;
            _nextWater = Time.time + 0.5f;
            int n = Mathf.Min(6, Mathf.FloorToInt(_waterDue));
            _waterDue -= n;
            SplashGunDroplets(n, 0.5f, true);
        }

        /// <summary>A shot jolts the gun: for a moment the bigger drops let go and run (the recoil shakes them loose).</summary>
        private void OnShot(ShotEvent e)
        {
            if (_player != null && e.shooter == _player) _shakeUntil = Time.time + 0.12f;
        }

        private void BindPlayer()
        {
            if (_player == null) _player = Combatant.FindLocalPlayer();
            if (_soldier == null && _player != null) _soldier = _player.GetComponent<SoldierController>();
        }

        private void OnHit(HitEvent e)
        {
            if (LR2Dismember.ReducedBlood) return;
            if (_player == null) BindPlayer();
            if (_player == null || e.damage <= 0f) return;

            if (e.victim == _player)
            {
                float sev = Mathf.Clamp01(e.damage / 35f);
                ComputeHitScreenBias(e.point, e.direction, out float biasX, out float biasY);

                // Subtle peripheral lens droplets (1-3)
                int screenCount = e.damage >= 22f ? 3 : e.damage >= 12f ? 2 : 1;
                SplashScreenDroplets(screenCount, sev, biasX, biasY);

                int gunCount = Mathf.RoundToInt(Mathf.Lerp(4f, 9f, sev));
                SplashGunDroplets(gunCount, sev);
                LandOnCloth(Mathf.RoundToInt(Mathf.Lerp(1f, 3f, sev)), false, sev);
            }
            else if (e.attacker == _player && e.victim != _player)
            {
                // Point-blank CQB splatter on gun metal only (never floating in front of lens)
                float dist = Vector3.Distance(_player.Position, e.point);
                if (dist < 3.4f)
                {
                    float closeFactor = Mathf.Clamp01(1f - dist / 3.4f);
                    SplashGunDroplets(Mathf.RoundToInt(Mathf.Lerp(2f, 5f, closeFactor)), closeFactor * 0.75f);
                    LandOnCloth(Mathf.RoundToInt(Mathf.Lerp(1f, 4f, closeFactor)), false, closeFactor * 0.75f);
                }
            }
        }

        private void OnKilled(KillEvent e)
        {
            if (LR2Dismember.ReducedBlood || _player == null) return;
            if (e.victim == _player)
            {
                SplashScreenDroplets(2, 0.7f, 0f, 0f);
                return;
            }
            if (e.killer == _player && e.victim != null)
            {
                float dist = Vector3.Distance(_player.Position, e.victim.Position);
                if (dist < 3.6f) { SplashGunDroplets(e.headshot ? 4 : 2, 0.8f); LandOnCloth(e.headshot ? 3 : 2, false, 0.8f); }
            }
        }

        /// <summary>B442: splashes blood onto the executing player's gloves/sleeves and knife blade using deterministic dice.</summary>
        public static void SplashExecutionBlood(Combatant attacker, float severity, uint seed)
        {
            if (Instance == null || attacker == null || attacker != Instance._player || LR2Dismember.ReducedBlood) return;
            Instance.LandOnCloth(Mathf.RoundToInt(Mathf.Lerp(4f, 8f, severity)), false, severity);
            Instance.SplashKnifeBlood(Mathf.RoundToInt(Mathf.Lerp(4f, 7f, severity)), severity, seed);
        }

        private void SplashKnifeBlood(int count, float severity, uint seed)
        {
            if (_soldier == null || _soldier.IsDead || !(_soldier.ActiveItem is LR2.Weapons.LR2Melee knife)) return;
            if (_gunBeadMat == null || _gunSplatMat == null) return;
            Transform root = knife.transform;
            var renderers = root.GetComponentsInChildren<Renderer>(false);
            if (renderers == null || renderers.Length == 0) return;
            Renderer picked = null;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null && renderers[i].enabled && !renderers[i].name.StartsWith("[LR2_", System.StringComparison.Ordinal))
                {
                    picked = renderers[i];
                    break;
                }
            }
            if (picked == null) return;
            Bounds localB = picked is MeshRenderer && picked.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null
                ? mf.sharedMesh.bounds
                : picked is SkinnedMeshRenderer smr && smr.sharedMesh != null
                    ? smr.sharedMesh.bounds
                    : new Bounds(new Vector3(0f, 0.14f, 0f), new Vector3(0.02f, 0.18f, 0.03f));

            uint rng = seed == 0u ? 0x6D2B79F5u : seed;
            float Next01() { unchecked { rng = rng * 1664525u + 1013904223u; } return (rng >> 8) * (1f / 16777216f); }
            Vector3 lossy = root.lossyScale;
            float invScale = 1f / Mathf.Max(0.25f, (Mathf.Abs(lossy.x) + Mathf.Abs(lossy.y) + Mathf.Abs(lossy.z)) / 3f);
            int targetLayer = picked.gameObject.layer;

            for (int n = 0; n < count; n++)
            {
                int same = 0, oldest = -1;
                for (int q = 0; q < _gunDrops.Count; q++)
                    if (!_gunDrops[q].water) { same++; if (oldest < 0) oldest = q; }
                if (same >= MaxGunDroplets && oldest >= 0)
                {
                    if (_gunDrops[oldest].go != null) Destroy(_gunDrops[oldest].go);
                    _gunDrops.RemoveAt(oldest);
                }
                bool bead = Next01() < 0.55f;
                float u = 0.25f + 0.68f * Next01();
                float side = Next01() < 0.5f ? -1f : 1f;
                Vector3 localPos = new Vector3(
                    localB.center.x + side * localB.extents.x * (0.65f + 0.30f * Next01()),
                    Mathf.Lerp(localB.min.y, localB.max.y, u),
                    localB.center.z + (Next01() - 0.5f) * localB.size.z * 0.7f);
                Vector3 localNormal = new Vector3(side, 0.1f, 0f).normalized;
                float size = bead
                    ? Mathf.Lerp(0.004f, 0.0075f, Next01()) * Mathf.Lerp(0.85f, 1.2f, severity)
                    : Mathf.Lerp(0.009f, 0.017f, Next01()) * Mathf.Lerp(0.85f, 1.2f, severity);

                var go = new GameObject(bead ? "[LR2_KnifeBloodBead]" : "[LR2_KnifeBloodSplat]");
                go.layer = targetLayer;
                go.transform.SetParent(root, false);
                go.transform.localPosition = localPos;
                go.transform.localRotation = Quaternion.LookRotation(bead ? localNormal : -localNormal, Vector3.up) * Quaternion.Euler(0f, 0f, Next01() * 360f);
                Mesh splatMesh = _splatMeshes != null && _splatMeshes.Length > 0
                    ? _splatMeshes[(int)(Next01() * _splatMeshes.Length) % _splatMeshes.Length]
                    : _quadMesh;
                go.AddComponent<MeshFilter>().sharedMesh = bead ? _sphereMesh : splatMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = bead ? _gunBeadMat : _gunSplatMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = true;
                float localBase = size * invScale;
                float stretch = 0.85f + 0.35f * Next01();
                go.transform.localScale = bead
                    ? new Vector3(localBase, localBase * stretch, localBase * 0.34f)
                    : new Vector3(localBase, localBase * stretch, localBase);

                _gunDrops.Add(new GunDroplet
                {
                    go = go,
                    host = root,
                    baseLocalPos = localPos,
                    localSlipDir = Vector3.down,
                    baseScale = localBase,
                    slideSpeed = bead ? 0.0005f * invScale : 0f,
                    maxSlide = 0.003f * invScale,
                    age = 0f,
                    lifetime = Mathf.Lerp(28f, 46f, Next01()),
                    r = mr,
                    water = false,
                    bead = bead,
                    onGrid = false,
                    localNormal = localNormal,
                    size = size,
                    invScale = invScale,
                    waitUntil = Time.time + 0.4f,
                    trailFrom = localPos,
                    stretch = stretch,
                    pinned = true
                });
            }
        }

        private void ComputeHitScreenBias(Vector3 hitPoint, Vector3 dir, out float biasX, out float biasY)
        {
            biasX = 0f;
            biasY = 0f;
            if (_soldier == null || _soldier.ViewCamera == null) return;
            Transform camT = _soldier.ViewCamera.transform;
            Vector3 toSource = -dir;
            if (toSource.sqrMagnitude < 0.01f && _player != null)
                toSource = hitPoint - _player.ChestPosition;
            if (toSource.sqrMagnitude < 0.001f) return;
            Vector3 local = camT.InverseTransformDirection(toSource.normalized);
            biasX = Mathf.Clamp(local.x, -1f, 1f);
            biasY = Mathf.Clamp(local.y, -1f, 1f);
        }

        // ------------------------------------------------------------------ subtle peripheral screen blood specks
        private void BuildScreenCanvas()
        {
            var go = new GameObject("[LR2 ScreenBloodCanvas]", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            _screenCanvas = go.AddComponent<Canvas>();
            _screenCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _screenCanvas.sortingOrder = 6;

            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;   // B224: 1920 x 1080 units always fit, also on an ultrawide screen

            for (int i = 0; i < MaxScreenDroplets; i++)
            {
                var dGo = new GameObject($"BloodDrop_{i}", typeof(RectTransform));
                dGo.transform.SetParent(go.transform, false);
                var rt = (RectTransform)dGo.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.72f);

                var img = dGo.AddComponent<RawImage>();
                img.texture = _screenTexs[i % _screenTexs.Length];
                img.raycastTarget = false;
                img.color = Color.clear;
                dGo.SetActive(false);

                _screenPool[i] = new ScreenDroplet { rt = rt, img = img, active = false };
            }
        }

        private void SplashScreenDroplets(int count, float severity, float biasX, float biasY)
        {
            for (int n = 0; n < count; n++)
            {
                int slot = PickScreenSlot();
                ref var d = ref _screenPool[slot];

                float angle = Random.Range(0f, Mathf.PI * 2f);
                if (Mathf.Abs(biasX) + Mathf.Abs(biasY) > 0.25f && Random.value < 0.75f)
                {
                    float baseAng = Mathf.Atan2(biasY, biasX);
                    angle = baseAng + Random.Range(-0.85f, 0.85f);
                }

                // Keep lens specks strictly near screen perimeter so center sightline stays unobstructed
                float radiusX = Random.Range(560f, 910f);
                float radiusY = Random.Range(340f, 505f);
                float x = Mathf.Clamp(Mathf.Cos(angle) * radiusX, -920f, 920f);
                float y = Mathf.Clamp(Mathf.Sin(angle) * radiusY, -505f, 505f);

                if (Mathf.Abs(x) < 460f && Mathf.Abs(y) < 280f)
                {
                    if (Mathf.Abs(x) > Mathf.Abs(y)) x = (x >= 0f ? 1f : -1f) * Random.Range(480f, 720f);
                    else y = (y >= 0f ? 1f : -1f) * Random.Range(300f, 440f);
                }

                float size = Random.Range(12f, 26f) * Mathf.Lerp(0.8f, 1.15f, severity);
                float aspect = Random.Range(0.75f, 1.25f);
                d.baseWidth = size * aspect;
                d.baseHeight = size / aspect;
                d.rt.anchoredPosition = new Vector2(x, y);
                d.rt.sizeDelta = new Vector2(d.baseWidth, d.baseHeight);
                d.rt.localEulerAngles = new Vector3(0f, 0f, Random.Range(-16f, 16f));
                d.img.texture = _screenTexs[Random.Range(0, _screenTexs.Length)];

                d.age = 0f;
                d.lifetime = Random.Range(3.4f, 6.0f);
                d.dripSpeed = Random.Range(3f, 9f);
                d.maxAlpha = Random.Range(0.14f, 0.28f) * Mathf.Lerp(0.7f, 1f, severity);
                d.active = true;
                d.rt.gameObject.SetActive(true);
            }
        }

        private int PickScreenSlot()
        {
            int oldest = 0;
            float oldestRatio = -1f;
            for (int i = 0; i < _screenPool.Length; i++)
            {
                if (!_screenPool[i].active) return i;
                float ratio = _screenPool[i].age / Mathf.Max(0.1f, _screenPool[i].lifetime);
                if (ratio > oldestRatio)
                {
                    oldestRatio = ratio;
                    oldest = i;
                }
            }
            return oldest;
        }

        private void UpdateScreenDroplets(float dt)
        {
            float healMult = (_player != null && _player.Health != null && _player.Health.Normalized > 0.88f) ? 1.6f : 1f;
            for (int i = 0; i < _screenPool.Length; i++)
            {
                ref var d = ref _screenPool[i];
                if (!d.active) continue;
                d.age += dt * healMult;
                if (d.age >= d.lifetime)
                {
                    d.active = false;
                    d.rt.gameObject.SetActive(false);
                    continue;
                }

                float t = d.age / d.lifetime;
                float pop = Mathf.Clamp01(d.age / 0.08f);
                float popScale = Mathf.Lerp(1.2f, 1f, pop * pop);
                float fade = t < 0.45f ? 1f : Mathf.Clamp01((1f - t) / 0.55f);

                float drip = Mathf.Max(0f, d.age - 0.4f);
                float stretchY = 1f + Mathf.Clamp01(drip * 0.1f) * 0.35f;
                d.rt.anchoredPosition -= new Vector2(0f, d.dripSpeed * dt * Mathf.Clamp01(drip * 0.8f));
                d.rt.sizeDelta = new Vector2(d.baseWidth * popScale, d.baseHeight * popScale * stretchY);

                Color c = Color.Lerp(new Color(0.82f, 0.07f, 0.07f, 1f), new Color(0.36f, 0.02f, 0.03f, 1f), t);
                c.a = d.maxAlpha * pop * fade;
                d.img.color = c;
            }
        }

        private void ClearScreenDroplets()
        {
            for (int i = 0; i < _screenPool.Length; i++)
            {
                _screenPool[i].active = false;
                if (_screenPool[i].rt != null) _screenPool[i].rt.gameObject.SetActive(false);
            }
        }

        public int ActiveGunDropletCount => _gunDrops.Count + RunoffCount();
        /// <summary>How near the eye a drop on the gun may sit (camera space z), as the placement uses it (q138: the receiver top the
        /// hip view shows is 7 to 20 cm away). The QA check reads it, so the two cannot drift apart.</summary>
        public static float NearLimit(Camera cam) => Mathf.Max(0.07f, (cam != null ? cam.nearClipPlane : 0.02f) * 2.5f);
        public float LastMeasuredTopY { get; private set; } = -1f;

        public float[] GetActiveGunDropletLocalY()
        {
            var ys = new float[_gunDrops.Count];
            for (int i = 0; i < _gunDrops.Count; i++)
                ys[i] = _gunDrops[i].go != null ? _gunDrops[i].go.transform.localPosition.y : 0f;
            return ys;
        }

        // ------------------------------------------------------------------ 3D gun blood drops welded onto weapon mesh
        private void MeasureWeaponTopEnvelope(Transform weaponRoot, float zMin, float zMax, float fallbackY, bool isCompactPistol, out float topY, out float halfX)
        {
            topY = fallbackY + (isCompactPistol ? 0.018f : 0.032f);
            halfX = isCompactPistol ? 0.012f : 0.019f;

            float measuredTop = float.MinValue;
            float measuredMaxX = 0f;
            bool any = false;

            foreach (var r in weaponRoot.GetComponentsInChildren<Renderer>(false))
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                string rn = r.gameObject.name;
                if (rn.StartsWith("[LR2_", System.StringComparison.Ordinal) || rn.Contains("Laser") || rn.Contains("Muzzle") ||
                    rn.Contains("Crosshair") || rn.Contains("Particle") || rn.Contains("Flame") || rn.Contains("Smoke"))
                    continue;
                if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;

                Mesh mesh = null;
                if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null) mesh = smr.sharedMesh;
                else if (r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null) mesh = mf.sharedMesh;
                if (mesh == null) continue;

                if (mesh.isReadable)
                {
                    var verts = mesh.vertices;
                    Matrix4x4 toRoot = weaponRoot.worldToLocalMatrix * r.transform.localToWorldMatrix;
                    int step = Mathf.Max(1, verts.Length / 350);
                    for (int vi = 0; vi < verts.Length; vi += step)
                    {
                        Vector3 p = toRoot.MultiplyPoint3x4(verts[vi]);
                        if (p.z < zMin || p.z > zMax) continue;
                        if (Mathf.Abs(p.x) > 0.038f || p.y > 0.095f || p.y < -0.05f) continue;
                        if (p.y > measuredTop) measuredTop = p.y;
                        measuredMaxX = Mathf.Max(measuredMaxX, Mathf.Abs(p.x));
                        any = true;
                    }
                }
                else
                {
                    Bounds lb = r.localBounds;
                    if (lb.size.sqrMagnitude < 1e-6f) continue;
                    Matrix4x4 toRoot = weaponRoot.worldToLocalMatrix * r.transform.localToWorldMatrix;
                    Vector3 min = lb.min, max = lb.max;
                    for (int c = 0; c < 8; c++)
                    {
                        Vector3 pt = toRoot.MultiplyPoint3x4(new Vector3(
                            (c & 1) == 0 ? min.x : max.x,
                            (c & 2) == 0 ? min.y : max.y,
                            (c & 4) == 0 ? min.z : max.z));
                        if (Mathf.Abs(pt.x) <= 0.05f && pt.y <= 0.085f && pt.y > measuredTop)
                        {
                            measuredTop = pt.y;
                            any = true;
                        }
                    }
                }
            }

            if (any)
            {
                topY = Mathf.Clamp(measuredTop, fallbackY + 0.006f, fallbackY + (isCompactPistol ? 0.036f : 0.062f));
                if (measuredMaxX > 0.008f) halfX = Mathf.Clamp(measuredMaxX * 0.85f, 0.011f, 0.023f);
            }
        }

        // ------------------------------------------------------------------ the gun seen from above, as a height map
        // One height for the whole gun let drops hang in the air over the handguard, at the height of the sight. The map holds
        // the highest surface of the gun for each 4 mm square, so a drop lies on the metal that is really under it.
        private const float GridCell = 0.004f;
        private const int GridNx = 13;                              // +-26 mm across
        private const float GridNone = -10f;
        private float[] _grid;
        // B216: which part of the gun is on top in each cell, so a drop is carried by the slide, bolt or magazine it landed on
        private Transform[] _gridOwner;
        private Transform _rasterOwner;
        private Renderer _rasterRend;
        private int _rasterSub;
        private Renderer[] _gridRend;          // review q143: which renderer and which of its materials is on top, for the colour of
        private int[] _gridSub;                // the water on it (a part can have several materials)
        private int _gridNz, _gridRenderers;
        private float _gridZ0;
        private Transform _gridRoot;
        private Mesh _gridBake;
        private static readonly List<Vector3> s_verts = new List<Vector3>();
        private static readonly List<int> s_tris = new List<int>();

        private void BuildHeightGrid(Transform root, float zMin, float zMax)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(false);
            int usable = 0;
            // q140: the drops of rain ([LR2_WaterBead]) counted as parts of the gun, so every bead rebuilt the map and drew itself into it
            foreach (var r in renderers)
                if (!r.gameObject.name.StartsWith("[LR2_", System.StringComparison.Ordinal)) usable++;
            if (_gridRoot == root && _gridRenderers == usable && _grid != null && _gridZ0 <= zMin + GridCell && _gridZ0 + _gridNz * GridCell >= zMax - GridCell) return;
            _gridRoot = root;
            _gridRenderers = usable;
            _seenUntil = 0f;                                        // a new map: the squares the eye sees are listed again
            _gridZ0 = zMin - GridCell * 4f;
            _gridNz = Mathf.Clamp(Mathf.CeilToInt((zMax - zMin) / GridCell) + 8, 4, 260);
            if (_grid == null || _grid.Length < GridNx * _gridNz)
            {
                _grid = new float[GridNx * _gridNz];
                _gridOwner = new Transform[_grid.Length];
                _gridRend = new Renderer[_grid.Length];
                _gridSub = new int[_grid.Length];
            }
            for (int i = 0; i < _grid.Length; i++) { _grid[i] = GridNone; _gridOwner[i] = null; _gridRend[i] = null; _gridSub[i] = 0; }

            foreach (var r in renderers)
            {
                if (!r.enabled || r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                string rn = r.gameObject.name;
                if (rn.StartsWith("[LR2_", System.StringComparison.Ordinal) || rn.Contains("Laser") || rn.Contains("Muzzle") || rn.Contains("Crosshair") || rn.Contains("Reticle")
                    || rn.Contains("Lens") || rn.Contains("Glass") || rn.Contains("Particle") || rn.Contains("Flame") || rn.Contains("Smoke")) continue;
                Mesh mesh = null;
                if (r is SkinnedMeshRenderer smr)
                {
                    if (smr.sharedMesh == null || !smr.sharedMesh.isReadable) continue;
                    if (_gridBake == null) _gridBake = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                    smr.BakeMesh(_gridBake, true);
                    mesh = _gridBake;
                }
                else if (r.TryGetComponent<MeshFilter>(out var mf)) mesh = mf.sharedMesh;
                if (mesh == null || !mesh.isReadable) continue;
                // a skinned part moves by its bones, not its own transform: drops on it stay with the gun
                _rasterOwner = r is SkinnedMeshRenderer ? root : r.transform;

                Matrix4x4 m = root.worldToLocalMatrix * r.transform.localToWorldMatrix;
                mesh.GetVertices(s_verts);
                for (int i = 0; i < s_verts.Count; i++) s_verts[i] = m.MultiplyPoint3x4(s_verts[i]);
                _rasterRend = r;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    if (mesh.GetTopology(sub) != MeshTopology.Triangles) continue;
                    _rasterSub = sub;
                    mesh.GetTriangles(s_tris, sub);
                    for (int t = 0; t + 2 < s_tris.Count; t += 3)
                        RasterTop(s_verts[s_tris[t]], s_verts[s_tris[t + 1]], s_verts[s_tris[t + 2]]);
                }
            }
            s_verts.Clear();
            s_tris.Clear();
        }

        private void RasterTop(Vector3 a, Vector3 b, Vector3 c)
        {
            float minY = Mathf.Min(a.y, Mathf.Min(b.y, c.y)), maxY = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
            if (minY > 0.095f || maxY < -0.05f) return;
            float gx0 = -GridNx * 0.5f * GridCell;
            int ix0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - gx0) / GridCell - 0.5f));
            int ix1 = Mathf.Min(GridNx - 1, Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - gx0) / GridCell - 0.5f));
            if (ix0 > ix1) return;
            int iz0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - _gridZ0) / GridCell - 0.5f));
            int iz1 = Mathf.Min(_gridNz - 1, Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) - _gridZ0) / GridCell - 0.5f));
            if (iz0 > iz1) return;
            float det = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
            if (Mathf.Abs(det) < 1e-12f) return;                    // upright: it has no top
            for (int iz = iz0; iz <= iz1; iz++)
            {
                float z = _gridZ0 + (iz + 0.5f) * GridCell;
                for (int ix = ix0; ix <= ix1; ix++)
                {
                    float x = gx0 + (ix + 0.5f) * GridCell;
                    float u = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / det;
                    float v = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / det;
                    if (u < -0.001f || v < -0.001f || u + v > 1.001f) continue;
                    float y = u * a.y + v * b.y + (1f - u - v) * c.y;
                    int k = iz * GridNx + ix;
                    if (y <= 0.095f && y > _grid[k]) { _grid[k] = y; _gridOwner[k] = _rasterOwner; _gridRend[k] = _rasterRend; _gridSub[k] = _rasterSub; }
                }
            }
        }

        private float GridAt(float x, float z)
        {
            if (_grid == null) return GridNone;
            int ix = Mathf.FloorToInt((x + GridNx * 0.5f * GridCell) / GridCell), iz = Mathf.FloorToInt((z - _gridZ0) / GridCell);
            return ix < 0 || iz < 0 || ix >= GridNx || iz >= _gridNz ? GridNone : _grid[iz * GridNx + ix];
        }

        private Material MaterialAt(float x, float z)
        {
            if (_gridRend == null) return null;
            int ix = Mathf.FloorToInt((x + GridNx * 0.5f * GridCell) / GridCell), iz = Mathf.FloorToInt((z - _gridZ0) / GridCell);
            if (ix < 0 || iz < 0 || ix >= GridNx || iz >= _gridNz) return null;
            var r = _gridRend[iz * GridNx + ix];
            return r != null ? MaterialOf(r, _gridSub[iz * GridNx + ix]) : null;
        }

        private static readonly List<Material> s_mats = new List<Material>(8);

        /// <summary>The material a renderer draws a sub-mesh with (a mesh with more sub-meshes than materials draws the rest with the last).</summary>
        private static Material MaterialOf(Renderer r, int sub)
        {
            if (r == null) return null;
            r.GetSharedMaterials(s_mats);
            return s_mats.Count == 0 ? null : s_mats[Mathf.Clamp(sub, 0, s_mats.Count - 1)];
        }

        private Transform GridOwnerAt(float x, float z)
        {
            if (_gridOwner == null) return null;
            int ix = Mathf.FloorToInt((x + GridNx * 0.5f * GridCell) / GridCell), iz = Mathf.FloorToInt((z - _gridZ0) / GridCell);
            return ix < 0 || iz < 0 || ix >= GridNx || iz >= _gridNz ? null : _gridOwner[iz * GridNx + ix];
        }

        /// <summary>Height and slope of the gun's top at a place, over a patch of +-half. False where the patch hangs over an edge.</summary>
        private bool TopAt(float x, float z, float half, float maxStep, out float y, out Vector3 normal)
        {
            normal = Vector3.up;
            y = GridAt(x, z);
            if (y <= GridNone + 1f) return false;
            float h = Mathf.Max(half, GridCell);
            float l = GridAt(x - h, z), r = GridAt(x + h, z), n = GridAt(x, z - h), f = GridAt(x, z + h);
            if (Mathf.Abs(l - y) > maxStep || Mathf.Abs(r - y) > maxStep || Mathf.Abs(n - y) > maxStep || Mathf.Abs(f - y) > maxStep) return false;
            normal = new Vector3((l - r) / (2f * h), 1f, (n - f) / (2f * h)).normalized;
            return true;
        }

        /// <summary>True when nothing of the gun lies between a place on it and the eye (both in the space of the gun).</summary>
        private bool SeenFrom(Vector3 eye, Vector3 p)
        {
            Vector3 d = eye - p;
            float len = d.magnitude;
            if (len < 0.01f) return true;
            d /= len;
            float gx = GridNx * 0.5f * GridCell, z1 = _gridZ0 + _gridNz * GridCell;
            for (float s = GridCell * 1.5f; s < len; s += GridCell)
            {
                Vector3 q = p + d * s;
                if (q.y > 0.1f) return true;
                // the map is a box in x and z and the line starts in it: once out, it stays out
                if (q.x < -gx || q.x > gx || q.z < _gridZ0 || q.z > z1) return true;
                if (GridAt(q.x, q.z) > q.y + 0.001f) return false;
            }
            return true;
        }

        // q137: every square of the height map the eye sees, listed once and kept half a second while the eye stays put
        private struct SeenCell { public Vector3 p, n; public float dist; }
        private readonly List<SeenCell> _seenCells = new List<SeenCell>(512);
        private Transform _seenRoot;
        private Vector3 _seenEye;
        private float _seenUntil;
        private readonly int[] _gunCounts = new int[8];
        private int _runs, _trails, _joins;     // q141: for the checks, the lens rules at work on the gun (runs, beads left, beads taken up)
        private Vector3 _gunDiagEye, _gunDiagAim;

        private string GunDiag() => System.FormattableString.Invariant(
            $"gun top squares {_gunCounts[0]}: {_gunCounts[1]} seen; on an edge {_gunCounts[2]}, steep {_gunCounts[3]}, hidden {_gunCounts[4]}, in the sight window {_gunCounts[5]}, off the picture {_gunCounts[6]}, too near the eye {_gunCounts[7]}; eye ({_gunDiagEye.x:0.000},{_gunDiagEye.y:0.000},{_gunDiagEye.z:0.000}) aim ({_gunDiagAim.x:0.000},{_gunDiagAim.y:0.000},{_gunDiagAim.z:0.000}) map z {_gridZ0:0.000}..{_gridZ0 + _gridNz * GridCell:0.000}; runs {_runs}, trail beads {_trails}, joined {_joins}; colours from{MeanColours()}");

        private void ListSeenCells(Transform root, Camera viewCam, Transform camT, Vector3 eyeLocal, Vector3 aimLocal, Vector3 fwd)
        {
            if (_seenRoot == root && Time.time < _seenUntil && (eyeLocal - _seenEye).sqrMagnitude < 0.004f * 0.004f) return;
            _seenRoot = root;
            _seenEye = eyeLocal;
            _seenUntil = Time.time + 2f;      // review q139: at 0.5 s it ran out as each rain batch came, a full scan twice a second
            _seenCells.Clear();
            int surf = 0, edge = 0, steep = 0, hidden = 0, axis = 0, off = 0, near = 0;
            float gx0 = -GridNx * 0.5f * GridCell;
            float nearZ = NearLimit(viewCam);
            for (int iz = 0; iz < _gridNz; iz++)
                for (int ix = 0; ix < GridNx; ix++)
                {
                    if (_grid[iz * GridNx + ix] <= GridNone + 1f) continue;
                    surf++;
                    float x = gx0 + (ix + 0.5f) * GridCell, z = _gridZ0 + (iz + 0.5f) * GridCell;
                    if (!TopAt(x, z, 0.004f, 0.006f, out float y, out Vector3 n)) { edge++; continue; }
                    if (n.y < 0.6f) { steep++; continue; }
                    var p = new Vector3(x, y, z);
                    if (!SeenFrom(eyeLocal, p + Vector3.up * 0.001f)) { hidden++; continue; }
                    if (InSightWindow(p, aimLocal, fwd)) { axis++; continue; }
                    Vector3 w = root.TransformPoint(p);
                    if (viewCam != null)
                    {
                        Vector3 vp = viewCam.WorldToViewportPoint(w);
                        if (vp.z <= 0f || vp.x < 0.03f || vp.x > 0.97f || vp.y < 0.03f || vp.y > 0.97f) { off++; continue; }
                    }
                    // q138: the eye sits 8.5 cm over the gun just behind the sight, so the top the hip view shows (the receiver behind
                    // the sight) is 7 to 20 cm away: the old 22 cm limit left none of it
                    Vector3 c = camT.InverseTransformPoint(w);
                    if (c.z < nearZ || c.magnitude < nearZ + 0.02f) { near++; continue; }
                    _seenCells.Add(new SeenCell { p = p, n = n, dist = c.magnitude });
                }
            // the reasons, written out only when a check asks (GunDiag)
            _gunCounts[0] = surf; _gunCounts[1] = _seenCells.Count; _gunCounts[2] = edge; _gunCounts[3] = steep; _gunCounts[4] = hidden;
            _gunCounts[5] = axis; _gunCounts[6] = off; _gunCounts[7] = near;
            _gunDiagEye = eyeLocal;
            _gunDiagAim = aimLocal;
        }

        /// <summary>A place the player looks through when aiming: under the line of the sight, inside its window (q137: was a 7.5 cm
        /// ball round the aim point, which took the whole top of a holo sight, the only part of the gun the hip view sees past it).</summary>
        private static bool InSightWindow(Vector3 p, Vector3 aimLocal, Vector3 fwd)
        {
            Vector3 rel = p - aimLocal;
            float along = Vector3.Dot(rel, fwd);
            Vector3 across = rel - fwd * along;
            return Mathf.Abs(along) < 0.07f && Mathf.Abs(across.x) < 0.016f && across.y > -0.03f && across.y < 0.012f;
        }

        /// <summary>For the checks: how many of the drops the player can see past the sight and the rest of the gun.</summary>
        public int CountVisibleDrops(Camera cam)
        {
            int n = 0;
            if (cam == null) return 0;
            n = RunoffVisible(cam);
            foreach (var d in _gunDrops)
            {
                if (d.go == null || d.host == null) continue;
                Vector3 v = cam.WorldToViewportPoint(d.go.transform.position);
                if (v.z > 0f && v.x > 0f && v.x < 1f && v.y > 0f && v.y < 1f
                    && SeenFrom(d.host.InverseTransformPoint(cam.transform.position), d.go.transform.localPosition + Vector3.up * 0.001f)) n++;
            }
            return n;
        }

        /// <summary>For the checks: how far a drop lies over (+) or under (-) the top of the gun, NaN when that is not known.</summary>
        public float GapToGun(Vector3 localPos)
        {
            float y = GridAt(localPos.x, localPos.z);
            return y <= GridNone + 1f ? float.NaN : localPos.y - y;
        }

        private void SplashGunDroplets(int count, float severity, bool water = false)
        {
            if (_soldier == null || _soldier.IsDead || _soldier.ActiveItem == null) return;
            Transform weaponRoot = _soldier.ActiveItem.transform;
            if (weaponRoot == null || !weaponRoot.gameObject.activeInHierarchy) return;

            Camera viewCam = _soldier.ViewCamera;
            Transform camT = viewCam != null ? viewCam.transform : _soldier.transform;

            // Locate structural landmarks in weaponRoot's 1:1 meter local space (never scaled 100x FBX SkinnedMesh containers)
            bool fresh = _cRoot != weaponRoot || Time.time >= _cUntil;
            if (fresh)
            {
                _cRoot = weaponRoot;
                _cUntil = Time.time + 5f;
                _cMuzzle = FindDeepChild(weaponRoot, "Muzzle");
                _cEject = FindDeepChild(weaponRoot, "EjectionPort");
                _cAim = FindDeepChild(weaponRoot, "AimPoint") ?? FindDeepChild(weaponRoot, "DefaultAimPoint");
                _cLayer = -1;
                _cZMin = float.NaN;
            }
            Transform muzzleT = _cMuzzle, ejectT = _cEject, aimT = _cAim;

            Vector3 ejectLocal = ejectT != null ? weaponRoot.InverseTransformPoint(ejectT.position) : new Vector3(0.01f, 0.0f, 0.06f);
            Vector3 muzzleLocal = muzzleT != null ? weaponRoot.InverseTransformPoint(muzzleT.position) : ejectLocal + Vector3.forward * 0.40f;
            Vector3 aimLocal = aimT != null ? weaponRoot.InverseTransformPoint(aimT.position) : new Vector3(0f, 0.055f, -0.25f);

            // B136n: Use horizontal bore span and the real upper-receiver / top-rail envelope so droplets always land ON TOP
            // of the weapon (visible in 1P), never slung underneath the barrel where Muzzle.y dips negative.
            Vector3 flatDelta = new Vector3(muzzleLocal.x - ejectLocal.x, 0f, muzzleLocal.z - ejectLocal.z);
            float boreLen = Mathf.Max(0.14f, flatDelta.magnitude);
            Vector3 fwd = flatDelta.sqrMagnitude > 1e-4f ? flatDelta / flatDelta.magnitude : Vector3.forward;
            bool isCompactPistol = boreLen < 0.28f;

            // The ejection port alone: until B242 the muzzle point was always lower than it (both came from the gun's bounding
            // box), so this is the same height as before now that the muzzle point sits on the barrel.
            float baseY = Mathf.Max(ejectLocal.y, 0.0f);
            Vector3 spineStart = new Vector3(0f, baseY, ejectLocal.z - (isCompactPistol ? 0.03f : 0.05f));
            Vector3 spineEnd = spineStart + fwd * Mathf.Clamp(boreLen * 0.68f, 0.08f, 0.27f);
            float zLo = Mathf.Min(spineStart.z, spineEnd.z), zHi = Mathf.Max(spineStart.z, spineEnd.z);
            if (float.IsNaN(_cZMin) || Mathf.Abs(_cZMin - zLo) > 1e-4f || Mathf.Abs(_cZMax - zHi) > 1e-4f)
            {
                MeasureWeaponTopEnvelope(weaponRoot, zLo, zHi, baseY, isCompactPistol, out _cTopY, out _cHullX);
                _cZMin = zLo; _cZMax = zHi;
            }
            float topY = _cTopY, hullRadiusX = _cHullX;
            LastMeasuredTopY = topY;
            // The map reaches back to the eye, so that it also knows the sight, which hides a part of the gun from the player.
            // q139: and past it (the receiver goes on behind the eye; a drop running back fell off the end of the map)
            BuildHeightGrid(weaponRoot, Mathf.Min(spineStart.z, spineEnd.z) - 0.30f, Mathf.Max(spineStart.z, spineEnd.z));
            bool haveGrid = false;
            for (int i = 0; i < GridNx * _gridNz && !haveGrid; i++) haveGrid = _grid[i] > GridNone + 1f;

            Vector3 eyeLocal = weaponRoot.InverseTransformPoint(camT.position);

            Vector3 lossy = weaponRoot.lossyScale;
            float invScale = 1f / Mathf.Max(0.25f, (Mathf.Abs(lossy.x) + Mathf.Abs(lossy.y) + Mathf.Abs(lossy.z)) / 3f);
            int targetLayer = weaponRoot.gameObject.layer;

            // Pick a visible renderer layer on weapon if different
            if (_cLayer < 0)
            {
                _cLayer = targetLayer;
                foreach (var r in weaponRoot.GetComponentsInChildren<Renderer>(false))
                {
                    if (r != null && r.enabled && r.gameObject.activeInHierarchy && !r.gameObject.name.StartsWith("[LR2_", System.StringComparison.Ordinal))
                    {
                        _cLayer = r.gameObject.layer;
                        break;
                    }
                }
            }
            targetLayer = _cLayer;

            for (int n = 0; n < count; n++)
            {
                // the oldest of the same kind goes first
                int cap = water ? MaxGunWater : MaxGunDroplets, same = 0, oldest = -1;
                for (int q = 0; q < _gunDrops.Count; q++)
                    if (_gunDrops[q].water == water) { same++; if (oldest < 0) oldest = q; }
                if (same >= cap && oldest >= 0)
                {
                    if (_gunDrops[oldest].go != null) Destroy(_gunDrops[oldest].go);
                    _gunDrops.RemoveAt(oldest);
                }

                Vector3 localPos = Vector3.zero;
                Vector3 localNormal = Vector3.up;
                bool valid = false;
                bool bead = water || Random.value < 0.55f;                // blood stands in beads on metal, and lies in smears
                float pickedDist = 1f;

                // q136 pictures: a holo sight covers the receiver from the ejection port forward, so in the hip view most of the strip
                // was hidden and after 30 tries a drop landed unchecked, under the sight; q137: with the check always on, 60 random tries
                // found nothing. Now every square of the gun's top the eye sees is listed and a drop goes on one of those (none: no drop).
                if (haveGrid)
                {
                    ListSeenCells(weaponRoot, viewCam, camT, eyeLocal, aimLocal, fwd);
                    for (int attempt = 0; attempt < 12 && !valid && _seenCells.Count > 0; attempt++)
                    {
                        var c = _seenCells[Random.Range(0, _seenCells.Count)];
                        if (attempt < 6)
                        {
                            // nearer drops are bigger in the picture: of two, the nearer one more often
                            var c2 = _seenCells[Random.Range(0, _seenCells.Count)];
                            if (c2.dist < c.dist && Random.value < 0.65f) c = c2;
                        }
                        if (attempt >= 4) bead = true;              // no flat place for a smear: a small drop fits anywhere
                        float x = c.p.x + Random.Range(-0.45f, 0.45f) * GridCell, z = c.p.z + Random.Range(-0.45f, 0.45f) * GridCell;
                        pickedDist = c.dist;
                        if (TopAt(x, z, bead ? 0.004f : 0.009f, bead ? 0.006f : 0.0025f, out float sy, out Vector3 sn) && sn.y >= 0.6f
                            && SeenFrom(eyeLocal, new Vector3(x, sy + 0.001f, z)))
                        {
                            localPos = new Vector3(x, sy, z);
                            localNormal = sn;
                            valid = true;
                        }
                        else if (bead)
                        {
                            localPos = c.p;                         // the middle of the square passed every test for a bead
                            localNormal = c.n;
                            valid = true;
                        }
                    }
                }
                else for (int attempt = 0; attempt < 30; attempt++)
                {
                    if (attempt == 12) bead = true;                 // no flat place for a smear: a small drop fits anywhere
                    float tAlong = Random.Range(haveGrid ? -0.85f : 0.10f, 0.96f);
                    Vector3 spine = Vector3.LerpUnclamped(spineStart, spineEnd, tAlong);

                    // 85% directly along the top rail / upper receiver / slide top, 15% on the upper-left bevel (0 under barrel)
                    bool placeOnTop = Random.value < 0.85f;
                    if (placeOnTop)
                    {
                        float rx = Random.Range(-0.68f, 0.68f) * hullRadiusX;
                        localNormal = new Vector3(rx / Mathf.Max(0.005f, hullRadiusX) * 0.25f, 1f, 0f).normalized;
                        localPos = new Vector3(spine.x + rx, topY + 0.0012f, spine.z);
                    }
                    else
                    {
                        float rx = -hullRadiusX * Random.Range(0.75f, 0.96f);
                        float yBevel = topY - Random.Range(0.002f, 0.008f);
                        localNormal = new Vector3(-0.62f, 0.78f, 0f).normalized;
                        localPos = new Vector3(spine.x + rx, yBevel, spine.z);
                    }

                    // Keep clear of AimPoint ocular sight axis during ADS
                    if (Vector3.Distance(localPos, aimLocal) < 0.075f) continue;

                    // Verify live camera clearance: strictly ahead of lens (>= 22 cm forward) so drops never float across screen
                    Vector3 worldPos = weaponRoot.TransformPoint(localPos);
                    Vector3 camLocal = camT.InverseTransformPoint(worldPos);
                    // 12-19 (user: "the blood and water droplet on top of the gun should be more on the visible surface ... make sure its
                    // seen by the player"): in the picture, not past its edge, and nearer drops first (they are bigger on the screen)
                    if (viewCam != null)
                    {
                        Vector3 vp = viewCam.WorldToViewportPoint(worldPos);
                        if (vp.z <= 0f || vp.x < 0.03f || vp.x > 0.97f || vp.y < 0.03f || vp.y > 0.97f) continue;
                        if (attempt < 20 && camLocal.magnitude > 0.62f && Random.value < 0.6f) continue;
                    }
                    if (camLocal.z >= 0.22f && Mathf.Sqrt(camLocal.x * camLocal.x + camLocal.y * camLocal.y + camLocal.z * camLocal.z) >= 0.24f)
                    {
                        valid = true;
                        break;
                    }
                }

                if (!valid) continue;

                float size = water
                    ? 0.0024f + 0.0042f * Mathf.Pow(Random.value, 2f)                  // 2.4-6.6 mm, most small (q135: 2 mm read as nothing)
                    : bead ? (0.0028f + 0.0075f * Mathf.Pow(Random.value, 2.2f)) * Mathf.Lerp(0.85f, 1.25f, severity)     // mostly small, a few large
                           : Random.Range(0.011f, 0.022f) * Mathf.Lerp(0.85f, 1.25f, severity);
                // q138/q139: the receiver top the hip view shows is 7 to 20 cm from the eye, where a 12 mm drop fills a corner of the
                // picture: everything smaller there (water less, a bead of rain is small already)
                float nearK = Mathf.Clamp(pickedDist / 0.25f, 0.5f, 1f);
                size *= water ? Mathf.Lerp(1f, nearK, 0.5f) : nearK;
                // a bead of water that lands on another joins it, as on the lens
                if (water && JoinWater(weaponRoot.TransformPoint(localPos), size)) continue;
                // 12-24: a bead of blood runs and drips over the real surface (a smear stays where it hit)
                if (bead && !water && RunoffBlood(weaponRoot, localPos, localNormal, size)) continue;

                var go = new GameObject(water ? "[LR2_WaterBead]" : bead ? "[LR2_BloodBead]" : "[LR2_BloodSplat]");
                go.layer = targetLayer;
                go.transform.SetParent(weaponRoot, false);
                go.transform.localPosition = localPos + localNormal * 0.0008f;

                Vector3 lookDir = bead ? localNormal : -localNormal;
                Vector3 upHint = Mathf.Abs(Vector3.Dot(lookDir, Vector3.up)) > 0.95f ? fwd : Vector3.up;
                go.transform.localRotation = Quaternion.LookRotation(lookDir, upHint) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));

                var mfDrop = go.AddComponent<MeshFilter>();
                // a third of the smears ran a little
                bool ran = !water && !bead && _runMeshes != null && Random.value < 0.35f;
                if (ran) go.transform.localRotation = Quaternion.LookRotation(lookDir, fwd) * Quaternion.Euler(0f, 0f, Random.Range(-35f, 35f));
                mfDrop.sharedMesh = bead ? _sphereMesh : ran ? _runMeshes[Random.Range(0, _runMeshes.Length)] : SplatMesh;
                var mrDrop = go.AddComponent<MeshRenderer>();
                mrDrop.sharedMaterial = water ? _gunWaterMat : bead ? _gunBeadMat : _gunSplatMat;
                mrDrop.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mrDrop.receiveShadows = true;
                if (water)
                {
                    SetWetColour(mrDrop, WetColourOf(haveGrid ? MaterialAt(localPos.x, localPos.z) : null, 0.82f));
                }

                // 12-19: half as big again as before (3-6 mm beads were a few pixels at 40 cm)
                float localBase = size * invScale;
                float stretch = Random.Range(0.85f, 1.2f);
                go.transform.localScale = bead
                    ? new Vector3(localBase, localBase * stretch, localBase * (water ? 0.5f : 0.34f))
                    : new Vector3(localBase, localBase * stretch, localBase);

                Vector3 hostGravity = weaponRoot.InverseTransformDirection(Vector3.down).normalized;
                Vector3 slip = Vector3.ProjectOnPlane(hostGravity, localNormal);
                if (slip.sqrMagnitude > 0.01f) slip.Normalize();
                else slip = Vector3.zero;

                var drop = new GunDroplet
                {
                    go = go,
                    host = weaponRoot,
                    baseLocalPos = go.transform.localPosition,
                    localSlipDir = slip,
                    baseScale = localBase,
                    slideSpeed = bead ? Random.Range(0.00035f, 0.0009f) * invScale : 0f,
                    maxSlide = Random.Range(0.002f, 0.0045f) * invScale,
                    age = 0f,
                    lifetime = water ? Random.Range(16f, 34f) : Random.Range(30f, 50f),     // q139: blood dries dark and stays
                    r = mrDrop,
                    water = water,
                    bead = bead,
                    onGrid = haveGrid,
                    localNormal = localNormal,
                    size = size,
                    invScale = invScale,
                    waitUntil = Time.time + Random.Range(0.2f, 1.4f),
                    trailFrom = go.transform.localPosition,
                    stretch = stretch,
                };
                // B216: a drop on a part that moves (slide, bolt, magazine, charging handle) rides with that part
                // q140 pictures: a part of this gun is often a box scaled along one axis (the receiver, a rail), and a drop made its
                // child was stretched with it into a long oval; it rides an empty child of the part that undoes the part's scale
                Transform part = haveGrid ? GridOwnerAt(localPos.x, localPos.z) : null;
                if (part != null && part != weaponRoot && part.IsChildOf(weaponRoot) && Mathf.Abs(part.lossyScale.x) > 1e-6f)
                    part = AnchorOn(part, weaponRoot);
                if (part != null && part != weaponRoot && part.IsChildOf(weaponRoot) && part.lossyScale.x > 1e-6f)
                {
                    float k = weaponRoot.lossyScale.x / part.lossyScale.x;
                    Vector3 slipWorld = weaponRoot.TransformDirection(slip);
                    go.transform.SetParent(part, true);
                    drop.host = part;
                    drop.baseLocalPos = go.transform.localPosition;
                    Vector3 sl = part.InverseTransformDirection(slipWorld);
                    drop.localSlipDir = sl.sqrMagnitude > 1e-8f ? sl.normalized : Vector3.zero;
                    drop.baseScale *= k;
                    drop.slideSpeed *= k;
                    drop.maxSlide *= k;
                    drop.invScale *= k;
                    drop.onGrid = false;     // the height map is of the gun's root, not of the moving part
                    drop.trailFrom = drop.baseLocalPos;
                    Vector3 nw = weaponRoot.TransformDirection(localNormal);
                    drop.localNormal = part.InverseTransformDirection(nw).normalized;
                }
                _gunDrops.Add(drop);
            }
        }

        private static Transform FindDeepChild(Transform root, string exactName)
        {
            if (root == null) return null;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t != null && t.name == exactName) return t;
            return null;
        }

        private float _nextGunTint;
        private Transform _accelRoot;
        private Vector3 _gunPrevPos, _gunVelS, _gunAccel, _testAccel;
        private float _testAccelUntil;
        private bool _haveVel;

        /// <summary>The gun's acceleration (world, m/s2), smoothed over about 60 ms; it is what throws drops along a level gun.</summary>
        private void TrackGunAccel(float dt)
        {
            var root = _soldier != null && _soldier.ActiveItem != null ? _soldier.ActiveItem.transform : null;
            if (root != _accelRoot || root == null)
            {
                // review q143: a new gun starts from its own speed, not from rest (a swap while running was read as a jolt)
                _accelRoot = root;
                _haveVel = false;
                _gunAccel = Vector3.zero;
                if (root != null) _gunPrevPos = root.position;
                return;
            }
            if (dt <= 1e-5f) return;
            Vector3 v = (root.position - _gunPrevPos) / dt;
            _gunPrevPos = root.position;
            if (v.sqrMagnitude > 30f * 30f) { _haveVel = false; _gunAccel = Vector3.zero; return; }   // a respawn or teleport
            if (!_haveVel) { _gunVelS = v; _haveVel = true; return; }
            // the speed over about 35 ms first, so a body moved in uneven steps does not ripple (review q143), then its change
            Vector3 prev = _gunVelS;
            _gunVelS = Vector3.Lerp(_gunVelS, v, 1f - Mathf.Exp(-dt / 0.035f));
            Vector3 a = Vector3.ClampMagnitude((_gunVelS - prev) / dt, 25f);
            if (Time.time < _testAccelUntil) a += _testAccel;
            _gunAccel = Vector3.Lerp(_gunAccel, a, 1f - Mathf.Exp(-dt / 0.06f));
        }

        /// <summary>Checks: jolt the gun as a sprint stop does (an acceleration in m/s2, world), for a while.</summary>
        public void TestJolt(Vector3 accel, float seconds)
        {
            _testAccel = accel;
            _testAccelUntil = Time.time + seconds;
        }
        private const string AnchorName = "[LR2_DropAnchor]";

        /// <summary>An empty child of a part of the gun whose scale undoes the part's own, so that it has the gun's (even) scale.</summary>
        private static Transform AnchorOn(Transform part, Transform root)
        {
            var a = part.Find(AnchorName);
            if (a == null)
            {
                a = new GameObject(AnchorName).transform;
                a.SetParent(part, false);
            }
            Vector3 ls = part.lossyScale;
            float u = root.lossyScale.x;
            float Undo(float v) => Mathf.Abs(v) < 1e-6f ? 1f : u / v;
            a.localScale = new Vector3(Undo(ls.x), Undo(ls.y), Undo(ls.z));
            return a;
        }

        private void UpdateGunDroplets(float dt)
        {
            float now = Time.time;
            TrackGunAccel(dt);
            bool dryTick = now >= _nextGunTint;                     // the drying colour, ten times a second
            if (dryTick) _nextGunTint = now + 0.1f;
            for (int i = _gunDrops.Count - 1; i >= 0; i--)
            {
                if (i >= _gunDrops.Count) continue;
                var d = _gunDrops[i];
                if (d.go == null || d.host == null)
                {
                    _gunDrops.RemoveAt(i);
                    continue;
                }

                d.age += dt;
                if (d.age >= d.lifetime || d.size <= 0f)
                {
                    Destroy(d.go);
                    _gunDrops.RemoveAt(i);
                    continue;
                }

                if (d.bead) Run(ref d, i, now, dt);
                if (d.size <= 0f)
                {
                    Destroy(d.go);
                    _gunDrops.RemoveAt(i);
                    continue;
                }

                // q139: fresh blood on the gun is a wet dark red that catches the light; over 25 s it dries to a dull brown
                if (!d.water && d.r != null && dryTick && d.age < 25.2f)
                {
                    _clothBlock ??= new MaterialPropertyBlock();
                    d.r.GetPropertyBlock(_clothBlock);
                    float dry = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(d.age / 25f));
                    _clothBlock.SetColor(ClothColorId, Color.Lerp(GunFreshBlood, GunDryBlood, dry));
                    _clothBlock.SetFloat(ClothSmoothId, Mathf.Lerp(d.bead ? 0.86f : 0.62f, 0.35f, dry));
                    d.r.SetPropertyBlock(_clothBlock);
                }

                float shrinkStart = d.lifetime * 0.65f;
                float remain = d.age > shrinkStart ? Mathf.Clamp01(1f - (d.age - shrinkStart) / (d.lifetime - shrinkStart)) : 1f;
                float sc = d.size * d.invScale * remain;
                Vector3 ls = d.go.transform.localScale;
                float st = d.stretch > 0f ? d.stretch : 1f;
                if (Mathf.Abs(ls.x - sc) > 1e-5f)
                    d.go.transform.localScale = d.bead ? new Vector3(sc, sc * st, sc * (d.water ? 0.5f : 0.34f)) : new Vector3(sc, sc * st, sc);

                _gunDrops[i] = d;
            }
        }

        /// <summary>
        /// 12-19 (user: "do same physics for the on screen water stuff on the gun"): the rules of the lens drops (LR2LensRain) on the
        /// gun. A small bead holds where it landed; once it has grown past a size (water 4.5 mm, blood 6.5 mm, which is thicker) it
        /// runs down the slope of the gun as the gun is held, for a fraction of a second, then rests and runs again. On the way it
        /// leaves small beads behind and shrinks, takes up the beads it meets, and where the metal ends it drips off. A shot jolts
        /// it loose sooner. The slope comes from the gun's height map, so the drop stays on the metal.
        /// </summary>
        private void Run(ref GunDroplet d, int self, float now, float dt)
        {
            // q135: blood is thick; it runs only from 8 mm and at half the pace (at 6.5 mm most of a splash ran off the gun in seconds)
            float runAt = (d.water ? 0.0045f : 0.008f) * (now < _shakeUntil ? 0.6f : 1f);
            // q142: the hip view holds the gun nearly level, so gravity alone hardly pulls along its top (84 runs began, none went
            // far enough to leave a bead). What moves drops on a real rifle is the rifle's own motion: the pull along the surface
            // is gravity less the gun's acceleration, in g, so a sprint stop, a shot or a fast turn throws them along it
            Vector3 slip = Vector3.ProjectOnPlane(d.host.InverseTransformDirection((Physics.gravity - _gunAccel) / 9.81f), d.localNormal);
            float pull = slip.magnitude;
            if (d.runUntil > 0f && now >= d.runUntil)
            {
                d.runUntil = 0f;
                d.waitUntil = now + Random.Range(0.4f, 2.2f);
                return;
            }
            if (d.runUntil <= 0f)
            {
                if (d.pinned && now >= d.waitUntil) d.pinned = false;
                // a hard jolt moves smaller drops too, and does not wait for the last run to settle (unless the drop is pinned)
                float need = runAt / Mathf.Max(1f, pull / 0.5f);
                if (d.size < need || pull < 0.16f || (now < d.waitUntil && (d.pinned || (now >= _shakeUntil && pull < 0.5f)))) return;
                d.runUntil = now + Random.Range(0.18f, 0.6f);
                _runs++;
                d.runSpeed = Random.Range(0.012f, 0.034f) * Mathf.Min(2.5f, d.size / runAt) * (now < _shakeUntil ? 1.6f : 1f) * (d.water ? 1f : 0.5f);
                d.trailFrom = d.go.transform.localPosition;
            }

            var tr = d.go.transform;
            if (pull < 0.1f) { d.runUntil = 0f; d.waitUntil = now + 0.5f; return; }   // the pull let go: it stops
            slip /= pull;
            Vector3 pos = tr.localPosition + slip * (d.runSpeed * Mathf.Clamp(pull / 0.35f, 0.6f, 2.5f) * dt * d.invScale);
            // a wobble across the slope, as the lens drops sway
            pos += Vector3.Cross(d.localNormal, slip) * (Mathf.Sin(now * 23f + self) * 0.15f * d.runSpeed * dt * d.invScale);

            if (d.onGrid && d.host == _gridRoot)
            {
                if (!TopAt(pos.x, pos.z, d.size * 0.5f * d.invScale, 0.004f * d.invScale, out float y, out Vector3 n))
                {
                    // off the gun: it drips off; at a step or a lip (or a moving part the height map saw elsewhere) it stops there
                    if (GridAt(pos.x, pos.z) <= GridNone + 1f) d.size = 0f;
                    else { d.runUntil = 0f; d.waitUntil = now + Random.Range(1.5f, 4f); d.pinned = true; }
                    return;
                }
                pos.y = y + 0.0008f;
                d.localNormal = n;
                tr.localRotation = Quaternion.LookRotation(n, Mathf.Abs(n.z) > 0.95f ? Vector3.up : Vector3.forward);
            }
            else if ((pos - d.baseLocalPos).magnitude > 0.006f * d.invScale)   // review q133: off the known surface a few mm only
            {
                d.runUntil = 0f;
                d.waitUntil = float.MaxValue;   // off the known surface: it stops where it is
                d.pinned = true;
                return;
            }
            tr.localPosition = pos;

            // a trail of small beads, the runner losing what it leaves
            if ((pos - d.trailFrom).magnitude > d.size * d.invScale * 1.5f && d.size > runAt * 0.7f)
            {
                float small = d.size * Random.Range(0.26f, 0.36f);
                if (Trail(d, d.trailFrom, small)) d.size = Mathf.Sqrt(Mathf.Max(0f, d.size * d.size - small * small));
                d.trailFrom = pos;
            }

            // what it runs into, it takes along
            for (int j = 0; j < _gunDrops.Count; j++)
            {
                if (j == self) continue;
                var o = _gunDrops[j];
                if (o.go == null || o.host != d.host || o.water != d.water || !o.bead || o.size <= 0f || o.lifetime <= o.age) continue;
                float reach = (d.size + o.size) * 0.5f * d.invScale * 0.9f;
                if ((o.go.transform.localPosition - pos).sqrMagnitude > reach * reach) continue;
                // q139: five blood drops ran together into one 12 mm bead, a blob in the corner of the picture
                d.size = Mathf.Min(d.water ? 0.008f : 0.009f, Mathf.Sqrt(d.size * d.size + o.size * o.size));
                d.lifetime = Mathf.Max(d.lifetime, d.age + 8f);
                o.size = 0f;
                o.go.SetActive(false);
                _joins++;
                _gunDrops[j] = o;
            }
        }

        /// <summary>Leaves a bead where a running drop has been; false when enough of its kind are on the gun. None is taken off to make
        /// room: this runs inside the loop over the drops.</summary>
        private bool Trail(GunDroplet d, Vector3 at, float size)
        {
            int same = 0;
            for (int q = 0; q < _gunDrops.Count; q++) if (_gunDrops[q].water == d.water) same++;
            if (same >= (d.water ? MaxGunWater : MaxGunDroplets) + TrailRoom) return false;
            var go = new GameObject(d.water ? "[LR2_WaterBead]" : "[LR2_BloodBead]");
            go.layer = d.go.layer;
            go.transform.SetParent(d.host, false);
            go.transform.localPosition = at;
            go.transform.localRotation = d.go.transform.localRotation;
            go.AddComponent<MeshFilter>().sharedMesh = _sphereMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = d.water ? _gunWaterMat : _gunBeadMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (d.r != null)
            {
                _wetBlock ??= new MaterialPropertyBlock();
                d.r.GetPropertyBlock(_wetBlock);
                mr.SetPropertyBlock(_wetBlock);                      // a trail is the colour of the drop that left it
            }
            _trails++;
            float sc = size * d.invScale;
            go.transform.localScale = new Vector3(sc, sc, sc * (d.water ? 0.5f : 0.34f));
            _gunDrops.Add(new GunDroplet
            {
                go = go, host = d.host, baseLocalPos = at, baseScale = sc, age = 0f, lifetime = Random.Range(5f, 12f),
                water = d.water, bead = true, onGrid = d.onGrid, localNormal = d.localNormal, size = size, invScale = d.invScale,
                waitUntil = float.MaxValue, trailFrom = at, stretch = 1f, r = mr, pinned = true,
            });
            return true;
        }

        /// <summary>A new bead of rain that lands on one already there makes it bigger instead.</summary>
        private bool JoinWater(Vector3 world, float size)
        {
            for (int j = 0; j < _gunDrops.Count; j++)
            {
                var o = _gunDrops[j];
                if (!o.water || o.go == null || o.size <= 0f) continue;
                float reach = (o.size + size) * 0.5f * 0.9f;
                if ((o.go.transform.position - world).sqrMagnitude > reach * reach) continue;
                o.size = Mathf.Min(0.008f, Mathf.Sqrt(o.size * o.size + size * size));     // q142: 12 mm beads near the eye were dark bubbles
                o.lifetime = Mathf.Max(o.lifetime, o.age + 12f);
                _gunDrops[j] = o;
                _joins++;
                return true;
            }
            return false;
        }

        private void ClearGunDroplets()
        {
            ClearRunoff();
            foreach (var d in _gunDrops)
                if (d.go != null) Destroy(d.go);
            _gunDrops.Clear();
        }

        // ------------------------------------------------------------------ procedural textures & meshes
        private void BuildTexturesAndMaterials()
        {
            _screenTexs = new[]
            {
                CreateDropletTexture(128, 11),
                CreateDropletTexture(128, 37),
                CreateDropletTexture(128, 73),
            };
            _gunSplatTex = CreateDropletTexture(128, 109);

            // only the built-in meshes are wanted; the objects live to the end of the frame, so they are switched off: never drawn
            // (their stock material has no shader in the player) and nothing hits them
            var tmpQ = GameObject.CreatePrimitive(PrimitiveType.Quad);
            tmpQ.SetActive(false);
            _quadMesh = tmpQ.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmpQ);

            var tmpS = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            tmpS.SetActive(false);
            _sphereMesh = tmpS.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmpS);

            Shader lit = Shader.Find("HDRP/Lit") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            _gunBeadMat = new Material(lit);
            _gunBeadMat.hideFlags = HideFlags.HideAndDontSave;
            // q139: (0.58, 0.02, 0.02) and nearly a mirror read as red paint in the sun
            if (_gunBeadMat.HasProperty("_BaseColor")) _gunBeadMat.SetColor("_BaseColor", GunFreshBlood);
            if (_gunBeadMat.HasProperty("_Color")) _gunBeadMat.SetColor("_Color", GunFreshBlood);
            if (_gunBeadMat.HasProperty("_Smoothness")) _gunBeadMat.SetFloat("_Smoothness", 0.84f);
            if (_gunBeadMat.HasProperty("_Metallic")) _gunBeadMat.SetFloat("_Metallic", 0.04f);
            if (_gunBeadMat.HasProperty("_EmissiveColor")) _gunBeadMat.SetColor("_EmissiveColor", Color.black);

            // 12-19: rain on the gun. A clear bead on dark metal reads as its highlight and a darker spot: nearly black, very smooth
            _gunWaterMat = new Material(lit);
            _gunWaterMat.hideFlags = HideFlags.HideAndDontSave;
            if (_gunWaterMat.HasProperty("_BaseColor")) _gunWaterMat.SetColor("_BaseColor", new Color(0.05f, 0.058f, 0.066f, 1f));
            if (_gunWaterMat.HasProperty("_Color")) _gunWaterMat.SetColor("_Color", new Color(0.03f, 0.036f, 0.042f, 1f));
            if (_gunWaterMat.HasProperty("_Smoothness")) _gunWaterMat.SetFloat("_Smoothness", 0.98f);
            if (_gunWaterMat.HasProperty("_Metallic")) _gunWaterMat.SetFloat("_Metallic", 0f);
            if (_gunWaterMat.HasProperty("_EmissiveColor")) _gunWaterMat.SetColor("_EmissiveColor", Color.black);

            // q138 pictures: the cut-out quad drew as a hard square in the player (the alpha-test variant of HDRP/Lit made at run time
            // is not in the build). A splash is now a flat mesh in its own shape (see MakeSplatMesh), drawn opaque.
            _gunSplatMat = new Material(lit);
            _gunSplatMat.hideFlags = HideFlags.HideAndDontSave;
            if (_gunSplatMat.HasProperty("_BaseColor")) _gunSplatMat.SetColor("_BaseColor", GunFreshBlood);
            if (_gunSplatMat.HasProperty("_Color")) _gunSplatMat.SetColor("_Color", GunFreshBlood);
            if (_gunSplatMat.HasProperty("_Smoothness")) _gunSplatMat.SetFloat("_Smoothness", 0.62f);
            if (_gunSplatMat.HasProperty("_Metallic")) _gunSplatMat.SetFloat("_Metallic", 0.02f);
            if (_gunSplatMat.HasProperty("_EmissiveColor")) _gunSplatMat.SetColor("_EmissiveColor", Color.black);

            _splatMeshes = new[] { MakeSplatMesh(109), MakeSplatMesh(211), MakeSplatMesh(307), MakeSplatMesh(419) };
            _soakMeshes = new[] { MakeSplatMesh(523, false), MakeSplatMesh(617, false), MakeSplatMesh(733, false) };
            _runMeshes = new[] { MakeRunMesh(811), MakeRunMesh(907), MakeRunMesh(1013) };
        }

        private Mesh[] _splatMeshes;
        private static readonly Color GunFreshBlood = new Color(0.11f, 0.003f, 0.004f, 1f), GunDryBlood = new Color(0.12f, 0.016f, 0.008f, 1f);

        private Mesh SplatMesh => _splatMeshes != null && _splatMeshes.Length > 0 ? _splatMeshes[Random.Range(0, _splatMeshes.Length)] : _quadMesh;
        private Mesh[] _soakMeshes, _runMeshes;
        private Mesh SoakMesh => _soakMeshes != null && _soakMeshes.Length > 0 ? _soakMeshes[Random.Range(0, _soakMeshes.Length)] : SplatMesh;

        // q141 pictures: in daylight the rain on the gun read as black dots. A drop of water is clear: it shows what it lies on, a
        // little darker, with the sky's highlight on top. Its colour is the mean colour of the surface under it (the material's
        // colour times its texture), darkened as wet.
        private readonly Dictionary<Material, Color> _meanOf = new Dictionary<Material, Color>();
        private static readonly Color WetFallback = new Color(0.06f, 0.066f, 0.072f, 1f);
        private MaterialPropertyBlock _wetBlock;

        /// <summary>The colour of a drop of water on a surface: its mean colour, darker by a share (q142: water on metal hardly
        /// darkens it, the bead shows by its highlight; cloth soaks and darkens more).</summary>
        private Color WetColourOf(Material m, float keep)
        {
            if (m == null) return WetFallback;
            if (!_meanOf.TryGetValue(m, out var c))
            {
                var map = ColourMapOf(m);
                Color tex = Color.white;
                if (map != null)
                {
                    float r = 0f, g = 0f, b = 0f;
                    foreach (var q in map) { r += q.r; g += q.g; b += q.b; }
                    tex = new Color(r / map.Length, g / map.Length, b / map.Length, 1f);
                }
                Color baseC = BaseColourOf(m);
                c = new Color(baseC.r * tex.r, baseC.g * tex.g, baseC.b * tex.b, 1f);
                _meanOf[m] = c;
            }
            return Wet(c, keep);
        }

        /// <summary>q144 pictures: one mean colour for a uniform's texture made grey spots on the green and khaki camo; on cloth the
        /// colour is read where the drop lands (the texture read back once at 32 x 32, at the point's texture coordinate).</summary>
        private Color WetColourAt(Material m, Vector2 uv, float keep)
        {
            var map = m != null ? ColourMapOf(m) : null;
            if (map == null) return WetColourOf(m, keep);
            string prop = m.HasProperty("_BaseColorMap") ? "_BaseColorMap" : "_MainTex";
            Vector2 sc = m.GetTextureScale(prop), of = m.GetTextureOffset(prop);
            float u = Mathf.Repeat(uv.x * sc.x + of.x, 1f), v = Mathf.Repeat(uv.y * sc.y + of.y, 1f);
            Color tex = map[Mathf.Min(MapRes - 1, (int)(v * MapRes)) * MapRes + Mathf.Min(MapRes - 1, (int)(u * MapRes))];
            Color baseC = BaseColourOf(m);
            return Wet(new Color(baseC.r * tex.r, baseC.g * tex.g, baseC.b * tex.b, 1f), keep);
        }

        private static Color Wet(Color c, float keep) => new Color(c.r * keep, c.g * keep * 1.02f, c.b * keep * 1.05f, 1f);

        private static Color BaseColourOf(Material m) =>
            m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.GetColor("_Color") : Color.gray;

        private const int MapRes = 32;
        private readonly Dictionary<Material, Color[]> _mapOf = new Dictionary<Material, Color[]>();

        private Color[] ColourMapOf(Material m)
        {
            if (_mapOf.TryGetValue(m, out var map)) return map;
            Texture t = m.HasProperty("_BaseColorMap") ? m.GetTexture("_BaseColorMap") : m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
            map = t is Texture2D ? ReadBack(t, MapRes) : null;
            _mapOf[m] = map;
            return map;
        }

        /// <summary>Checks: the surfaces drops of water have taken their colour from.</summary>
        private string MeanColours()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var kv in _meanOf)
                if (kv.Key != null && sb.Length < 300)
                    sb.Append(System.FormattableString.Invariant($" {kv.Key.name}=({kv.Value.r:0.00},{kv.Value.g:0.00},{kv.Value.b:0.00})"));
            return sb.ToString();
        }

        /// <summary>A texture's colours at res x res, read back once (the textures are not readable on the CPU); row 0 is the bottom,
        /// as texture coordinates run. Null when it cannot be read.</summary>
        private static Color[] ReadBack(Texture t, int res)
        {
            RenderTexture rt = null;
            Texture2D tmp = null;
            var prev = RenderTexture.active;
            try
            {
                rt = RenderTexture.GetTemporary(res, res, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(t, rt);
                RenderTexture.active = rt;
                tmp = new Texture2D(res, res, TextureFormat.RGBA32, false, false);
                tmp.ReadPixels(new Rect(0, 0, res, res), 0, 0, false);
                var px = tmp.GetPixels32();
                var map = new Color[px.Length];
                for (int i = 0; i < px.Length; i++) map[i] = new Color(px[i].r / 255f, px[i].g / 255f, px[i].b / 255f, 1f);
                return map;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[LR2] GunBloodFX: cannot read the colours of {t.name}: {e.Message}");
                return null;
            }
            finally
            {
                RenderTexture.active = prev;
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
                if (tmp != null) Destroy(tmp);
            }
        }

        private void SetWetColour(Renderer r, Color c)
        {
            if (r == null) return;
            _wetBlock ??= new MaterialPropertyBlock();
            _wetBlock.Clear();
            _wetBlock.SetColor(ClothColorId, c);
            r.SetPropertyBlock(_wetBlock);
        }

        /// <summary>A splash of blood or a wet patch as a flat shape: a lobed blob and a few specks round it, in the plane of the quad
        /// (about 1 across) and seen from its -z side as the quad is, with the back drawn too.</summary>
        private static Mesh MakeSplatMesh(int seed, bool specks = true)
        {
            var rng = new System.Random(seed);
            var v = new List<Vector3>(80);
            var t = new List<int>(400);
            var centres = new List<Vector3>(80);
            void Blob(Vector2 c, float r, int n, float rough)
            {
                int c0 = v.Count;
                v.Add(new Vector3(c.x, c.y, 0f));
                centres.Add(new Vector3(c.x, c.y, 0f));
                float p1 = (float)rng.NextDouble() * 6.2832f, p2 = (float)rng.NextDouble() * 6.2832f;
                int k1 = 3 + rng.Next(3), k2 = 6 + rng.Next(4);
                for (int i = 0; i < n; i++)
                {
                    float a = i * 6.2831853f / n;
                    float rr = r * (1f + rough * (0.55f * Mathf.Sin(k1 * a + p1) + 0.3f * Mathf.Sin(k2 * a + p2) + 0.25f * ((float)rng.NextDouble() - 0.5f)));
                    v.Add(new Vector3(c.x + Mathf.Cos(a) * rr, c.y + Mathf.Sin(a) * rr, 0f));
                    centres.Add(new Vector3(c.x, c.y, 0f));
                }
                for (int i = 0; i < n; i++)
                {
                    int a = c0 + 1 + i, b = c0 + 1 + (i + 1) % n;
                    t.Add(c0); t.Add(b); t.Add(a);      // clockwise from -z, the side the quad shows
                    t.Add(c0); t.Add(a); t.Add(b);      // and the back
                }
            }
            Blob(Vector2.zero, specks ? 0.28f : 0.34f, 30, specks ? 0.22f : 0.16f);      // a soak spreads round, a splash in lobes
            int speckCount = specks ? 7 + rng.Next(7) : 0;      // water soaking into cloth spreads, it does not spatter
            for (int s = 0; s < speckCount; s++)
            {
                float a = (float)rng.NextDouble() * 6.2831853f, d = 0.25f + (float)rng.NextDouble() * 0.65f;
                float big = (float)rng.NextDouble();
                Blob(new Vector2(Mathf.Cos(a) * d, Mathf.Sin(a) * d), 0.025f + big * big * 0.11f, 9, 0.2f);
            }
            return Domed("LR2_Splat" + seed, v, t, centres);
        }

        /// <summary>A drop that ran: a head, a thinning tail toward -y and a bead at its end.</summary>
        private static Mesh MakeRunMesh(int seed)
        {
            var rng = new System.Random(seed);
            var v = new List<Vector3>(200);
            var t = new List<int>(900);
            var centres = new List<Vector3>(200);
            float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            void Disc(float x, float y, float r)
            {
                int c0 = v.Count;
                float z = -0.0004f * c0 / 12f;
                var c = new Vector3(x, y, z);
                v.Add(c); centres.Add(c);
                for (int i = 0; i < 12; i++)
                {
                    float a = i * 6.2831853f / 12f, rr = r * R(0.85f, 1.15f);
                    v.Add(new Vector3(x + Mathf.Cos(a) * rr, y + Mathf.Sin(a) * rr, z)); centres.Add(c);
                }
                for (int i = 0; i < 12; i++)
                {
                    int a = c0 + 1 + i, b = c0 + 1 + (i + 1) % 12;
                    t.Add(c0); t.Add(b); t.Add(a);
                    t.Add(c0); t.Add(a); t.Add(b);
                }
            }
            Disc(0f, 0.12f, R(0.24f, 0.3f));
            Disc(R(-0.2f, 0.2f), 0.18f, R(0.12f, 0.2f));
            Disc(R(-0.3f, 0.3f), R(0.05f, 0.35f), R(0.04f, 0.07f));
            float x0 = 0f, drift = R(-0.02f, 0.02f);
            for (int i = 0; i < 6; i++)
            {
                x0 += drift + R(-0.012f, 0.012f);
                Disc(x0, -0.06f - i * 0.055f, Mathf.Lerp(0.15f, 0.085f, i / 5f));
            }
            Disc(x0, -0.38f, R(0.09f, 0.12f));
            return Domed("LR2_Run" + seed, v, t, centres);
        }

        /// <summary>The flat shape lit as a wet drop: normals lean outward toward its rim, so it catches the light in one place.</summary>
        private static Mesh Domed(string name, List<Vector3> v, List<int> t, List<Vector3> centres)
        {
            var nrm = new Vector3[v.Count];
            var uv = new Vector2[v.Count];
            for (int i = 0; i < v.Count; i++)
            {
                Vector3 out_ = v[i] - centres[i];
                out_.z = 0f;
                nrm[i] = out_.sqrMagnitude < 1e-8f ? Vector3.back : (out_.normalized * 0.8f + Vector3.back * 0.6f).normalized;
                uv[i] = new Vector2(v[i].x + 0.5f, v[i].y + 0.5f);
            }
            var m = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.SetVertices(v);
            m.SetNormals(nrm);
            m.SetUVs(0, uv);
            m.SetTriangles(t, 0);
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }

        private static float SmoothStep01(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(0.0001f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static Texture2D CreateDropletTexture(int size, int seed)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.wrapMode = TextureWrapMode.Clamp;

            var rng = new System.Random(seed);
            int lobeCount = 9;
            var lobes = new Vector3[lobeCount];
            for (int i = 0; i < lobeCount; i++)
            {
                float a = (float)i / lobeCount * Mathf.PI * 2f + (float)rng.NextDouble() * 0.55f;
                float d = (0.14f + (float)rng.NextDouble() * 0.28f);
                lobes[i] = new Vector3(Mathf.Cos(a) * d, Mathf.Sin(a) * d, 0.10f + (float)rng.NextDouble() * 0.16f);
            }

            var pixels = new Color32[size * size];
            for (int py = 0; py < size; py++)
            {
                float v = (py + 0.5f) / size * 2f - 1f;
                for (int px = 0; px < size; px++)
                {
                    float u = (px + 0.5f) / size * 2f - 1f;

                    float field = Mathf.Clamp01(1f - Mathf.Sqrt(u * u + v * v) / 0.44f);
                    for (int i = 0; i < lobeCount; i++)
                    {
                        float dx = u - lobes[i].x;
                        float dy = v - lobes[i].y;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        field = Mathf.Max(field, Mathf.Clamp01(1f - r / lobes[i].z));
                    }

                    float alpha = SmoothStep01(0.16f, 0.36f, field);
                    float rim = Mathf.Clamp01(1f - Mathf.Abs(field - 0.28f) * 4f) * alpha;
                    float specDx = u + 0.13f;
                    float specDy = v - 0.14f;
                    float spec = Mathf.Clamp01(1f - Mathf.Sqrt(specDx * specDx + specDy * specDy) / 0.16f);
                    spec = Mathf.Pow(spec, 3f) * alpha;

                    float rCol = Mathf.Clamp01(0.62f + spec * 0.25f + rim * 0.14f);
                    float gCol = Mathf.Clamp01(0.025f + spec * 0.35f);
                    float bCol = Mathf.Clamp01(0.03f + spec * 0.35f);

                    pixels[py * size + px] = new Color(rCol, gCol, bCol, alpha);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            return tex;
        }
    }
}
