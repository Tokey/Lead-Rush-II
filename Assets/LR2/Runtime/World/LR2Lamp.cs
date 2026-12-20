using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;

namespace LR2.World
{
    /// <summary>How a lamp misbehaves (B285).</summary>
    public enum LampFault
    {
        /// <summary>Burns evenly.</summary>
        Steady,
        /// <summary>Mains ripple and a short dip now and then: an old tube that still works.</summary>
        Buzz,
        /// <summary>Goes out every few seconds and strikes again with a run of flashes: a tube with a worn starter.</summary>
        Stutter,
        /// <summary>Glows weakly and only strikes for moments: a tube at the end of its life.</summary>
        Dying,
        /// <summary>A warning light: the lamp turns round, its strength stays.</summary>
        Beacon
    }

    /// <summary>
    /// B285 (user 12-17: "add some more lights in the scene, indoor flickering lights etc.... so the raytracing stuff pops off.",
    /// "lamps should be destroyable.", "make them physical objects too."): one lamp of a map.
    /// <list type="bullet">
    /// <item>It drives the light and the glowing part of its fixture with one level, so that the direct light, the reflection of the
    /// tube and the light it bounces into the room flicker together.</item>
    /// <item>A bullet stops at it. The first hit breaks the glass: the light goes out with a pop and sparks, and the wiring sputters
    /// for a few seconds. A lamp on a cord swings from the hit. A second hit, or a blast close by, tears the fixture off: it
    /// falls and lies on the floor as a body. At the start of the next match every lamp is whole again.</item>
    /// </list>
    /// The timing comes from an own hash of the lamp's place (no <c>UnityEngine.Random</c>), so two runs flicker alike and the
    /// game's random stream is not touched.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LR2Lamp : MonoBehaviour, IDamageable
    {
        [SerializeField] private Light lamp;
        [SerializeField] private Renderer[] glow;
        [SerializeField] private LampFault fault;
        [SerializeField] private Color glowColor = Color.white;
        [SerializeField] private float glowNits = 150f;
        [SerializeField] private Transform turning;
        [SerializeField] private float turnSpeed = 170f;
        [SerializeField] private Transform swinging;
        [SerializeField] private float swingDegrees;
        [Tooltip("The part that falls when the lamp is torn off, with the collider on it.")]
        [SerializeField] private Transform body;
        [Tooltip("Rods or cord that stay behind and are hidden when the body falls.")]
        [SerializeField] private Renderer[] mounts;

        private static readonly int EmissiveId = Shader.PropertyToID("_EmissiveColor");
        private static readonly List<LR2Lamp> All = new List<LR2Lamp>();
        private static bool s_listening;

        private MaterialPropertyBlock _block;
        private float _full, _level = 1f, _shown = -1f, _until, _target = 1f, _kick;
        private float _dipUntil;   // B304: a short in the torn cable beside the lamp drops it for an instant

        /// <summary>B304: the torn cable beside this lamp shorts: the lamp drops for <paramref name="seconds"/>.</summary>
        internal void Dip(float seconds)
        {
            if (_broken || _fallen) return;
            _dipUntil = Time.time + seconds;
            enabled = true;
        }
        private uint _state;
        private int _flashes, _slot;
        private bool _lit = true;
        private Quaternion _rest;
        // broken and fallen
        private bool _broken, _fallen;
        private float _popUntil, _nextSputter;
        private int _sputters;
        private Vector2 _swing, _swingVel;                 // what a hit added to the swing, in degrees
        private Transform _bodyParent;
        private Vector3 _bodyPos;
        private Quaternion _bodyRot;
        private int _bodyLayer;
        private Rigidbody _rb;

        public bool Broken => _broken;
        public bool CanBeDamaged => !_fallen;

        // B293 B5: what the hum of the lamps needs
        internal static List<LR2Lamp> Lamps => All;
        /// <summary>How brightly it burns now, 0 when the glass is broken.</summary>
        internal float Burning => _broken || _fallen ? 0f : Mathf.Clamp01(_shown);
        internal bool Faulty => fault == LampFault.Buzz || fault == LampFault.Stutter || fault == LampFault.Dying;
        internal Vector3 Place => Centre();

        public void Configure(Light light, Renderer[] glowing, LampFault kind, Color colour, float nits, Transform falls, Renderer[] stays,
            Transform turns = null, Transform swings = null, float swing = 0f)
        {
            lamp = light; glow = glowing; fault = kind; glowColor = colour; glowNits = nits; body = falls; mounts = stays;
            turning = turns; swinging = swings; swingDegrees = swing;
        }

        // B334 (user 12-19: "Make texures around the light change colors drastically", and "lights that completely change color of
        // objects like in cyberpunk or gta6"). Every lamp gets a colour of its own from its place (the same every match, no Random):
        // sodium, sodium yellow, amber and some blue (12-19, below), and about a third stay warm white so the maps stay
        // believable. Light, glowing fixture and the fog it lights take that colour; a coloured lamp burns brighter, since a saturated
        // colour carries less light, and floods what stands around it. -lr2LampColor 0 keeps the old white lamps, 2 colours every lamp.
        // 12-19 (user: "pink purple whatever lights too colorful.... make them yellow, orange, sodium ish to fit better, maybe blue in
        // some places. make them a bit brighter"): street and yard light colours only: high-pressure sodium, its yellower cousin, a
        // deeper amber, and now and then a cool mercury/LED blue; no red, green, cyan or magenta. Each coloured lamp is lifted to the
        // same apparent brightness (Light / luminance), and every lamp, white ones too, burns 1.3 times brighter than before.
        private static readonly (Color c, float weight)[] Palette =
        {
            (new Color(1f, 0.50f, 0.12f), 0.28f),     // high-pressure sodium
            (new Color(1f, 0.68f, 0.22f), 0.20f),     // sodium yellow
            (new Color(1f, 0.38f, 0.06f), 0.10f),     // amber
            (new Color(0.45f, 0.68f, 1f), 0.10f),     // mercury / LED blue
        };
        private const float Light = 1.6f;      // apparent brightness of a coloured lamp, over a white one of the same power
        private const float Brighter = 1.3f;   // every lamp (12-19)
        private static float Boost(Color c) => Light / Mathf.Max(0.2f, 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b);
        private static int s_colourMode = -1;

        private void Colourise()
        {
            if (s_colourMode < 0) s_colourMode = Mathf.Clamp(Mathf.RoundToInt(LR2RunFlags.Number("-lr2LampColor", 1f)), 0, 2);
            if (s_colourMode == 0 || lamp == null) return;
            Vector3 p = transform.position;
            uint h = (uint)(Mathf.RoundToInt(p.x * 31f) * 2654435761u ^ Mathf.RoundToInt(p.z * 37f) * 2246822519u ^ Mathf.RoundToInt(p.y * 41f) * 3266489917u);
            h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
            float pick = (h & 0xffff) / 65536f, total = 0f;
            foreach (var e in Palette) total += e.weight;
            pick *= s_colourMode == 2 ? total : 1f;      // mode 2: every lamp coloured
            foreach (var e in Palette)
            {
                if (pick < e.weight)
                {
                    lamp.useColorTemperature = false;
                    lamp.color = e.c;
                    _full *= Boost(e.c);
                    glowColor = e.c;
                    return;
                }
                pick -= e.weight;
            }
        }

        private void Awake()
        {
            _block = new MaterialPropertyBlock();
            if (lamp != null) _full = lamp.intensity * Brighter;
            glowNits *= Brighter;
            Colourise();
            Vector3 p = transform.position;
            _state = (uint)(Mathf.RoundToInt(p.x * 97f) * 73856093 ^ Mathf.RoundToInt(p.y * 89f) * 19349663 ^ Mathf.RoundToInt(p.z * 83f) * 83492791) | 1u;
            _slot = (int)(Draw() * 4f) & 3;
            if (swinging != null) _rest = swinging.localRotation;
            if (body != null)
            {
                _bodyParent = body.parent; _bodyPos = body.localPosition; _bodyRot = body.localRotation; _bodyLayer = body.gameObject.layer;
            }
            _until = Time.time + 1.5f + Draw() * 6f;
            Show(1f);
            All.Add(this);
            if (!s_listening)
            {
                s_listening = true;
                GameEvents.Noise += OnNoise;
                GameEvents.MatchStateChanged += OnMatchState;
            }
            if (fault == LampFault.Steady && swinging == null) enabled = false;
        }

        private void OnDestroy()
        {
            All.Remove(this);
            if (All.Count == 0 && s_listening)
            {
                s_listening = false;
                GameEvents.Noise -= OnNoise;
                GameEvents.MatchStateChanged -= OnMatchState;
            }
        }

        /// <summary>A number from 0 to 1 of the lamp's own sequence.</summary>
        private float Draw()
        {
            _state = _state * 747796405u + 2891336453u;
            uint w = ((_state >> (int)((_state >> 28) + 4u)) ^ _state) * 277803737u;
            return ((w >> 22) ^ w) / 4294967296f;
        }

        // ---- hits ---------------------------------------------------------------------------------------------------------------

        public float ApplyDamage(ref DamageInfo info)
        {
            if (_fallen) return 0f;
            Vector3 dir = info.direction.sqrMagnitude > 1e-6f ? info.direction.normalized : Vector3.down;
            bool blast = info.type != DamageType.Bullet && info.amount > 25f;
            if (!_broken)
            {
                Break(info.point, dir);
                if (blast) Fall(dir, 3.5f);
            }
            else Fall(dir, blast ? 3.5f : 2.2f);
            return info.amount;
        }

        private static void OnNoise(NoiseEvent e)
        {
            if (e.type != NoiseType.Explosion) return;
            for (int i = All.Count - 1; i >= 0; i--)
            {
                var l = All[i];
                if (l == null || l._fallen || !l.isActiveAndEnabled && !l._broken && l.fault != LampFault.Steady) continue;
                Vector3 c = l.Centre();
                float d = Vector3.Distance(c, e.position);
                if (d > 7f) continue;
                Vector3 away = d > 0.05f ? (c - e.position) / d : Vector3.up;
                if (!l._broken) l.Break(c, away);
                if (d < 4f) l.Fall(away, Mathf.Lerp(6f, 2.5f, d / 4f));
                else l.Push(away, 30f);
            }
        }

        private static void OnMatchState(MatchStateEvent e)
        {
            if (e.current != MatchState.Countdown && e.current != MatchState.Warmup) return;
            for (int i = 0; i < All.Count; i++) if (All[i] != null) All[i].Restore();
        }

        private Vector3 Centre()
        {
            if (glow != null && glow.Length > 0 && glow[0] != null) return glow[0].bounds.center;
            return (body != null ? body : transform).position;
        }

        /// <summary>The glass breaks: a pop of light, sparks, then dark with a few sputters of the wiring.</summary>
        private void Break(Vector3 at, Vector3 dir)
        {
            _broken = true;
            enabled = true;
            _popUntil = Time.time + 0.07f;
            _sputters = 2 + (int)(Draw() * 4f);
            _nextSputter = Time.time + 0.25f + Draw() * 0.9f;
            Vector3 c = Centre();
            if (!KillcamDirector.IsPlaying)
            {
                Sparks(c);
            }
            Push(dir, 38f);
        }

        private void Sparks(Vector3 at)
        {
            var lib = LR2FxLibrary.Instance;
            if (lib != null && lib.packSparks != null) PackFx.Spawn(lib.packSparks, at, Quaternion.LookRotation(Vector3.down), 0.5f, 2.5f);
        }

        /// <summary>A lamp on a cord swings away from a hit.</summary>
        private void Push(Vector3 dir, float degreesPerSecond)
        {
            if (swinging == null || _fallen) return;
            Vector3 local = swinging.parent != null ? swinging.parent.InverseTransformDirection(dir) : dir;
            _swingVel += new Vector2(local.z, -local.x) * degreesPerSecond;
            enabled = true;
        }

        /// <summary>The fixture is torn off and falls.</summary>
        private void Fall(Vector3 dir, float speed)
        {
            if (_fallen || body == null) return;
            _fallen = true;
            if (lamp != null) lamp.enabled = false;
            if (mounts != null) for (int i = 0; i < mounts.Length; i++) if (mounts[i] != null) mounts[i].enabled = false;
            body.SetParent(transform.parent, true);
            body.gameObject.layer = LR2Layers.Debris;          // lies on the floor, does not stop soldiers or bullets
            _rb = body.gameObject.GetComponent<Rigidbody>();
            if (_rb == null) _rb = body.gameObject.AddComponent<Rigidbody>();
            _rb.isKinematic = false;
            _rb.mass = 2.5f;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;  // B290: physics runs 50 times a second; drawn smooth in between
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            _rb.linearVelocity = dir * speed + Vector3.down * 0.5f;
            _rb.angularVelocity = new Vector3(Draw() - 0.5f, Draw() - 0.5f, Draw() - 0.5f) * 9f;
            if (!KillcamDirector.IsPlaying) Sparks(Centre());
            Show(0f);
        }

        /// <summary>Whole again, at the start of a match.</summary>
        private void Restore()
        {
            if (!_broken && !_fallen) return;
            if (_fallen && body != null)
            {
                if (_rb != null) Destroy(_rb);
                _rb = null;
                body.SetParent(_bodyParent, false);
                body.localPosition = _bodyPos; body.localRotation = _bodyRot;
                body.gameObject.layer = _bodyLayer;
                if (mounts != null) for (int i = 0; i < mounts.Length; i++) if (mounts[i] != null) mounts[i].enabled = true;
            }
            _broken = _fallen = false;
            _swing = _swingVel = Vector2.zero;
            if (lamp != null) lamp.enabled = true;
            _level = _target = 1f; _lit = true; _flashes = 0; _kick = 0f;
            _until = Time.time + 1.5f + Draw() * 6f;
            _shown = -1f;
            Show(1f);
            enabled = !(fault == LampFault.Steady && swinging == null);
        }

        // ---- every frame --------------------------------------------------------------------------------------------------------

        private void Update()
        {
            float now = Time.time, dt = Time.deltaTime;
            if (swinging != null && !_fallen)
            {
                // what hits added: a pendulum of about 0.9 Hz that comes to rest in a few seconds
                _swingVel += (-_swing * 32f - _swingVel * 0.9f) * dt;
                _swing = Vector2.ClampMagnitude(_swing + _swingVel * dt, 55f);
                swinging.localRotation = _rest * Quaternion.Euler(Mathf.Sin(now * 1.31f + _slot) * swingDegrees + _swing.x, 0f,
                    Mathf.Sin(now * 1.07f + _slot * 2.1f) * swingDegrees * 0.6f + _swing.y);
            }
            if (_broken)
            {
                if (_fallen) { if (_rb != null && _rb.IsSleeping()) enabled = false; return; }
                if (now < _popUntil) { Show(2.4f); return; }          // the pop
                if (_sputters > 0 && now >= _nextSputter)
                {
                    _sputters--;
                    _nextSputter = now + 0.3f + Draw() * 1.6f;
                    _popUntil = now + 0.03f + Draw() * 0.04f;          // a short arc in the broken fitting
                    if (!KillcamDirector.IsPlaying && Draw() < 0.6f) Sparks(Centre());
                    Show(0.5f);
                    return;
                }
                Show(0f);
                if (_sputters <= 0 && swinging == null) enabled = false;
                return;
            }
            if (now < _dipUntil) { Show(0.18f + 0.12f * Mathf.PerlinNoise(now * 90f, _slot)); return; }
            if (_dipUntil > 0f)
            {
                _dipUntil = 0f;
                Show(fault == LampFault.Steady ? 1f : _level);
                if (fault == LampFault.Steady && swinging == null) { enabled = false; return; }
            }
            if (fault == LampFault.Steady) return;
            if (fault == LampFault.Beacon)
            {
                if (turning != null) turning.Rotate(0f, turnSpeed * dt, 0f, Space.Self);
                return;
            }
            // far lamps change every fourth frame only
            var cam = LR2Math.CachedMainCamera();
            if (cam != null && (transform.position - cam.transform.position).sqrMagnitude > 1600f && ((Time.frameCount + _slot) & 3) != 0) return;

            float ripple = 1f - 0.05f * Mathf.PerlinNoise(now * 23f, _slot * 7.3f) - 0.03f * Mathf.PerlinNoise(now * 3.1f, _slot * 1.7f + 4f);
            switch (fault)
            {
                case LampFault.Buzz:
                    if (now >= _until)
                    {
                        _lit = !_lit;                                           // a short dip, then even light for a while
                        _target = _lit ? 1f : 0.45f + Draw() * 0.25f;
                        _until = now + (_lit ? 4f + Draw() * 9f : 0.05f + Draw() * 0.09f);
                    }
                    break;
                case LampFault.Stutter:
                    if (now >= _until)
                    {
                        if (_lit && _flashes == 0)
                        {
                            _lit = false; _target = 0.02f;                      // out
                            _flashes = 3 + (int)(Draw() * 5f);
                            _until = now + 0.12f + Draw() * 0.5f;
                        }
                        else if (!_lit)
                        {
                            _lit = true;                                        // one strike of the starter
                            _flashes--;
                            _target = _flashes > 0 ? 0.3f + Draw() * 0.6f : 1f;
                            if (_flashes == 0) _kick = 0.22f;                   // it catches: a little too bright at first
                            _until = now + (_flashes > 0 ? 0.03f + Draw() * 0.07f : 3f + Draw() * 9f);
                        }
                        else
                        {
                            _lit = false; _target = 0.03f;                      // and out again between two strikes
                            _until = now + 0.04f + Draw() * 0.16f;
                        }
                    }
                    break;
                case LampFault.Dying:
                    if (now >= _until)
                    {
                        _lit = !_lit;
                        _target = _lit ? 0.7f + Draw() * 0.3f : 0.10f + Draw() * 0.12f;
                        _until = now + (_lit ? 0.04f + Draw() * Draw() * 0.5f : 0.15f + Draw() * 1.3f);
                    }
                    break;
            }
            _kick = Mathf.Max(0f, _kick - dt * 0.5f);
            // a tube needs a few hundredths of a second to come up and goes out faster
            float rate = _target > _level ? 60f : 90f;
            _level = Mathf.MoveTowards(_level, _target, rate * dt * Mathf.Max(0.05f, Mathf.Abs(_target - _level)) + dt * 2f);
            Show(_level * ripple * (1f + _kick));
        }

        private void Show(float level)
        {
            if (Mathf.Abs(level - _shown) < 0.004f) return;
            _shown = level;
            if (lamp != null) lamp.intensity = _full * level;
            if (glow == null) return;
            // the ends of a working tube that is out still glow a little; broken glass is dark
            Color c = glowColor * (glowNits * (_broken ? level : Mathf.Max(level, 0.015f)));
            _block.SetColor(EmissiveId, c);
            for (int i = 0; i < glow.Length; i++)
                if (glow[i] != null) glow[i].SetPropertyBlock(_block);
        }
    }

