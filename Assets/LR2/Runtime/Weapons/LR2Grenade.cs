using System.Collections.Generic;
using LR2.Audio;
using LR2.Characters;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.Weapons
{
    /// <summary>
    /// B136 + B140 frag grenade, thrown by <see cref="SoldierController"/> at the synced release frame of Kinemation's
    /// throw animation. Bounces, cooks for <see cref="fuse"/> seconds, then detonates with a large multi-layer fireball,
    /// rising smoke plume, radial shockwave ring, sparks, HDRP flash, heavy shockwave rumble + crack boom, and camera shake.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class LR2Grenade : MonoBehaviour
    {
        [SerializeField] private float fuse = 2.8f;
        [Tooltip("Full damage inside this radius (m).")]
        [SerializeField] private float lethalRadius = 4.2f;
        [Tooltip("No damage beyond this radius (m).")]
        [SerializeField] private float maxRadius = 10.5f;
        [SerializeField] private float maxDamage = 190f;
        [SerializeField] private float force = 140f;
        [SerializeField] private float audibleRadius = 140f;
        [Tooltip("Extra warning buffer beyond maxRadius where proximity warning beeps trigger (m).")]
        [SerializeField] private float beepWarningPadding = 3.5f;

        public const float AftermathFireDuration = 4.2f;

        private static bool? s_grenadeAudio;
        private static bool GrenadeAudioEnabled => s_grenadeAudio ??= !LR2RunFlags.HasFlag("-lr2NoGrenadeAudio");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetQolStatics()
        {
            s_grenadeAudio = null;
        }

        /// <summary>Live unexploded frag grenades currently in the world (used by HUD grenade threat indicators).</summary>
        public static readonly List<LR2Grenade> Active = new List<LR2Grenade>();

        public float MaxBlastRadius => maxRadius;
        public float LethalRadius => lethalRadius;
        public float FuseRemaining => Mathf.Max(0f, _explodeAt - Time.time);
        public float FuseFraction => fuse > 0.01f ? Mathf.Clamp01(FuseRemaining / fuse) : 0f;
        public bool IsExploded => _exploded;
        public Combatant Thrower => _thrower;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Active.Clear();
            NetExploding = null;
            _megaBoomClip = null;
            _blastCrackClip = null;
            _debrisTier1Fine = null;
            _debrisTier2Medium = null;
            _debrisTier3Heavy = null;
            _warningBeepClip = null;
            _warningBeepFinalClip = null;
            if (_shockwaveMat != null) Destroy(_shockwaveMat);
            _shockwaveMat = null;
        }

        private void OnEnable()
        {
            if (!Active.Contains(this)) Active.Add(this);
        }

        private void OnDisable() => Active.Remove(this);

        private void OnDestroy() => Active.Remove(this);

        // ---- network matches (NetGame.Grenades.cs)
        /// <summary>The number the server gave it; 0 in single player.</summary>
        internal byte NetNumber;
        /// <summary>The server of a match: it is about to go off.</summary>
        internal static System.Action<LR2Grenade> NetExploding;
        internal Vector3 NetPosition => _rb != null ? _rb.position : transform.position;
        internal Vector3 NetVelocity => _rb != null ? _rb.linearVelocity : Vector3.zero;
        /// <summary>A client's grenade goes off by the server's word; by its own clock only this long after its time, when no word comes.</summary>
        private const float NetWaits = 1.5f;

        /// <summary>A client: the server's grenade is here and flies like this. A small gap closes within the next few words, a wide one at once.</summary>
        internal void NetLead(Vector3 at, Vector3 velocity)
        {
            if (_exploded || _rb == null) return;
            Vector3 off = at - _rb.position;
            if (off.sqrMagnitude > 1f) { _rb.position = at; off = Vector3.zero; }
            _rb.linearVelocity = velocity + off * 8f;
        }

        internal void NetExplode(Vector3 at)
        {
            if (_exploded) return;
            transform.position = at;
            Explode();
        }

        private Combatant _thrower;
        private LR2GrenadeTrack _track;
        private float _explodeAt;
        private bool _exploded;
        private float _lastBounceSound = -1f;
        private float _thrownAt;
        private float _nextBeepAt;
        private bool _wasInBeepRange;
        private static readonly Collider[] Overlap = new Collider[128];
        private static readonly HashSet<LR2.World.LR2DumpsterPart> s_parts = new HashSet<LR2.World.LR2DumpsterPart>();

        /// <summary>The parts of a modular dumpster are no DestructibleProp. The dumpster does not shield its own parts; a wall between leaves a quarter.</summary>
        private void FindDumpsterParts(Vector3 pos, int n)
        {
            s_parts.Clear();
            s_partBlows.Clear();
            for (int i = 0; i < n; i++)
            {
                var part = Overlap[i] != null ? Overlap[i].GetComponentInParent<LR2.World.LR2DumpsterPart>() : null;
                if (part == null || !part.CanBeDamaged || !s_parts.Add(part)) continue;
                Bounds box = Overlap[i].bounds;
                Vector3 target = box.ClosestPoint(pos), dir = box.center - pos;
                float dist = Vector3.Distance(pos, target);
                float k = dist <= lethalRadius ? 1f : Mathf.Clamp01(1f - (dist - lethalRadius) / Mathf.Max(0.1f, maxRadius - lethalRadius));
                if (k <= 0f) continue;
                if (Physics.Linecast(pos, box.center, out var wall, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                {
                    var other = wall.collider.GetComponentInParent<LR2.World.LR2DumpsterPart>();
                    if (other == null || other.owner != part.owner) k *= 0.25f;
                }
                dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.up;
                var info = new DamageInfo
                {
                    amount = maxDamage * k * k, type = DamageType.Explosion, zone = HitZone.Generic, attacker = _thrower, source = gameObject,
                    weaponName = "Frag", point = target, normal = -dir, direction = dir, distance = dist, force = force * k
                };
                s_partBlows.Add((part, info));
            }
        }

        // Settled while every wall still stands, given after the walls have opened: a blast does not go on through its own hole.
        private static readonly List<(LR2.World.DestructibleProp prop, DamageInfo info)> s_propBlows = new List<(LR2.World.DestructibleProp, DamageInfo)>();
        private static readonly List<(LR2.World.LR2DumpsterPart part, DamageInfo info)> s_partBlows = new List<(LR2.World.LR2DumpsterPart, DamageInfo)>();
        // hud29: the most speed a blast gives a light body, and the most a grenade may fly at (a throw is at most about 21 m/s)
        private const float BlastSpeedCap = 18f, MaxFlightSpeed = 35f;
        private static readonly System.Collections.Generic.HashSet<Rigidbody> s_pushed = new System.Collections.Generic.HashSet<Rigidbody>();
        private static readonly HashSet<LR2.World.DestructibleProp> s_props = new HashSet<LR2.World.DestructibleProp>();
        /// <summary>B220: grenades break props in live play and network matches; scripted runs only with -lr2GrenadeProps (bench maps unchanged).</summary>
        private static bool HitsProps => LR2.World.NetWorld.On || !LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2GrenadeProps");
        private Rigidbody _rb;
        private bool _clampLogged;
        private static AudioClip _megaBoomClip, _blastCrackClip;
        private static AudioClip _debrisTier1Fine, _debrisTier2Medium, _debrisTier3Heavy;
        private static AudioClip _warningBeepClip, _warningBeepFinalClip;
        private static Material _shockwaveMat;

        /// <summary>
        /// Review G-F6 (Dec 10): the boom, crack, debris and warning clips are synthesized the first time they are needed,
        /// which hitched the first explosion of a session for tens of milliseconds. MatchManager.Start calls this during
        /// match setup, behind the loading screen, so the first grenade plays from ready clips.
        /// </summary>
        public static void WarmupAudio()
        {
            GetMegaBoomClip();
            GetBlastCrackClip();
            GetDebrisTierClip(1);
            GetDebrisTierClip(2);
            GetDebrisTierClip(3);
            GetWarningBeepClip(false);
            GetWarningBeepClip(true);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        public static AudioClip GetMegaBoomClip()
        {
            if (_megaBoomClip != null) return _megaBoomClip;
            const int sr = 44100;
            const float dur = 3.4f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            var rng = new System.Random(1945);
            float lpLow = 0f, lpMid = 0f, prev = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lpLow += 0.011f * (white - lpLow);
                lpMid += 0.088f * (white - lpMid);
                // Hard supersonic shock crack + deep 110->24 Hz chest-rattling drop + tearing mid + long rolling valley rumble
                float crack = Mathf.Exp(-t * 32f) * (white * 0.92f + Mathf.Sin(2f * Mathf.PI * 240f * t) * 0.52f);
                float subF = Mathf.Lerp(110f, 24f, Mathf.Clamp01(t * 2.4f));
                float sub = Mathf.Sin(2f * Mathf.PI * subF * t) * Mathf.Exp(-t * 2.25f) * Mathf.Clamp01(t / 0.003f) * 1.45f;
                float pressureBody = lpMid * Mathf.Exp(-t * 3.1f) * 2.8f;
                float rumbleTail = (lpLow * 5.2f + lpMid * 0.85f) * Mathf.Exp(-Mathf.Max(0f, t - 0.14f) * 1.15f) * Mathf.Clamp01((dur - t) / 0.55f);
                float raw = (float)System.Math.Tanh((crack + sub + pressureBody + rumbleTail) * 1.75f);
                float dc = raw - prev * 0.996f;
                prev = raw * 0.04f;
                data[i] = Mathf.Clamp(raw - dc * 0.02f, -0.99f, 0.99f);
            }
            _megaBoomClip = AudioClip.Create("LR2_FragMegaBoom", n, 1, sr, false);
            _megaBoomClip.SetData(data, 0);
            return _megaBoomClip;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private static AudioClip GetBlastCrackClip()
        {
            if (_blastCrackClip != null) return _blastCrackClip;
            const int sr = 44100;
            const float dur = 0.45f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            var rng = new System.Random(2042);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += 0.25f * (white - lp);
                float sharp = Mathf.Exp(-t * 42f) * (white - lp * 0.4f) * 1.25f;
                float punch = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(420f, 75f, Mathf.Clamp01(t * 9f)) * t) * Mathf.Exp(-t * 18f) * 0.95f;
                data[i] = Mathf.Clamp((float)System.Math.Tanh((sharp + punch) * 1.6f), -0.98f, 0.98f);
            }
            _blastCrackClip = AudioClip.Create("LR2_FragBlastCrack", n, 1, sr, false);
            _blastCrackClip.SetData(data, 0);
            return _blastCrackClip;
        }

        /// <summary>
        /// Synthesizes 3 distinct falling broken-debris audio tiers after detonation:
        /// Tier 1 = fine grit/sand/glass patter, Tier 2 = medium brick/concrete/metal scatter, Tier 3 = heavy rubble thuds & settling chunks.
        /// </summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private static AudioClip GetDebrisTierClip(int tier)
        {
            if (tier == 1 && _debrisTier1Fine != null) return _debrisTier1Fine;
            if (tier == 2 && _debrisTier2Medium != null) return _debrisTier2Medium;
            if (tier == 3 && _debrisTier3Heavy != null) return _debrisTier3Heavy;

            const int sr = 44100;
            float dur = tier == 1 ? 1.8f : tier == 2 ? 2.3f : 2.6f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            var rng = new System.Random(tier == 1 ? 5101 : tier == 2 ? 5202 : 5303);

            int hitCount = tier == 1 ? 46 : tier == 2 ? 22 : 10;
            var hitTimes = new float[hitCount];
            var hitGains = new float[hitCount];
            var hitFreqs = new float[hitCount];
            for (int k = 0; k < hitCount; k++)
            {
                float frac = k / (float)Mathf.Max(1, hitCount - 1);
                hitTimes[k] = Mathf.Clamp(frac * (dur - 0.35f) + (float)rng.NextDouble() * 0.16f, 0.02f, dur - 0.18f);
                hitGains[k] = Mathf.Lerp(1.0f, 0.28f, frac) * (0.55f + (float)rng.NextDouble() * 0.45f);
                hitFreqs[k] = tier == 1 ? Mathf.Lerp(2100f, 4400f, (float)rng.NextDouble())
                            : tier == 2 ? Mathf.Lerp(480f, 1550f, (float)rng.NextDouble())
                            : Mathf.Lerp(78f, 240f, (float)rng.NextDouble());
            }

            float lpGrit = 0f, prevW = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float w = (float)(rng.NextDouble() * 2.0 - 1.0);
                float hp = w - prevW;
                prevW = w;
                lpGrit += 0.14f * (w - lpGrit);
                float sample = 0f;
                if (tier == 1)
                {
                    float rainEnv = Mathf.Clamp01(t / 0.12f) * Mathf.Exp(-t * 1.6f);
                    sample += hp * 0.24f * rainEnv;
                }
                else if (tier == 3)
                {
                    float slideEnv = Mathf.Clamp01(t / 0.18f) * Mathf.Exp(-t * 0.95f);
                    sample += lpGrit * 0.28f * slideEnv;
                }
                for (int k = 0; k < hitCount; k++)
                {
                    float dtHit = t - hitTimes[k];
                    if (dtHit < 0f || dtHit > (tier == 3 ? 0.24f : 0.09f)) continue;
                    float decay = tier == 1 ? 85f : tier == 2 ? 48f : 18f;
                    float env = Mathf.Exp(-dtHit * decay) * hitGains[k];
                    float tone = Mathf.Sin(2f * Mathf.PI * hitFreqs[k] * dtHit);
                    float noise = tier == 1 ? hp : tier == 2 ? w * 0.65f : lpGrit * 0.95f;
                    sample += (tone * 0.55f + noise * 0.45f) * env;
                }
                data[i] = Mathf.Clamp((float)System.Math.Tanh(sample * 1.15f) * Mathf.Clamp01((dur - t) / 0.20f), -0.95f, 0.95f);
            }

            var clip = AudioClip.Create($"LR2_FragDebris_T{tier}", n, 1, sr, false);
            clip.SetData(data, 0);
            if (tier == 1) _debrisTier1Fine = clip;
            else if (tier == 2) _debrisTier2Medium = clip;
            else _debrisTier3Heavy = clip;
            return clip;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private static AudioClip GetWarningBeepClip(bool finalUrgent)
        {
            if (finalUrgent && _warningBeepFinalClip != null) return _warningBeepFinalClip;
            if (!finalUrgent && _warningBeepClip != null) return _warningBeepClip;

            const int sr = 44100;
            float dur = finalUrgent ? 0.125f : 0.068f;
            int n = Mathf.RoundToInt(sr * dur);
            float[] data = new float[n];
            double phase = 0.0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float u = t / dur;
                float freq = finalUrgent ? Mathf.Lerp(2720f, 3180f, u) : 2350f;
                phase += 2.0 * System.Math.PI * freq / sr;
                float att = Mathf.Clamp01(t / 0.0025f);
                float rel = finalUrgent
                    ? Mathf.Clamp01((dur - t) / 0.015f) * Mathf.Exp(-Mathf.Max(0f, t - 0.040f) * 14f)
                    : Mathf.Clamp01((dur - t) / 0.008f) * Mathf.Exp(-Mathf.Max(0f, t - 0.025f) * 38f);
                float tone = (float)System.Math.Sin(phase) * 0.72f
                           + (float)System.Math.Sin(phase * 2.0) * (finalUrgent ? 0.24f : 0.22f)
                           + (finalUrgent ? 0f : (float)System.Math.Sin(phase * 3.0) * 0.08f);
                data[i] = Mathf.Clamp((float)System.Math.Tanh(tone * 1.35f) * att * rel, -0.96f, 0.96f);
            }

            var clip = AudioClip.Create(finalUrgent ? "LR2_FragWarnBeepFinal" : "LR2_FragWarnBeep", n, 1, sr, false);
            clip.SetData(data, 0);
            if (finalUrgent) _warningBeepFinalClip = clip;
            else _warningBeepClip = clip;
            return clip;
        }

        private static void PlayTieredDebrisAudio(Vector3 pos)
        {
            bool indoors = LR2Audio.IsIndoors(pos);
            int structureHits = 0;
            Vector3 probe = pos + Vector3.up * 0.6f;
            if (Physics.Raycast(probe, Vector3.up, 8f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) structureHits++;
            Vector3[] dirs = { Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
            for (int d = 0; d < dirs.Length; d++)
                if (Physics.Raycast(probe, dirs[d], 8f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) structureHits++;
            float scale = Mathf.Clamp(0.75f + structureHits * 0.14f + (indoors ? 0.25f : 0f), 0.75f, 1.55f);

            Vector3 OffsetSpot(float rMin, float rMax)
            {
                Vector2 r2 = Random.insideUnitCircle.normalized * Random.Range(rMin, rMax);
                return pos + new Vector3(r2.x, Random.Range(0.15f, 1.4f), r2.y);
            }

            LR2Audio.PlayClip(GetDebrisTierClip(1), OffsetSpot(1.8f, 3.8f), Mathf.Min(1.0f, 0.68f * scale),
                Random.Range(0.95f, 1.07f), 6f, 52f, 0.92f, AudioCategory.Weapons, 96, 0.30f);
            LR2Audio.PlayClip(GetDebrisTierClip(2), OffsetSpot(2.2f, 4.4f), Mathf.Min(1.0f, 0.78f * scale),
                Random.Range(0.94f, 1.05f), 7f, 64f, 0.92f, AudioCategory.Weapons, 98, 0.62f);
            LR2Audio.PlayClip(GetDebrisTierClip(3), OffsetSpot(2.0f, 4.2f), Mathf.Min(1.0f, 0.85f * scale),
                Random.Range(0.92f, 1.03f), 8f, 75f, 0.92f, AudioCategory.Weapons, 100, 1.02f);
        }

        public static LR2Grenade Throw(GameObject prefab, Combatant thrower, Vector3 position, Vector3 velocity)
        {
            GameObject go = prefab != null ? Instantiate(prefab, position, Random.rotation) : BuildFallback(position);
            var g = (go.TryGetComponent<LR2Grenade>(out var hasLR2Grenade12) ? hasLR2Grenade12 : go.AddComponent<LR2Grenade>());
            g._thrower = thrower;
            g._thrownAt = Time.time;
            g._track = LR2GrenadeTrack.Start(thrower, prefab, go.transform);
            g._explodeAt = Time.time + g.fuse;
            g._nextBeepAt = Time.time + 0.08f;
            g._wasInBeepRange = false;
            var rb = go.GetComponent<Rigidbody>();
            rb.linearVelocity = velocity;
            rb.maxDepenetrationVelocity = 6f;   // hud29: pushed out of a wall or a body at walking pace, not launched
            g._rb = rb;
            rb.angularVelocity = Random.insideUnitSphere * 10f;
            if (thrower != null)
            {
                var mine = go.GetComponentsInChildren<Collider>();
                foreach (var c in thrower.GetComponentsInChildren<Collider>(true))
                    foreach (var m in mine)
                        if (c != null && m != null) Physics.IgnoreCollision(c, m, true);
            }
            return g;
        }

        private static GameObject BuildFallback(Vector3 position)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = "LR2_Grenade";
            go.transform.position = position;
            go.transform.localScale = new Vector3(0.065f, 0.05f, 0.065f);
            go.layer = LR2Layers.Debris;
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.4f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            return go;
        }

        private void Start()
        {
            if (_explodeAt <= 0f)
            {
                _thrownAt = Time.time;
                _explodeAt = Time.time + fuse;
                _nextBeepAt = Time.time + 0.08f;
            }
        }

        private void FixedUpdate()
        {
            if (_exploded) return;
            if (_rb == null && !TryGetComponent(out _rb)) return;
            Vector3 v = _rb.linearVelocity;
            if (v.sqrMagnitude <= MaxFlightSpeed * MaxFlightSpeed) return;
            _rb.linearVelocity = v.normalized * MaxFlightSpeed;
            if (_clampLogged) return;
            _clampLogged = true;
            Debug.Log($"[LR2] Grenade too fast: {v.magnitude:F0} m/s at {transform.position}, held to {MaxFlightSpeed:F0} (thrown {Time.time - _thrownAt:F2} s ago)");
        }

        private void Update()
        {
            if (_exploded) return;
            if (Time.time >= _explodeAt + (NetNumber != 0 && SoldierController.NetGrenadesFromServer ? NetWaits : 0f))
            {
                Explode();
                return;
            }
            _track?.Add(transform);
            UpdateProximityBeep();
        }

        private void UpdateProximityBeep()
        {
            if (LR2Audio.MenuQuiet || Time.timeScale < 0.01f) return;

            Combatant local = Combatant.FindLocalPlayer();
            Vector3 listenerPos;
            if (local != null)
            {
                if (!local.IsAlive) return;
                listenerPos = local.ChestPosition;
            }
            else
            {
                if (!LR2.Game.SideBySideView.TryEars(out listenerPos))
                {
                    Camera cam = Camera.main;
                    if (cam == null) return;
                    listenerPos = cam.transform.position;
                }
            }

            float minAge = (local != null && _thrower == local) ? 0.38f : 0.08f;
            if (Time.time - _thrownAt < minAge) return;

            float warnRange = maxRadius + Mathf.Max(0f, beepWarningPadding);
            float dist = Vector3.Distance(listenerPos, transform.position);
            if (dist > warnRange)
            {
                _wasInBeepRange = false;
                return;
            }
            if (!_wasInBeepRange)
            {
                _wasInBeepRange = true;
                _nextBeepAt = Mathf.Min(_nextBeepAt, Time.time);
            }

            if (Time.time < _nextBeepAt) return;

            float rem = FuseRemaining;
            float frac = fuse > 0.01f ? Mathf.Clamp01(rem / fuse) : 0f;
            bool finalUrgent = rem <= 0.34f;
            float prox01 = Mathf.Clamp01(1f - dist / Mathf.Max(0.1f, warnRange));
            float pitch = finalUrgent ? Mathf.Lerp(1.16f, 1.04f, rem / 0.34f) : Mathf.Lerp(1.24f, 0.94f, frac);
            float vol = Mathf.Lerp(0.32f, 0.94f, prox01 * 0.70f + (1f - frac) * 0.30f);
            if (dist <= lethalRadius) vol = Mathf.Min(1.0f, vol + 0.12f);

            LR2Audio.PlayClip(GetWarningBeepClip(finalUrgent), transform.position, vol, pitch,
                5.0f, warnRange + 6.0f, 0.55f, AudioCategory.Weapons, 36, 0f, null, true);   // no parent: a voice under a grenade that goes off was lost for the match

            float interval = finalUrgent ? 0.135f : Mathf.Lerp(0.088f, 0.46f, frac * frac);
            if (dist <= lethalRadius) interval *= 0.85f;
            _nextBeepAt = Time.time + interval;
        }

        private void OnCollisionEnter(Collision c)
        {
            float speed = c.relativeVelocity.magnitude;
            if (GrenadeAudioEnabled)
            {
                if (_exploded || Time.time - _lastBounceSound < 0.12f || speed < 0.7f) return;
                _lastBounceSound = Time.time;
                SurfaceType surf = SurfaceDetector.Detect(c.collider);
                float pitch = surf == SurfaceType.Metal ? 1.42f : surf == SurfaceType.Glass ? 1.30f : surf == SurfaceType.Concrete ? 1.22f : surf == SurfaceType.Wood ? 0.92f : surf == SurfaceType.Water ? 0.68f : 0.76f;
                var fl = FoleyLibrary.Instance;
                var s = LR2CommonSounds.Instance;
                SoundSet clink = (fl != null && fl.magDrop != null && fl.magDrop.IsValid) ? fl.magDrop : (s != null ? s.ammoPickup : null);
                float gain = Mathf.Clamp01(speed / 8.5f);
                if (clink != null) LR2QolAudio.PlaySet(clink, transform.position, gain * 0.72f, 0f, false, pitch);
                var sl = SurfaceLibrary.Instance;
                if (sl != null)
                {
                    var fx = sl.Get(surf);
                    if (fx != null && fx.impactSound != null && fx.impactSound.IsValid)
                        LR2QolAudio.PlaySet(fx.impactSound, transform.position, gain * 0.32f, 0f, false, 1f);
                }
                if (speed >= 1.5f) GameEvents.RaiseNoise(_thrower, transform.position, 12f, NoiseType.Impact, "bounce");
                return;
            }
            if (_exploded || Time.time - _lastBounceSound < 0.12f || speed < 1.5f) return;
            _lastBounceSound = Time.time;
            var cs = LR2CommonSounds.Instance;
            if (cs != null) LR2Audio.PlayAt(cs.ammoPickup, transform.position, Mathf.Clamp01(speed / 10f) * 0.6f, 0f, true, 1.6f);
            GameEvents.RaiseNoise(_thrower, transform.position, 12f, NoiseType.Impact, "bounce");
        }

        private void Explode()
        {
            _exploded = true;
            NetExploding?.Invoke(this);
            Active.Remove(this);
            Vector3 pos = transform.position + Vector3.up * 0.12f;
            _track?.Blast(pos, transform);
            float blastStarted = Time.realtimeSinceStartup;
            long stage = LR2.Core.LR2HitchLog.Begin;

            var hit = new HashSet<Health>();
            int n = Physics.OverlapSphereNonAlloc(pos, maxRadius, Overlap, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var col = Overlap[i];
                if (col == null) continue;
                var health = col.GetComponentInParent<Health>();
                if (health == null || !health.IsAlive || !hit.Add(health)) continue;
                var victim = health.GetComponent<Combatant>();
                Vector3 target = victim != null ? victim.ChestPosition : col.bounds.center;
                float dist = Vector3.Distance(pos, target);
                float k = dist <= lethalRadius ? 1f : Mathf.Clamp01(1f - (dist - lethalRadius) / Mathf.Max(0.1f, maxRadius - lethalRadius));
                if (k <= 0f) continue;
                if (Physics.Linecast(pos, target, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) k *= 0.25f;
                var info = new DamageInfo
                {
                    amount = maxDamage * k * k,
                    type = DamageType.Explosion,
                    zone = HitZone.UpperTorso,
                    attacker = _thrower,
                    source = gameObject,
                    weaponName = "Frag",
                    point = target,
                    normal = (target - pos).normalized,
                    direction = (target - pos).normalized,
                    distance = dist,
                    force = force * k
                };
                health.ApplyDamage(ref info);
            }

            LR2.Core.LR2HitchLog.Took("blast on soldiers", stage);
            stage = LR2.Core.LR2HitchLog.Begin;

            // B220 12-18: the blast also breaks destructible props (crates, barrels, sandbags, lamps), which have no Health.
            // Distance to the nearest point of the prop's box; a wall between them leaves a quarter, as for soldiers.
            s_propBlows.Clear();
            if (HitsProps)
            {
                FindDumpsterParts(pos, n);
                s_props.Clear();
                for (int i = 0; i < n; i++)
                {
                    var col = Overlap[i];
                    if (col == null) continue;
                    var prop = col.GetComponentInParent<LR2.World.DestructibleProp>();
                    if (prop == null || !prop.enabled || !prop.CanBeDamaged || !s_props.Add(prop)) continue;   // off: swapped for a dumpster
                    Vector3 target = col.bounds.ClosestPoint(pos);
                    float dist = Vector3.Distance(pos, target);
                    float k = dist <= lethalRadius ? 1f : Mathf.Clamp01(1f - (dist - lethalRadius) / Mathf.Max(0.1f, maxRadius - lethalRadius));
                    if (k <= 0f) continue;
                    Vector3 aim = col.bounds.center;
                    if (Physics.Linecast(pos, aim, out var wall, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                        && wall.collider.GetComponentInParent<LR2.World.DestructibleProp>() != prop)
                        k *= 0.25f;
                    Vector3 dir = aim - pos;
                    dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.up;
                    var info = new DamageInfo
                    {
                        amount = maxDamage * k * k,
                        type = DamageType.Explosion,
                        zone = HitZone.Generic,
                        attacker = _thrower,
                        source = gameObject,
                        weaponName = "Frag",
                        point = target,
                        normal = -dir,
                        direction = dir,
                        distance = dist,
                        force = force * k
                    };
                    s_propBlows.Add((prop, info));
                }
            }

            // B329: the walls of the buildings it reaches get a hole (single player; LR2.World.CellWall.CollapseOn)
            LR2.Core.LR2HitchLog.Took("blast finds props", stage);
            stage = LR2.Core.LR2HitchLog.Begin;
            LR2.World.WallBreach.OnBlast(pos, 1f, _thrower);
            LR2.Core.LR2HitchLog.Took("blast on walls", stage);
            stage = LR2.Core.LR2HitchLog.Begin;
            foreach (var blow in s_propBlows)
            {
                var info = blow.info;
                if (blow.prop != null && blow.prop.CanBeDamaged) blow.prop.ApplyDamage(ref info);
            }
            s_propBlows.Clear();

            // hud29: a light body near the blast (another grenade 0.4 kg, a lamp, debris) took force x 5.2 = 728 N s as it was:
            // a grenade 3 m away left at about 1300 m/s (a bot's frag went off 370 m away in the user's hud25 game). Where the
            // speed the impulse gives would pass BlastSpeedCap, the body gets that speed along the same line instead; heavy bodies
            // (a ragdoll's bones, the soldiers) are not changed. The same body is pushed once, however many colliders it has.
            s_pushed.Clear();
            for (int i = 0; i < n; i++)
            {
                var rb = Overlap[i] != null ? Overlap[i].attachedRigidbody : null;
                if (rb == null || rb.isKinematic || rb.gameObject == gameObject || !s_pushed.Add(rb)) continue;
                Vector3 c = rb.worldCenterOfMass;
                float d = Vector3.Distance(c, pos);
                float impulse = force * 5.2f * Mathf.Clamp01(1f - d / maxRadius);
                if (impulse / Mathf.Max(0.01f, rb.mass) <= BlastSpeedCap)
                {
                    rb.AddExplosionForce(force * 5.2f, pos, maxRadius, 0.9f, ForceMode.Impulse);
                    continue;
                }
                Vector3 dir = c - (pos - Vector3.up * 0.9f);      // AddExplosionForce's upwards modifier: the centre 0.9 m lower
                if (dir.sqrMagnitude < 1e-6f) dir = Vector3.up;
                rb.AddForce(dir.normalized * BlastSpeedCap, ForceMode.VelocityChange);
            }
            if (HitsProps)
            {
                foreach (var blow in s_partBlows)      // after the pushes: a part that comes off gets a push of its own
                {
                    var info = blow.info;
                    if (blow.part != null && blow.part.CanBeDamaged) blow.part.ApplyDamage(ref info);
                }
                s_partBlows.Clear();
            }

            LR2.Core.LR2HitchLog.Took("blast on props", stage);
            stage = LR2.Core.LR2HitchLog.Begin;
            var fx = LR2FxLibrary.Instance;
            // B296: in live play the look of a real fragmentation grenade (LR2Blast); the film fireball below stays for automated runs
            bool real = LR2Blast.Frag(pos);
            if (!real && fx != null)
            {
                if (fx.packExplosion != null)
                {
                    // B147: Triple-stacked multi-lobed explosion core for massive cinematic silhouette
                    PackFx.Spawn(fx.packExplosion, pos, Quaternion.identity, 5.2f, 6.5f);
                    PackFx.Spawn(fx.packExplosion, pos + Vector3.up * 1.4f, Quaternion.Euler(0f, 115f, 0f), 4.2f, 5.8f);
                    PackFx.Spawn(fx.packExplosion, pos + Vector3.up * 0.5f, Quaternion.Euler(0f, 235f, 0f), 3.6f, 5.2f);
                }
                SpawnMegaBlastFx(pos, fx);
            }
            if (real) RealFlash(pos);   // white-hot, gone in a third of a second (B302 brighter; hud31 twice that, "the hdr flash should also be more intense"; hud36 half again, "even bigger")
            else ExplosionFlash.Spawn(pos + Vector3.up * 0.9f, new Color(1f, 0.56f, 0.18f), 620000f, 52f, 0.85f);

            LR2.Core.LR2HitchLog.Took("blast look", stage);
            stage = LR2.Core.LR2HitchLog.Begin;
            var s = LR2CommonSounds.Instance;
            if (real && PlayRecordedBlast(pos, s, _thrower)) { }
            else
            {
                // Pronounced multi-layered detonation + supersonic crack + 3-tier falling broken debris shower.
                LR2Audio.PlayClip(GetMegaBoomClip(), pos, 1.15f, Random.Range(0.93f, 1.03f), 18f, 260f, 0.84f, AudioCategory.Weapons, 12, 0f, null, true);
                LR2Audio.PlayClip(GetBlastCrackClip(), pos, 0.95f, Random.Range(0.96f, 1.05f), 12f, 160f, 0.88f, AudioCategory.Weapons, 14, 0f, null, true);
                if (s != null)
                {
                    LR2Audio.PlayAt(s.droneExplode, pos, 1.05f, 0f, false, Random.Range(0.80f, 0.90f));
                    LR2Audio.PlayAt(s.orbExplode, pos, 0.95f, 0.12f);
                }
                PlayTieredDebrisAudio(pos);
            }

            GameEvents.RaiseNoise(_thrower, pos, audibleRadius, NoiseType.Explosion, "frag");
            LR2.Core.LR2HitchLog.Took("blast sound", stage);
            Debug.Log($"[LR2] Frag exploded at {pos} (thrower {(_thrower != null ? _thrower.name : "none")}), {hit.Count} soldier(s) in range, {(Time.realtimeSinceStartup - blastStarted) * 1000f:0.0} ms");

            if (LR2BodyMotion.Enabled) LR2BodyMotion.Blast(pos);     // B274: the pressure reaches everybody, not only the player's camera
            CameraShake.BlastRumble(pos, 30f);
            var local = Combatant.FindLocalPlayer();
            if (local != null)
            {
                float d = Vector3.Distance(local.EyePosition, pos);
                if (d < 34f) LR2Audio.Duck(real ? 1f : 0.88f);     // hud22: the rest of the mix (not the guns) gives way a little more
                if (d < 45f) CameraShake.AddTrauma(Mathf.Lerp(real ? 1.4f : 1.15f, real ? 0.25f : 0.18f, d / 45f));
            }
            if (LR2Audio.HasActiveListener)
            {
                float listenerDist = Vector3.Distance(LR2Audio.ListenerPosition, pos);
                if (listenerDist <= LR2GunAudio.ExplosionMuffleRadius)
                    LR2GunAudio.OnExplosionNearListener(pos, listenerDist);
            }
            Destroy(gameObject);
        }

        private static WeaponAudioProfile s_tailProfile;

        /// <summary>
        /// B302 (user 12-18: "the grenade sounds weird. it should sound like an intense explosion"): in live play the blast is made of
        /// recordings only. The synthesized boom (a sine falling from 110 to 24 Hz under distorted noise) and the synthesized crack
        /// made it sound like a machine. Now: a recorded charge at its own pitch, a second one an octave and a half down under it for
        /// the weight, the open air's (or the room's) echo of a rifle shot slowed to 0.55 for the rolling tail, twice from two
        /// sides, and recorded concrete debris after it. False when the recordings are missing (the old sound plays).
        /// </summary>
        /// <summary>The white-hot flash of a grenade. At 0.8 m and 4.8 million lumen the concrete under it clipped to pure white
        /// (about 600,000 lux). From 2.4 m with less light the ground keeps its grain and the flash still reaches as far
        /// (<c>-lr2OldBurst</c> gives the earlier light).</summary>
        private static void RealFlash(Vector3 pos)
        {
            var white = new Color(1f, 0.88f, 0.7f);
            if (LR2RealFx.Blast) ExplosionFlash.Spawn(pos + Vector3.up * 2.4f, white, 1800000f, 85f, 0.3f);
            else ExplosionFlash.Spawn(pos + Vector3.up * 0.8f, white, 4800000f, 85f, 0.3f);
        }

        /// <summary>The killcam's grenade cam: the look and sound of the blast again, without damage, push, holes or a new burn mark.</summary>
        public static void ReplayBlast(Vector3 pos)
        {
            bool real = LR2Blast.Frag(pos, false);
            if (real) RealFlash(pos);
            else ExplosionFlash.Spawn(pos + Vector3.up * 0.9f, new Color(1f, 0.56f, 0.18f), 620000f, 52f, 0.85f);
            var s = LR2CommonSounds.Instance;
            if (!(real && PlayRecordedBlast(pos, s, null)))
                LR2Audio.PlayClip(GetMegaBoomClip(), pos, 1.15f, 1f, 18f, 260f, 0.84f, AudioCategory.Weapons, 12, 0f, null, true);
        }

        private static bool PlayRecordedBlast(Vector3 pos, LR2CommonSounds s, Combatant thrower)
        {
            if (s == null || s.droneExplode == null || !s.droneExplode.IsValid) return false;
            var clips = s.droneExplode.clips;
            int a = Random.Range(0, clips.Length), b = (a + 1 + Random.Range(0, Mathf.Max(1, clips.Length - 1))) % clips.Length;
            if (clips[a] == null) return false;
            // hud24 (user 12-18 after hud22: "the prev grande sfx was bit better.. just needed a longer trail and needed to be
            // louder", "i want the echoe ness to last... maybe u can have the prev one to be more echo e"): the two charges of
            // hud21 again and nothing else on the front. They come through a soft limiter (4 dB louder, grenadeBody) and are
            // heard at full strength out to 40 m. The echo is made from the same recording (grenadeEcho, 8 s): slap-backs off
            // the buildings, then a roll that fades.
            var loud = s.grenadeBody != null && s.grenadeBody.IsValid && s.grenadeBody.clips.Length == clips.Length ? s.grenadeBody.clips : clips;
            LR2Audio.PlayClip(loud[a] != null ? loud[a] : clips[a], pos, 1f, Random.Range(0.92f, 1.0f), 40f, 480f, 0.8f, AudioCategory.Weapons, 8, 0f, null, true);
            if (clips[b] != null)
                LR2Audio.PlayClip(loud[b] != null ? loud[b] : clips[b], pos, 0.92f, Random.Range(0.7f, 0.76f), 40f, 480f, 0.8f, AudioCategory.Weapons, 9, 0.006f, null, true);

            if (s_tailProfile == null && thrower != null && thrower.TryGetComponent(out SoldierController sc) && sc.ActiveFirearm != null && sc.ActiveFirearm.Definition != null)
                s_tailProfile = sc.ActiveFirearm.Definition.audio;
            if (s_tailProfile == null)
            {
                var any = FindFirstObjectByType<LR2Firearm>();
                if (any != null && any.Definition != null) s_tailProfile = any.Definition.audio;
            }
            if (s_tailProfile != null)
            {
                var tail = s_tailProfile.TailFor(LR2Audio.IsIndoors(pos));
                if (tail != null && tail.IsValid)
                {
                    Vector3 side = Vector3.Cross(Vector3.up, (LR2Audio.ListenerPosition - pos).normalized);
                    if (side.sqrMagnitude < 0.01f) side = Vector3.right;
                    for (int i = 0; i < 2; i++)
                    {
                        var c = tail.clips[Random.Range(0, tail.clips.Length)];
                        if (c == null) continue;
                        LR2Audio.PlayClip(c, pos + side.normalized * (i == 0 ? 9f : -9f) + Vector3.up * 3f, 1f, Random.Range(0.48f, 0.56f),
                            40f, 560f, 0.7f, AudioCategory.Weapons, 11 + i, 0.03f + 0.02f * i, null, true);
                    }
                }
            }
            var echoes = s.grenadeEcho != null && s.grenadeEcho.IsValid ? s.grenadeEcho.clips : null;
            var echo = echoes != null ? echoes[echoes.Length == clips.Length ? a : a % echoes.Length] : null;
            if (echo != null)
            {
                // from above and around; in a room the walls are close, so a touch higher and shorter
                bool inside = LR2Audio.IsIndoors(pos);
                LR2Audio.PlayClip(echo, pos + Vector3.up * 6f, 1f, inside ? 1.04f : 0.94f, 45f, 700f, 0.55f, AudioCategory.Weapons, 14, 0f, null, true);
            }
            if (s.orbExplode != null && s.orbExplode.IsValid)
            {
                LR2Audio.PlayAt(s.orbExplode, pos, 1f, 0.1f);
                LR2Audio.PlayAt(s.orbExplode, pos + Vector3.up * 0.5f, 0.6f, 0.45f, false, Random.Range(0.85f, 0.95f));
            }
            return true;
        }

        private static void SpawnMegaBlastFx(Vector3 pos, LR2FxLibrary fx)
        {
            var root = new GameObject("GrenadeMegaBlastFX");
            root.transform.position = pos;
            Destroy(root, 9.5f);

            bool canBurn = LR2World.SupportsFireAt(pos);
            // 1. Towering central roaring fireball mushroom (needs air/oxygen)
            if (canBurn && fx.fire != null)
            {
                var go = new GameObject("FireballCore");
                go.transform.SetParent(root.transform, false);
                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = 0.6f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.85f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(5.5f, 14.5f);
                main.startSize = new ParticleSystem.MinMaxCurve(3.4f, 6.8f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.gravityModifier = -0.45f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var em = ps.emission;
                em.enabled = false;
                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Hemisphere;
                shape.radius = 1.4f;
                var sol = ps.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.75f, 1f, 2.15f));
                var noise = ps.noise;
                noise.enabled = true;
                noise.strength = 1.4f;
                noise.frequency = 0.7f;
                var col = ps.colorOverLifetime;
                col.enabled = true;
                var g = new Gradient();
                g.SetKeys(
                    new[] {
                        new GradientColorKey(new Color(1f, 0.96f, 0.68f), 0f),
                        new GradientColorKey(new Color(1f, 0.44f, 0.05f), 0.35f),
                        new GradientColorKey(new Color(0.72f, 0.08f, 0.01f), 0.75f),
                        new GradientColorKey(new Color(0.18f, 0.04f, 0.02f), 1f)
                    },
                    new[] {
                        new GradientAlphaKey(1f, 0f),
                        new GradientAlphaKey(0.95f, 0.35f),
                        new GradientAlphaKey(0.6f, 0.72f),
                        new GradientAlphaKey(0f, 1f)
                    });
                col.color = g;
                LR2FxLibrary.ApplyFlipbook(ps, fx.fireTiles, 1f);
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.sharedMaterial = fx.fire;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                ps.Emit(75);
            }

            // 2. Blinding hot molten core flash glow
            if (fx.fireGlow != null)
            {
                var go = new GameObject("BlastCoreGlow");
                go.transform.SetParent(root.transform, false);
                var ps = go.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.playOnAwake = false;
                main.loop = false;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(1.0f, 4.0f);
                main.startSize = new ParticleSystem.MinMaxCurve(4.5f, 8.5f);
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var em = ps.emission;
                em.enabled = false;
                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.8f;
                var col = ps.colorOverLifetime;
                col.enabled = true;
                var g = new Gradient();
                g.SetKeys(
                    new[] { new GradientColorKey(new Color(1f, 0.95f, 0.75f), 0f), new GradientColorKey(new Color(1f, 0.42f, 0.06f), 0.55f), new GradientColorKey(new Color(0.8f, 0.15f, 0.02f), 1f) },
                    new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.65f, 0.4f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.sharedMaterial = fx.fireGlow;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                ps.Emit(14);
            }

            // 3. Radial ground fiery shockwave ring
            if (fx.fire != null)
            {
                var go = new GameObject("FireShockRing");
                go.transform.SetParent(root.transform, false);
                var ps = go.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.playOnAwake = false;
                main.loop = false;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.60f, 1.25f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(10f, 20f);
                main.startSize = new ParticleSystem.MinMaxCurve(1.8f, 3.4f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var em = ps.emission;
                em.enabled = false;
                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 80f;
                shape.radius = 0.45f;
                go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
                var lim = ps.limitVelocityOverLifetime;
                lim.enabled = true;
                lim.dampen = 0.28f;
                lim.limit = 3.5f;
                var col = ps.colorOverLifetime;
                col.enabled = true;
                var g = new Gradient();
                g.SetKeys(
                    new[] { new GradientColorKey(new Color(1f, 0.90f, 0.50f), 0f), new GradientColorKey(new Color(1f, 0.36f, 0.05f), 0.45f), new GradientColorKey(new Color(0.28f, 0.10f, 0.04f), 1f) },
                    new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.80f, 0.42f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                LR2FxLibrary.ApplyFlipbook(ps, fx.fireTiles, 1f);
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.sharedMaterial = fx.fire;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                ps.Emit(60);
            }

            // 4. Huge dark billowing mushroom smoke plume lit warm at the base
            if (fx.smoke != null)
            {
                var go = new GameObject("SmokePlume");
                go.transform.SetParent(root.transform, false);
                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = 0.6f;
                float air = LR2World.AirDensity;
                float smokeLife = air >= 0.99f ? 1f : Mathf.Lerp(0.28f, 1f, Mathf.Sqrt(air));
                main.startLifetime = new ParticleSystem.MinMaxCurve(4.5f * smokeLife, 7.8f * smokeLife);
                main.startSpeed = new ParticleSystem.MinMaxCurve(5.0f, 13.0f);
                main.startSize = new ParticleSystem.MinMaxCurve(4.0f, 8.2f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.gravityModifier = -0.36f * LR2World.BuoyancyScale;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.42f, 0.24f, 0.14f, 0.90f), new Color(0.14f, 0.14f, 0.15f, 0.80f));
                var em = ps.emission;
                em.enabled = false;
                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Hemisphere;
                shape.radius = 1.2f;
                var sol = ps.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.65f, 1f, 2.6f));
                var col = ps.colorOverLifetime;
                col.enabled = true;
                var g = new Gradient();
                g.SetKeys(
                    new[] { new GradientColorKey(new Color(0.42f, 0.24f, 0.14f), 0f), new GradientColorKey(new Color(0.18f, 0.16f, 0.16f), 0.35f), new GradientColorKey(new Color(0.14f, 0.14f, 0.15f), 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.92f, 0.08f), new GradientAlphaKey(0.58f, 0.55f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                LR2FxLibrary.ApplyFlipbook(ps, fx.smokeTiles, 1f);
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.sharedMaterial = fx.smoke;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                ps.Emit(58);
            }

            // 5. B147: Lingering crater fire + fiery ground glow + warm HDRP flame illumination
            Vector3 groundPos = pos;
            if (Physics.Raycast(pos + Vector3.up, Vector3.down, out var gHit, 4f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                groundPos = gHit.point + Vector3.up * 0.08f;

            if (canBurn && fx.fire != null)
            {
                var go = new GameObject("AftermathFire");
                go.transform.SetParent(root.transform, false);
                go.transform.position = groundPos;
                go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = AftermathFireDuration;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.15f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(1.6f, 3.8f);
                main.startSize = new ParticleSystem.MinMaxCurve(1.2f, 2.3f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.gravityModifier = -0.30f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var em = ps.emission;
                em.enabled = true;
                em.rateOverTime = 36f;
                var shape = ps.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 26f;
                shape.radius = 1.55f;
                var noise = ps.noise;
                noise.enabled = true;
                noise.strength = 0.8f;
                noise.frequency = 0.9f;
                var col = ps.colorOverLifetime;
                col.enabled = true;
                var g = new Gradient();
                g.SetKeys(
                    new[] {
                        new GradientColorKey(new Color(1f, 0.92f, 0.55f), 0f),
                        new GradientColorKey(new Color(1f, 0.42f, 0.06f), 0.45f),
                        new GradientColorKey(new Color(0.65f, 0.08f, 0.01f), 1f)
                    },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.92f, 0.14f), new GradientAlphaKey(0.70f, 0.65f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                LR2FxLibrary.ApplyFlipbook(ps, fx.fireTiles, 1f);
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.sharedMaterial = fx.fire;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                ps.Play();
            }

            if (fx.fireGlow != null)
            {
                var go = new GameObject("AftermathFireGlow");
                go.transform.SetParent(root.transform, false);
                go.transform.position = groundPos + Vector3.up * 0.25f;
                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = AftermathFireDuration;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.8f);
                main.startSize = new ParticleSystem.MinMaxCurve(1.8f, 3.2f);
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var em = ps.emission;
                em.enabled = true;
                em.rateOverTime = 12f;
                var shape = ps.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 1.2f;
                var col = ps.colorOverLifetime;
                col.enabled = true;
                var g = new Gradient();
                g.SetKeys(
                    new[] { new GradientColorKey(new Color(1f, 0.55f, 0.12f), 0f), new GradientColorKey(new Color(0.9f, 0.22f, 0.03f), 1f) },
                    new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.75f, 0.2f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.sharedMaterial = fx.fireGlow;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                ps.Play();
            }

            ExplosionFlash.Spawn(groundPos + Vector3.up * 0.6f, new Color(1f, 0.42f, 0.08f), 42000f, 18f, AftermathFireDuration + 0.4f);

            // 6. Hot flying shrapnel & sparks
            if (fx.embers != null)
            {
                var go = new GameObject("ShrapnelSparks");
                go.transform.SetParent(root.transform, false);
                var ps = go.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.playOnAwake = false;
                main.loop = false;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 2.4f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(12f, 30f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.18f);
                main.gravityModifier = 1.6f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startColor = new Color(1f, 0.72f, 0.28f, 1f);
                var em = ps.emission;
                em.enabled = false;
                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Hemisphere;
                shape.radius = 0.25f;
                var col = ps.collision;
                col.enabled = true;
                col.type = ParticleSystemCollisionType.World;
                col.bounce = 0.35f;
                col.dampen = 0.3f;
                col.collidesWith = LR2Layers.EnvironmentMask;
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.sharedMaterial = fx.embers;
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.05f;
                r.lengthScale = 2.4f;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                ps.Emit(140);
            }

            // 7. Fast expanding 3D pressure shockwave bubble
            {
                if (_shockwaveMat == null)
                {
                    Shader swSh = Shader.Find("LR2/ParticleUnlit") ?? Shader.Find("HDRP/Unlit") ?? Shader.Find("Unlit/Color");
                    _shockwaveMat = new Material(swSh) { hideFlags = HideFlags.HideAndDontSave, name = "LR2_BlastShockwave" };
                    if (_shockwaveMat.HasProperty("_SrcBlend")) _shockwaveMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    if (_shockwaveMat.HasProperty("_DstBlend")) _shockwaveMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
                    if (_shockwaveMat.HasProperty("_Intensity")) _shockwaveMat.SetFloat("_Intensity", 1.8f);
                    _shockwaveMat.renderQueue = 3150;
                }
                var swGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                swGo.name = "ShockwaveBlastWave";
                swGo.layer = Physics.IgnoreRaycastLayer;
                swGo.transform.SetParent(root.transform, false);
                var sc = swGo.GetComponent<Collider>();
                if (sc != null) Destroy(sc);
                var sr = swGo.GetComponent<Renderer>();
                sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                sr.receiveShadows = false;
                var instMat = new Material(_shockwaveMat);
                sr.sharedMaterial = instMat;
                swGo.AddComponent<ShockwaveExpand>().Init(instMat);
            }

            // 8. Colliding flying concrete/rubble debris chunks
            {
                var go = new GameObject("FlyingRubbleChunks");
                go.transform.SetParent(root.transform, false);
                var ps = go.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.playOnAwake = false;
                main.loop = false;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 3.0f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(8f, 22f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.24f);
                main.startRotation3D = true;
                main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.gravityModifier = 2.0f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.28f, 0.25f, 0.22f, 1f), new Color(0.14f, 0.13f, 0.12f, 1f));
                var em = ps.emission;
                em.enabled = false;
                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Hemisphere;
                shape.radius = 0.55f;
                var col = ps.collision;
                col.enabled = true;
                col.type = ParticleSystemCollisionType.World;
                col.bounce = 0.32f;
                col.dampen = 0.42f;
                col.collidesWith = LR2Layers.EnvironmentMask;
                var r = go.GetComponent<ParticleSystemRenderer>();
                if (fx.embers != null) r.sharedMaterial = fx.embers;
                r.renderMode = ParticleSystemRenderMode.Mesh;
                r.mesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                ps.Emit(55);
            }

            // 9. Ground-skimming shock-dust pressure ring
            if (fx.smoke != null)
            {
                var go = new GameObject("BlastDustWave");
                go.transform.SetParent(root.transform, false);
                go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
                var ps = go.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.playOnAwake = false;
                main.loop = false;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.8f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(9f, 18f);
                main.startSize = new ParticleSystem.MinMaxCurve(2.2f, 4.6f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startColor = new Color(0.32f, 0.28f, 0.24f, 0.72f);
                var em = ps.emission;
                em.enabled = false;
                var shape = ps.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 84f;
                shape.radius = 0.55f;
                var lim = ps.limitVelocityOverLifetime;
                lim.enabled = true;
                lim.dampen = 0.34f;
                lim.limit = 2.5f;
                var col = ps.colorOverLifetime;
                col.enabled = true;
                var g = new Gradient();
                g.SetKeys(
                    new[] { new GradientColorKey(new Color(0.45f, 0.38f, 0.30f), 0f), new GradientColorKey(new Color(0.24f, 0.22f, 0.20f), 1f) },
                    new[] { new GradientAlphaKey(0.75f, 0f), new GradientAlphaKey(0.45f, 0.45f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
                LR2FxLibrary.ApplyFlipbook(ps, fx.smokeTiles, 1f);
                var r = go.GetComponent<ParticleSystemRenderer>();
                r.sharedMaterial = fx.smoke;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                ps.Emit(48);
            }
        }

        private sealed class ShockwaveExpand : MonoBehaviour
        {
            private Material _mat;
            private float _t;
            private const float Dur = 0.26f;
            public void Init(Material m) { _mat = m; transform.localScale = Vector3.one * 0.6f; }
            private void Update()
            {
                _t += Time.deltaTime;
                float u = Mathf.Clamp01(_t / Dur);
                float ease = 1f - (1f - u) * (1f - u);
                transform.localScale = Vector3.one * Mathf.Lerp(0.6f, 11.0f, ease);
                float a = (1f - u) * (1f - u) * 0.38f;
                var c = new Color(1f, 0.72f, 0.38f, a);
                if (_mat != null)
                {
                    if (_mat.HasProperty("_Color")) _mat.SetColor("_Color", c);
                    if (_mat.HasProperty("_UnlitColor")) _mat.SetColor("_UnlitColor", c);
                }
                if (u >= 1f) { if (_mat != null) Destroy(_mat); Destroy(gameObject); }
            }
            private void OnDestroy() { if (_mat != null) Destroy(_mat); }
        }
    }
}
