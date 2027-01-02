using LR2.Audio;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.Weapons.Special
{
    /// <summary>
    /// B429: per-weapon state machine attached to special <see cref="LR2Firearm"/> instances:
    /// Laser heat/overheat + revealing cyan glow; Gatling spin-up + rotating barrels + motor loop + heavy speed;
    /// Rail 0.65 s hold-to-charge + recycle lockout; Drum GL rotating cylinder + 40 mm launch; Arc cone-snap + chain.
    /// Zero per-frame allocation.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(600)]        // after the drawn body (550): steam and sparks of a reload leave the gun where it is seen
    public sealed class LR2SpecialWeaponController : MonoBehaviour
    {
        private static readonly int EmissiveColorId = Shader.PropertyToID("_EmissiveColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private LR2Firearm _gun;
        private SpecialWeaponKind _kind;
        private bool _isPickup;
        private Transform _movingPart;
        private Renderer _emissiveRenderer;
        private MaterialPropertyBlock _mpb;
        private Light _glowLight;
        private AudioSource _loopSource;

        // Laser Rifle heat state
        private float _laserHeat;
        private float _laserLastShotAt = -10f;
        private bool _laserOverheated;
        private float _laserOverheatUntil;

        // Gatling spin-up state
        private float _spin; // 0..1
        private float _barrelAngle;
        private bool _altHeld;
        private bool _wasSpinning;

        // Rail Rifle charge state
        private float _railCharge; // 0..1
        private bool _railCharging;
        private bool _railFirePending;
        private float _railLockUntil;

        // a copy of another PC's gun has no trigger of its own: it shows the charge the host tells of, and turns while his rounds come
        private float _shownChargeUntil, _shotSpinUntil;

        // the motor and the whine are the only looping sounds: the mixer's volume and the walls are applied here
        private AudioLowPassFilter _loopFilter;
        private float _loopLevel, _loopDepth = 1f, _nextDepthAt;

        // Drum GL cylinder indexing
        private float _drumAngle;
        private float _drumTargetAngle;

        // the written reload: pieces drawn only then, the barrels' hand crank, and how much light the gun has without its cell
        private Renderer[] _spares;
        private bool _sparesShown;
        private Transform _crank, _cell;
        private float _shareWas = -1f, _power = 1f;

        private static readonly RaycastHit[] s_losHits = new RaycastHit[4];

        public SpecialWeaponKind Kind => _kind;
        public bool IsLimitedPickup => _isPickup;
        public bool SupportsAds => _kind != SpecialWeaponKind.Gatling;
        public bool AllowsSprint => _kind != SpecialWeaponKind.Gatling;
        public float MoveSpeedMultiplier
        {
            get
            {
                var def = _gun != null ? _gun.Definition : null;
                return def != null && def.moveSpeedMultiplier > 0.1f ? def.moveSpeedMultiplier : 1f;
            }
        }

        public float Spin01 => _spin;
        public float LaserHeat01 => _laserHeat;
        public bool LaserOverheated => _laserOverheated;
        public float RailCharge01 => _railCharge;

        public bool CanFireSpecial
        {
            get
            {
                switch (_kind)
                {
                    case SpecialWeaponKind.LaserRifle: return !_laserOverheated;
                    case SpecialWeaponKind.Gatling: return _spin >= 0.96f;
                    case SpecialWeaponKind.RailRifle:
                        if (Time.time < _railLockUntil) return false;
                        if (_railFirePending) return true;
                        return false;
                    default: return true;
                }
            }
        }

        /// <summary>The arc gun and the drum launcher shoot no bullet.</summary>
        public bool FiresOwnShot => _kind == SpecialWeaponKind.ArcGun || _kind == SpecialWeaponKind.GrenadeLauncher;

        public bool HudMeterVisible => _kind == SpecialWeaponKind.LaserRifle
                                    || _kind == SpecialWeaponKind.Gatling
                                    || _kind == SpecialWeaponKind.RailRifle;

        public float HudMeterValue01
        {
            get
            {
                if (_kind == SpecialWeaponKind.LaserRifle) return _laserHeat;
                if (_kind == SpecialWeaponKind.Gatling) return _spin;
                if (_kind == SpecialWeaponKind.RailRifle) return _railCharge;
                return 0f;
            }
        }

        public bool HudMeterDanger
        {
            get
            {
                if (_kind == SpecialWeaponKind.LaserRifle) return _laserOverheated || _laserHeat >= 0.78f;
                if (_kind == SpecialWeaponKind.Gatling) return _gun != null && _gun.BarrelHeat >= 0.75f;
                if (_kind == SpecialWeaponKind.RailRifle) return _railCharge >= 0.92f;
                return false;
            }
        }

        public string HudMeterLabel
        {
            get
            {
                if (_kind == SpecialWeaponKind.LaserRifle) return _laserOverheated ? "OVERHEAT" : "HEAT";
                if (_kind == SpecialWeaponKind.Gatling) return _spin >= 0.96f ? "SPIN READY" : "SPIN UP";
                if (_kind == SpecialWeaponKind.RailRifle) return Time.time < _railLockUntil ? "CYCLING" : "CHARGE";
                return "";
            }
        }

        public string HudModeTag
        {
            get
            {
                switch (_kind)
                {
                    case SpecialWeaponKind.LaserRifle: return "HEAT";
                    case SpecialWeaponKind.Gatling: return "SPIN";
                    case SpecialWeaponKind.RailRifle: return "CHARGE";
                    case SpecialWeaponKind.GrenadeLauncher: return "DRUM";
                    case SpecialWeaponKind.ArcGun: return "ARC";
                    default: return "";
                }
            }
        }

        public void Initialize(LR2Firearm gun, SpecialWeaponKind kind, bool isPickup, Transform movingPart, Renderer emissiveRenderer)
        {
            _gun = gun;
            _kind = kind;
            _isPickup = isPickup;
            _movingPart = movingPart;
            _emissiveRenderer = emissiveRenderer;
            _mpb = new MaterialPropertyBlock();

            if (_kind == SpecialWeaponKind.LaserRifle || _kind == SpecialWeaponKind.ArcGun)
            {
                var lgo = new GameObject("SpecialGlowLight");
                lgo.transform.SetParent(transform, false);
                lgo.transform.localPosition = new Vector3(0f, 0.04f, 0.30f);
                _glowLight = lgo.AddComponent<Light>();
                _glowLight.type = LightType.Point;
                _glowLight.shadows = LightShadows.None;
                _glowLight.lightUnit = LightUnit.Lumen;
                _glowLight.range = _kind == SpecialWeaponKind.LaserRifle ? 3.5f : 2.5f;
                _glowLight.color = new Color(0.22f, 0.88f, 1.0f);
                _glowLight.intensity = _kind == SpecialWeaponKind.LaserRifle ? 110f : 45f;
                lgo.AddComponent<HDAdditionalLightData>();
            }

            if (_kind == SpecialWeaponKind.Gatling || _kind == SpecialWeaponKind.RailRifle)
            {
                _loopSource = gameObject.AddComponent<AudioSource>();
                _loopSource.playOnAwake = false;
                _loopSource.minDistance = 3f;
                _loopSource.maxDistance = 38f;
                _loopSource.dopplerLevel = 0f;
                LR2Audio.UseDistanceCurve(_loopSource);
                _loopFilter = gameObject.AddComponent<AudioLowPassFilter>();
                if (_kind == SpecialWeaponKind.Gatling)
                {
                    _loopSource.clip = LR2SpecialAudio.GetGatlingSpinClip();
                    _loopSource.loop = true;
                    _loopLevel = 0f;
                }
                else
                {
                    _loopSource.clip = LR2SpecialAudio.GetRailChargeClip();
                    _loopSource.loop = false;
                    _loopLevel = 0.85f;
                }
                _loopSource.volume = 0f;
            }
        }

        public void AdoptReloadParts(Renderer[] spares, Transform crank, Transform cell)
        {
            _spares = spares;
            _crank = crank;
            _cell = cell;
        }

        public void SetAltHeld(bool held) => _altHeld = held;

        public void OnEquipReset()
        {
            _altHeld = false;
            _railCharging = false;
            _railFirePending = false;
            _railCharge = 0f;
            if (_glowLight != null) _glowLight.enabled = true;
        }

        /// <summary>A new life: cold, still and empty of charge (a dead man's gun is not ticked, so nothing wound down by itself).</summary>
        public void ResetForNewLife()
        {
            OnUnequipReset();
            _barrelAngle = 0f;
            _laserHeat = 0f;
            _laserOverheated = false;
            _railLockUntil = _laserOverheatUntil = 0f;
        }

        public void OnUnequipReset()
        {
            _altHeld = false;
            _spin = 0f;
            _wasSpinning = false;
            _railCharging = false;
            _railFirePending = false;
            _railCharge = 0f;
            _shownChargeUntil = _shotSpinUntil = 0f;
            if (_loopSource != null && _loopSource.isPlaying) _loopSource.Stop();
            if (_glowLight != null) _glowLight.enabled = false;
        }

        private void OnDisable()
        {
            if (_loopSource != null && _loopSource.isPlaying) _loopSource.Stop();
        }

        /// <summary>A copy of another PC's rail rifle: the host says its charge has started.</summary>
        public void ShowCharge()
        {
            _shownChargeUntil = Time.time + 0.85f;
            if (_loopSource != null) { MixLoop(); _loopSource.time = 0f; _loopSource.Play(); }
        }

        public bool RailCycling => Time.time < _railLockUntil;

        /// <summary>Volume, distance and walls of the loop, as <see cref="LR2Audio"/> gives them to a one-off sound.</summary>
        private void MixLoop()
        {
            var owner = _gun != null ? _gun.Owner : null;
            bool own = owner != null && owner.IsViewedFirstPerson;
            _loopSource.spatialBlend = own ? 0.15f : 1f;
            if (Time.time >= _nextDepthAt)
            {
                _nextDepthAt = Time.time + 0.15f;
                float cutoff = 22000f;
                _loopDepth = 1f;
                if (!own) LR2Audio.Depth(transform.position, ref _loopDepth, ref cutoff);
                _loopFilter.enabled = cutoff < 21500f;
                _loopFilter.cutoffFrequency = cutoff;
            }
            _loopSource.volume = _loopLevel * _loopDepth * LR2Audio.CategoryVolume(AudioCategory.Weapons);
        }

        // a dead soldier's gun is no longer ticked
        private void LateUpdate()
        {
            ShowReload();
            if (_loopSource == null || !_loopSource.isPlaying) return;
            var owner = _gun != null ? _gun.Owner : null;
            if (owner == null || owner.IsDead) _loopSource.Stop();
            else MixLoop();
        }

        /// <summary>What a written reload shows besides hands and parts: the glow dies without the cell and comes back with the new one,
        /// steam where the hot cell leaves its well, sparks at the prongs. Looks only.</summary>
        private void ShowReload()
        {
            Vector3 cues = default;
            float share = _gun != null ? _gun.ReloadShare(out cues) : -1f, was = _shareWas;
            _shareWas = share;
            bool runs = share > 0f;
            if (_spares != null && runs != _sparesShown)
            {
                _sparesShown = runs;
                foreach (var r in _spares) if (r != null) r.enabled = runs;
            }
            if (_crank != null && _movingPart != null) _movingPart.localRotation = Quaternion.Euler(0f, 0f, _barrelAngle) * _crank.localRotation;
            if (share < 0f) { _power = Mathf.MoveTowards(_power, 1f, Time.deltaTime * 5f); return; }

            bool empty = cues.z < 1f;
            float after = share - cues.y;
            _power = share < cues.x ? Mathf.Lerp(1f, 0.10f, share / Mathf.Max(0.01f, cues.x))
                : after < 0f ? 0.04f
                : empty && share < cues.z ? 0.22f + 0.16f * Mathf.Sin(after * 90f) * Mathf.Exp(-after * 14f)
                : 1f + 1.3f * Mathf.Exp(-(empty ? share - cues.z : after) * 22f);

            if (was < 0f || _cell == null) return;
            bool Now(float at) => was < at && share >= at;
            Transform t = transform;
            if (_kind == SpecialWeaponKind.Gatling || _kind == SpecialWeaponKind.GrenadeLauncher) return;
            Vector3 well = t.TransformPoint(_kind == SpecialWeaponKind.LaserRifle ? new Vector3(-0.012f, -0.036f, 0.072f)
                : _kind == SpecialWeaponKind.ArcGun ? new Vector3(-0.012f, -0.030f, 0.024f) : new Vector3(-0.010f, -0.024f, 0.012f));
            if (Now(cues.x))
            {
                float much = _kind == SpecialWeaponKind.ArcGun ? 0.5f : empty ? 1.25f : 0.8f;
                LR2CellSteam.Jet(well, t.rotation * new Vector3(-1f, -0.25f, 0.5f), much);
                LR2CellSteam.Jet(well, t.rotation * new Vector3(0.9f, -0.5f, 0.35f), much * 0.7f);
                if (_kind == SpecialWeaponKind.ArcGun) LR2SpecialFx.SpawnSpark(well, t.TransformPoint(new Vector3(-0.010f, -0.085f, 0.030f)));
            }
            if (_kind != SpecialWeaponKind.ArcGun) return;
            // the charge is back: it jumps between the prongs
            float back = empty ? cues.z : cues.y;
            if (Now(back) || Now(back + 0.035f))
                LR2SpecialFx.SpawnSpark(t.TransformPoint(new Vector3(0f, 0.038f, 0.420f)), t.TransformPoint(new Vector3(share > back + 0.02f ? 0.017f : -0.017f, 0.004f, 0.420f)));
        }

        public void TickSpecial(float dt, bool triggerHeld, bool canShoot)
        {
            switch (_kind)
            {
                case SpecialWeaponKind.LaserRifle: TickLaser(dt); break;
                case SpecialWeaponKind.Gatling: TickGatling(dt, triggerHeld, canShoot); break;
                case SpecialWeaponKind.RailRifle: TickRail(dt, triggerHeld, canShoot); break;
                case SpecialWeaponKind.GrenadeLauncher: TickDrum(dt); break;
                case SpecialWeaponKind.ArcGun: TickArcGlow(); break;
            }
        }

        private void TickLaser(float dt)
        {
            if (_laserOverheated && Time.time >= _laserOverheatUntil)
            {
                _laserOverheated = false;
                _laserHeat = 0.15f;
            }
            if (Time.time - _laserLastShotAt > 0.35f && _laserHeat > 0f)
                _laserHeat = Mathf.MoveTowards(_laserHeat, 0f, dt * (_laserOverheated ? 0.45f : 0.34f));

            float pulse = 0.88f + 0.12f * Mathf.Sin(Time.time * 7.5f);
            float intensity = Mathf.Lerp(4.2f, 12.5f, _laserHeat) * pulse;
            if (_laserOverheated) intensity = 14f * (0.5f + 0.5f * Mathf.Sin(Time.time * 22f));
            SetEmissive(new Color(0.16f, 0.85f, 1.0f), intensity * _power);
            if (_glowLight != null)
            {
                bool local = _gun != null && _gun.Owner != null && _gun.Owner.IsLocalPlayer;
                _glowLight.enabled = true;
                // on another soldier only a trace of it: a gun must not light its own man teal (it read as a team colour).
                // The glow strips say the rest; the light itself shows an overheated gun.
                _glowLight.intensity = (local ? Mathf.Lerp(45f, 140f, _laserHeat) : _laserOverheated ? 60f : 22f) * pulse * _power;
                _glowLight.range = local ? 1.6f : 0.6f;
                _glowLight.color = _laserOverheated ? new Color(1.0f, 0.40f, 0.18f) : new Color(0.22f, 0.88f, 1.0f);
            }
        }

        private void TickGatling(float dt, bool triggerHeld, bool canShoot)
        {
            bool spinWanted = Time.time < _shotSpinUntil || (triggerHeld || _altHeld) && canShoot && _gun != null && _gun.AmmoInMagazine > 0;
            float rate = spinWanted ? (1f / 0.55f) : (1f / 0.95f);
            _spin = Mathf.MoveTowards(_spin, spinWanted ? 1f : 0f, rate * dt);

            bool spinningNow = _spin > 0.05f;
            if (spinningNow != _wasSpinning)
            {
                _wasSpinning = spinningNow;
                if (spinningNow)
                    LR2Audio.PlayClip(LR2SpecialAudio.GetGatlingSearClip(), transform.position, 0.65f, 1f, 3f, 20f, 0.6f, AudioCategory.Weapons, 60);
            }

            if (_movingPart != null && _spin > 0.001f)
            {
                _barrelAngle = Mathf.Repeat(_barrelAngle + _spin * 18f * 360f * dt, 360f);
                _movingPart.localRotation = Quaternion.Euler(0f, 0f, _barrelAngle);
            }

            if (_loopSource != null)
            {
                if (_spin > 0.02f)
                {
                    if (!_loopSource.isPlaying) _loopSource.Play();
                    _loopSource.pitch = Mathf.Lerp(0.45f, 1.55f, _spin);
                    _loopLevel = Mathf.Lerp(0f, 0.52f, _spin);
                    MixLoop();
                }
                else if (_loopSource.isPlaying)
                {
                    _loopSource.Stop();
                }
            }

            float heat = _gun != null ? _gun.BarrelHeat : 0f;
            SetEmissive(new Color(1.0f, 0.38f, 0.06f), heat > 0.25f ? Mathf.Lerp(0f, 9.5f, (heat - 0.25f) / 0.75f) : 0f);
        }

        private void TickRail(float dt, bool triggerHeld, bool canShoot)
        {
            if (Time.time < _shownChargeUntil)
            {
                _railCharge = Mathf.MoveTowards(_railCharge, 1f, dt / 0.65f);
                SetEmissive(new Color(1.0f, 0.58f, 0.12f), Mathf.Lerp(1.6f, 16f, _railCharge));
                return;
            }
            if (Time.time < _railLockUntil || !canShoot || _gun == null || _gun.AmmoInMagazine <= 0)
            {
                if (_railCharging)
                {
                    _railCharging = false;
                    if (_loopSource != null && _loopSource.isPlaying) _loopSource.Stop();
                }
                _railCharge = Mathf.MoveTowards(_railCharge, 0f, dt * 3f);
                SetEmissive(new Color(1.0f, 0.52f, 0.12f), _shareWas >= 0f ? _power > 1.01f ? 1.5f + 8f * (_power - 1f) : 1.5f * _power : 1.5f);
                return;
            }

            if (triggerHeld)
            {
                if (!_railCharging)
                {
                    _railCharging = true;
                    if (_loopSource != null) { MixLoop(); _loopSource.time = 0f; _loopSource.Play(); }
                }
                _railCharge = Mathf.MoveTowards(_railCharge, 1f, dt / 0.65f);
                if (_railCharge >= 1f) _railFirePending = true;
            }
            else if (_railCharging)
            {
                if (_railCharge >= 0.95f) _railFirePending = true;
                else
                {
                    _railCharge = Mathf.MoveTowards(_railCharge, 0f, dt * 2.5f);
                    if (_loopSource != null && _loopSource.isPlaying) _loopSource.Stop();
                }
                _railCharging = false;
            }
            else
            {
                _railCharge = Mathf.MoveTowards(_railCharge, 0f, dt * 2.5f);
            }

            SetEmissive(new Color(1.0f, 0.58f, 0.12f), Mathf.Lerp(1.6f, 16f, _railCharge));
        }

        private void TickDrum(float dt)
        {
            if (_movingPart == null) return;
            _drumAngle = Mathf.MoveTowardsAngle(_drumAngle, _drumTargetAngle, 280f * dt);
            // six like chambers: at rest every sixth of a turn looks the same, and a reload always finds the same one on top
            if (_gun != null && _gun.IsReloading || Mathf.Abs(Mathf.DeltaAngle(_drumAngle, _drumTargetAngle)) < 0.01f) _drumAngle = _drumTargetAngle = 0f;
            _movingPart.localRotation = Quaternion.Euler(0f, 0f, _drumAngle);
        }

        private void TickArcGlow()
        {
            float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 11f);
            SetEmissive(new Color(0.22f, 0.78f, 1.0f), 4.0f * pulse * _power);
            if (_glowLight != null)
            {
                bool local = _gun != null && _gun.Owner != null && _gun.Owner.IsLocalPlayer;
                _glowLight.intensity = (local ? 30f : 14f) * _power;
                _glowLight.range = local ? 1.2f : 0.6f;
            }
        }

        private void SetEmissive(Color baseCol, float intensity)
        {
            if (_emissiveRenderer == null || _mpb == null) return;
            Color e = baseCol * intensity;
            _mpb.SetColor(EmissiveColorId, e);
            _mpb.SetColor(EmissionColorId, e);
            _emissiveRenderer.SetPropertyBlock(_mpb);
        }

        /// <summary>
        /// Custom shot execution for weapons that do not use standard bullet hitscan (Drum GL projectile &amp; Arc Gun cone-snap).
        /// Returns true if handled completely here.
        /// </summary>
        public bool ExecuteCustomShot(Vector3 origin, Vector3 dir, out Vector3 endPoint)
        {
            endPoint = origin + dir * 25f;
            if (_gun == null || _gun.Owner == null) return false;
            var shooter = _gun.Owner.Combatant;
            var def = _gun.Definition;

            if (_kind == SpecialWeaponKind.GrenadeLauncher)
            {
                Vector3 spawnPos = _gun.Muzzle.position + dir * 0.15f;
                bool cosmetic = Health.NetClient;     // only the host's shell hurts
                LR2LaunchedGrenade.Fire(shooter, spawnPos, dir, cosmetic);
                endPoint = spawnPos + dir * 20f;
                _drumTargetAngle = Mathf.Repeat(_drumTargetAngle + 60f, 360f);
                LR2Audio.PlayClip(LR2SpecialAudio.GetDrumIndexClip(), transform.position, 0.65f, 1f, 3f, 16f, 0.5f, AudioCategory.Weapons, 58, 0.12f);
                return true;
            }

            if (_kind == SpecialWeaponKind.ArcGun)
            {
                float maxDist = def != null ? def.maxRange : 14f;
                Combatant primary = FindArcTarget(shooter, origin, dir, maxDist, 6.5f);
                if (primary != null)
                {
                    Vector3 pPos = primary.ChestPosition;
                    float dist = Vector3.Distance(origin, pPos);
                    endPoint = pPos;
                    var hp = primary.GetComponent<Health>();
                    if (hp != null && hp.IsAlive)
                    {
                        var info = new DamageInfo
                        {
                            amount = def != null ? def.DamageAtDistance(dist) : 52f,
                            type = DamageType.Bullet,
                            zone = HitZone.UpperTorso,
                            attacker = shooter,
                            source = gameObject,
                            weaponName = def != null ? def.shortName : "SPARK-9",
                            point = pPos,
                            normal = (origin - pPos).normalized,
                            direction = dir,
                            distance = dist,
                            force = 25f,
                        };
                        hp.ApplyDamage(ref info);
                    }
                    LR2SpecialFx.SpawnArcBolt(_gun.Muzzle.position, pPos, false);

                    // Chain 55% shock damage to 1 nearby hostile within 4.5 m of primary target
                    Combatant chain = FindChainTarget(shooter, primary, pPos, 4.5f);
                    if (chain != null)
                    {
                        Vector3 cPos = chain.ChestPosition;
                        var chp = chain.GetComponent<Health>();
                        if (chp != null && chp.IsAlive)
                        {
                            var cInfo = new DamageInfo
                            {
                                amount = (def != null ? def.DamageAtDistance(dist) : 52f) * 0.55f,
                                type = DamageType.Bullet,
                                zone = HitZone.UpperTorso,
                                attacker = shooter,
                                source = gameObject,
                                weaponName = def != null ? def.shortName : "SPARK-9",
                                point = cPos,
                                normal = (pPos - cPos).normalized,
                                direction = (cPos - pPos).normalized,
                                distance = dist,
                                force = 15f,
                            };
                            chp.ApplyDamage(ref cInfo);
                        }
                        LR2SpecialFx.SpawnArcBolt(pPos, cPos, true);
                    }
                }
                else
                {
                    if (Physics.Raycast(origin, dir, out var hit, maxDist, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                        endPoint = hit.point;
                    else
                        endPoint = origin + dir * maxDist;
                    LR2SpecialFx.SpawnArcBolt(_gun.Muzzle.position, endPoint, false);
                }
                return true;
            }

            return false;
        }

        /// <summary>Called after a shot fires (live or NetShot) to advance heat/lockout and draw beam FX.</summary>
        public void NotifyShot(Vector3 origin, Vector3 endPoint, bool isFriendly)
        {
            // the host's rounds only leave a gatling that is at speed, so a copy is at speed with the first one it is shown
            if (_kind == SpecialWeaponKind.Gatling && _gun != null && _gun.NetMode == LR2Firearm.NetGunMode.Puppet)
            {
                _shotSpinUntil = Time.time + 0.3f;
                _spin = 1f;
            }
            switch (_kind)
            {
                case SpecialWeaponKind.LaserRifle:
                    _laserLastShotAt = Time.time;
                    _laserHeat = Mathf.Clamp01(_laserHeat + 0.085f);
                    if (_laserHeat >= 0.999f)
                    {
                        _laserOverheated = true;
                        _laserOverheatUntil = Time.time + 2.1f;
                        LR2Audio.PlayClip(LR2SpecialAudio.GetLaserVentClip(), transform.position, 0.9f, 1f, 3f, 22f, 0.5f, AudioCategory.Weapons, 42);
                    }
                    LR2SpecialFx.SpawnLaserBeam(_gun != null ? _gun.Muzzle.position : origin, endPoint, isFriendly);
                    break;

                case SpecialWeaponKind.RailRifle:
                    _railFirePending = false;
                    _railCharging = false;
                    _railCharge = 0f;
                    _railLockUntil = Time.time + 1.35f;
                    _shownChargeUntil = 0f;
                    if (_loopSource != null && _loopSource.isPlaying) _loopSource.Stop();
                    LR2SpecialFx.SpawnRailBeam(_gun != null ? _gun.Muzzle.position : origin, endPoint);
                    break;

                case SpecialWeaponKind.GrenadeLauncher:
                    _drumTargetAngle = Mathf.Repeat(_drumTargetAngle + 60f, 360f);
                    break;

                case SpecialWeaponKind.ArcGun:
                    LR2SpecialFx.SpawnArcBolt(_gun != null ? _gun.Muzzle.position : origin, endPoint, false);
                    break;
            }
        }

        private static Combatant FindArcTarget(Combatant shooter, Vector3 origin, Vector3 dir, float maxRange, float coneDeg)
        {
            Combatant best = null;
            float bestAngle = coneDeg;
            var all = Combatant.All;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (c == null || c == shooter || !c.IsAlive) continue;
                if (shooter != null && !TeamUtil.AreHostile(shooter, c)) continue;
                Vector3 to = c.ChestPosition - origin;
                float d = to.magnitude;
                if (d > maxRange || d < 0.2f) continue;
                float ang = Vector3.Angle(dir, to / d);
                if (ang > bestAngle) continue;
                if (Physics.RaycastNonAlloc(origin, to / d, s_losHits, d - 0.1f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) > 0)
                    continue;
                bestAngle = ang;
                best = c;
            }
            return best;
        }

        private static Combatant FindChainTarget(Combatant shooter, Combatant skip, Vector3 fromPos, float radius)
        {
            Combatant best = null;
            float bestDistSq = radius * radius;
            var all = Combatant.All;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (c == null || c == shooter || c == skip || !c.IsAlive) continue;
                if (shooter != null && !TeamUtil.AreHostile(shooter, c)) continue;
                Vector3 diff = c.ChestPosition - fromPos;
                float dSq = diff.sqrMagnitude;
                if (dSq > bestDistSq) continue;
                float d = Mathf.Sqrt(dSq);
                if (d > 0.2f && Physics.RaycastNonAlloc(fromPos, diff / d, s_losHits, d - 0.1f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) > 0)
                    continue;
                bestDistSq = dSq;
                best = c;
            }
            return best;
        }
    }
}