    /// <summary>
    /// The lamps of a map that were added for B285 hang under one object with this part. In an automated run without
    /// <c>-lr2Look</c> (the bot bench) they stay switched off, colliders included, so that such a run draws, costs and plays what
    /// it did before. <c>-lr2NoLamps</c> switches them off by hand, for a comparison.
    /// </summary>
    [DefaultExecutionOrder(-500)]
    public sealed class LR2LampSet : MonoBehaviour
    {
        private void Awake()
        {
            bool off = LR2RunFlags.HasFlag("-lr2NoLamps") || (LR2RunFlags.IsAutomatedRun && !LR2RunFlags.HasFlag("-lr2Look"));
            if (!off) { _hum = !LR2RunFlags.HasFlag(NoHumFlag); _cables = true; return; }
            for (int i = 0; i < transform.childCount; i++) transform.GetChild(i).gameObject.SetActive(false);
        }

        // ---- B293 B5 (user 12-18: "make the game audio much more realistic"): lamps hum ----------------------------------------
        // A burning lamp gives the hum of the mains (100 Hz and its multiples); a worn one buzzes on top of it. Faint: heard
        // within a few metres in a quiet moment, gone under gunfire (the ambience group is lowered by loud sound). Three voices
        // for the whole map go to the three burning lamps nearest to the listener; a lamp that flickers takes its hum with it.

        public const string NoHumFlag = "-lr2NoLampHum";
        private bool _cables;

        private void Start()
        {
            // B304: the torn, shorting cables beside the lamps (once per map; every lamp has woken by now)
            if (_cables && LR2ShortCircuit.Count == 0) LR2ShortCircuit.Populate();
        }
        private const int HumVoices = 3;
        private const float HumReach = 8f, HumLevel = 0.085f;
        private bool _hum;
        private AudioSource[] _voices;
        private LR2Lamp[] _on;
        private float _nextPick;
        private static AudioClip s_humClip, s_buzzClip;

        private void Update()
        {
            if (!_hum) return;
            if (_voices == null) BuildHum();
            Vector3 ear = LR2.Audio.LR2Audio.ListenerPosition;
            if (Time.unscaledTime >= _nextPick)
            {
                _nextPick = Time.unscaledTime + 0.3f;
                Pick(ear);
            }
            float group = LR2.Audio.LR2Audio.CategoryVolume(LR2.Audio.AudioCategory.Ambience);
            float k = 1f - Mathf.Exp(-30f * Time.unscaledDeltaTime);
            for (int i = 0; i < HumVoices; i++)
            {
                var lamp = _on[i];
                float want = lamp != null ? HumLevel * group * Mathf.Lerp(0.15f, 1f, lamp.Burning) * (lamp.Burning > 0.02f ? 1f : 0f) : 0f;
                var v = _voices[i];
                v.volume = Mathf.Lerp(v.volume, want, k);
                if (v.volume < 0.0008f && want <= 0f) { if (v.isPlaying) v.Stop(); }
                else if (!v.isPlaying) v.Play();
            }
        }

        private void Pick(Vector3 ear)
        {
            var lamps = LR2Lamp.Lamps;
            // keep a lamp that still qualifies in its voice, so a hum does not jump from one voice to another
            for (int i = 0; i < HumVoices; i++)
                if (_on[i] != null && (_on[i].Burning <= 0f && _on[i].Broken || (_on[i].Place - ear).sqrMagnitude > HumReach * HumReach)) _on[i] = null;
            for (int i = 0; i < HumVoices; i++)
            {
                if (_on[i] != null) continue;
                LR2Lamp best = null;
                float near = HumReach * HumReach;
                for (int n = 0; n < lamps.Count; n++)
                {
                    var l = lamps[n];
                    if (l == null || l.Broken || !l.isActiveAndEnabled && l.Burning <= 0f) continue;
                    if (System.Array.IndexOf(_on, l) >= 0) continue;
                    float d = (l.Place - ear).sqrMagnitude;
                    if (d < near) { near = d; best = l; }
                }
                if (best == null) break;
                _on[i] = best;
                _voices[i].transform.position = best.Place;
                _voices[i].clip = best.Faulty ? s_buzzClip : s_humClip;
                // each lamp starts somewhere else in the loop, so two of them do not beat as one
                _voices[i].timeSamples = (int)((uint)Mathf.Abs(Mathf.RoundToInt((best.Place.x * 31f + best.Place.z * 17f) * 1000f)) % (uint)_voices[i].clip.samples);
            }
            for (int i = 0; i < HumVoices; i++)
                if (_on[i] != null) _voices[i].transform.position = _on[i].Place;
        }

        private void BuildHum()
        {
            if (s_humClip == null) s_humClip = HumClip("LR2_LampHum", 0f);
            if (s_buzzClip == null) s_buzzClip = HumClip("LR2_LampBuzz", 0.34f);
            _voices = new AudioSource[HumVoices];
            _on = new LR2Lamp[HumVoices];
            for (int i = 0; i < HumVoices; i++)
            {
                var go = new GameObject("LampHum" + i);
                go.transform.SetParent(transform, false);
                var a = go.AddComponent<AudioSource>();
                a.playOnAwake = false;
                a.loop = true;
                a.spatialBlend = 1f;
                a.rolloffMode = AudioRolloffMode.Linear;
                a.minDistance = 0.5f;
                a.maxDistance = HumReach;
                a.dopplerLevel = 0f;
                a.priority = 220;
                a.volume = 0f;
                _voices[i] = a;
            }
        }

        /// <summary>Two seconds that loop without a seam: every part is a whole number of waves long. The hum: 100, 200 and
        /// 300 Hz. The buzz: twenty-four tones between 2.4 and 6 kHz whose strength beats 100 times a second, as an arc does.</summary>
        private static AudioClip HumClip(string name, float buzz)
        {
            const int sr = 44100, n = sr * 2;
            var data = new float[n];
            uint h = 2930005u;
            var f = new float[24];
            var ph = new float[24];
            for (int k = 0; k < 24; k++)
            {
                h ^= h << 13; h ^= h >> 17; h ^= h << 5;
                f[k] = 2400f + Mathf.Floor((h % 7200u) * 0.5f);               // steps of half a hertz: whole waves in 2 s
                h ^= h << 13; h ^= h >> 17; h ^= h << 5;
                ph[k] = (h % 6283u) * 0.001f;
            }
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float hum = Mathf.Sin(2f * Mathf.PI * 100f * t) * 0.5f + Mathf.Sin(2f * Mathf.PI * 200f * t + 0.6f) * 0.24f + Mathf.Sin(2f * Mathf.PI * 300f * t + 1.9f) * 0.1f;
                float arc = 0f;
                if (buzz > 0f)
                {
                    for (int k = 0; k < 24; k++) arc += Mathf.Sin(2f * Mathf.PI * f[k] * t + ph[k]);
                    float beat = Mathf.Abs(Mathf.Sin(2f * Mathf.PI * 50f * t));
                    arc *= buzz * 0.14f * beat * beat;
                }
                data[i] = Mathf.Clamp(hum * 0.8f + arc, -0.98f, 0.98f);
            }
            var clip = AudioClip.Create(name, n, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetHum() { s_humClip = null; s_buzzClip = null; }
    }
}
