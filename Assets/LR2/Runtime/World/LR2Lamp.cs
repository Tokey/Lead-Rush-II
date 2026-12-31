using System.Collections.Generic;
using LR2.Audio;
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

        // GameEvents drops its listeners at the same moment; a flag left over from the last session would keep the lamps deaf
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { All.Clear(); s_listening = false; s_colourMode = -1; NightGain = 1f; NightReach = 1f; }

        private MaterialPropertyBlock _block;
        private float _range, _full, _level = 1f, _shown = -1f, _until, _target = 1f, _kick;
        private float _dipUntil;   // B304: a short in the torn cable beside the lamp drops it for an instant

        /// <summary>B304: the torn cable beside this lamp shorts: the lamp drops for <paramref name="seconds"/>.</summary>
        internal void Dip(float seconds)
        {
            if (_broken || _fallen) return;
            _dipUntil = Time.time + seconds;
            enabled = true;
        }

        /// <summary>B440: a great explosion's shock front reaches this lamp; shakes/flickers it, and breaks/drops it near the blast.</summary>
        internal void ShockWave(Vector3 from, float dist, float maxShakeDist, float breakDist, bool authority, Combatant by)
        {
            if (_fallen) return;
            Vector3 c = Centre();
            Vector3 away = dist > 0.05f ? (c - from) / dist : Vector3.up;
            if (dist <= maxShakeDist)
            {
                float k = 1f - Mathf.Clamp01(dist / Mathf.Max(0.1f, maxShakeDist));
                Push(away, Mathf.Lerp(18f, 95f, k));
                Dip(Mathf.Lerp(0.15f, 0.75f, k));
            }
            if (!authority || NetWorld.Holds(this) || dist > breakDist) return;
            if (!_broken) Break(c, away, "by=blast", by);
            if (dist <= breakDist * 0.65f) Fall(away, Mathf.Lerp(6.5f, 2.8f, dist / Mathf.Max(0.1f, breakDist * 0.65f)), "by=blast", by);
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

        /// <summary>For a replay: dark, without the pop and the sparks. A fallen lamp is marked, or the next blast near it lets it
        /// fall out of the air.</summary>
        internal void ShowBroken(bool fallen)
        {
            _broken = true;
            _fallen = fallen;
            _sputters = 0;
            _popUntil = 0f;
        }

        public bool Broken => _broken;
        public bool CanBeDamaged => !_fallen;

        // B293 B5: what the hum of the lamps needs
        internal static List<LR2Lamp> Lamps => All;
        /// <summary>How brightly it burns now, 0 when the glass is broken.</summary>
        internal float Burning => _broken || _fallen ? 0f : Mathf.Clamp01(_shown);
        internal bool Faulty => fault == LampFault.Buzz || fault == LampFault.Stutter || fault == LampFault.Dying;
        internal Vector3 Place => Centre();
        /// <summary>B420: the colour its glass burns in.</summary>
        internal Color GlowColour => glowColor;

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
        // 12-19 (user: "some of the colored lights makes no sense... make sure if u put a light, it makes sense"): the colour comes
        // from what the fixture is. Before, every lamp drew from one palette, so a fluorescent tube could burn sodium orange and the
        // red warning beacon could turn blue. Now: a wall pack (the yard and street light of the maps) is sodium, sodium yellow,
        // amber or now and then mercury blue-white; a bare bulb on a cord is warm incandescent, newer or older; a tube is
        // fluorescent white, some cool white; the beacon keeps its red. What is left of each weight stays as the builder made it.
        // 12-26: the colours of real lamps (sodium about 2000 K); the deepest ones were near 1500 K and lit the ground like paint
        private static readonly (Color c, float weight)[] WallPalette =
        {
            (LR2LightLook.Lamps ? new Color(1f, 0.60f, 0.22f) : new Color(1f, 0.50f, 0.12f), 0.34f),     // high-pressure sodium
            (LR2LightLook.Lamps ? new Color(1f, 0.72f, 0.34f) : new Color(1f, 0.68f, 0.22f), 0.22f),     // sodium yellow
            (LR2LightLook.Lamps ? new Color(1f, 0.56f, 0.18f) : new Color(1f, 0.38f, 0.06f), 0.10f),     // amber
            (LR2LightLook.Lamps ? new Color(0.70f, 0.83f, 1f) : new Color(0.62f, 0.78f, 1f), 0.12f),     // mercury vapour, blue-white
        };
        private static readonly (Color c, float weight)[] BulbPalette =
        {
            (new Color(1f, 0.70f, 0.40f), 0.30f),     // warm incandescent
            (LR2LightLook.Lamps ? new Color(1f, 0.63f, 0.32f) : new Color(1f, 0.58f, 0.26f), 0.20f),     // an old bulb, deeper amber
        };
        private static readonly (Color c, float weight)[] TubePalette =
        {
            (new Color(0.86f, 0.94f, 1f), 0.25f),     // cool-white tube
        };

        /// <summary>What kind of fixture this is, from the name the map builder gave it (Lamp_Tube_3 and so on).</summary>
        private enum Fixture { Other, Tube, Cage, Wall, Beacon }

        private Fixture Kind
        {
            get
            {
                if (fault == LampFault.Beacon) return Fixture.Beacon;
                string n = name;
                if (n.StartsWith("Lamp_Tube", System.StringComparison.Ordinal)) return Fixture.Tube;
                if (n.StartsWith("Lamp_Cage", System.StringComparison.Ordinal)) return Fixture.Cage;
                if (n.StartsWith("Lamp_Wall", System.StringComparison.Ordinal)) return Fixture.Wall;
                return Fixture.Other;
            }
        }
        private const float Light = 1.6f;      // apparent brightness of a coloured lamp, over a white one of the same power
        private const float Brighter = 1.6f;   // every lamp (12-19: 1.3; 12-19 later, user: "the powered lights, make them brigherts a bit")
        private static float Boost(Color c) => Light / Mathf.Max(0.2f, 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b);
        private static int s_colourMode = -1;

        private void Colourise()
        {
            if (s_colourMode < 0) s_colourMode = Mathf.Clamp(Mathf.RoundToInt(LR2RunFlags.Number("-lr2LampColor", 1f)), 0, 2);
            if (s_colourMode == 0 || lamp == null) return;
            var palette = Kind switch { Fixture.Wall => WallPalette, Fixture.Cage => BulbPalette, Fixture.Tube => TubePalette, _ => null };
            if (palette == null) return;              // the beacon and anything unknown keep the builder's colour
            Vector3 p = transform.position;
            uint h = (uint)(Mathf.RoundToInt(p.x * 31f) * 2654435761u ^ Mathf.RoundToInt(p.z * 37f) * 2246822519u ^ Mathf.RoundToInt(p.y * 41f) * 3266489917u);
            h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
            float pick = (h & 0xffff) / 65536f, total = 0f;
            foreach (var e in palette) total += e.weight;
            pick *= s_colourMode == 2 ? total : 1f;      // mode 2: every lamp coloured
            foreach (var e in palette)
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
            if (lamp != null) { _full = lamp.intensity * Brighter; _range = lamp.range; }
            glowNits *= Brighter;
            Colourise();
            Vector3 p = transform.position;
            _state = (uint)(Mathf.RoundToInt(p.x * 97f) * 73856093 ^ Mathf.RoundToInt(p.y * 89f) * 19349663 ^ Mathf.RoundToInt(p.z * 83f) * 83492791) | 1u;
            // 12-19: the light the fixture throws has its pattern (cage bars, wall-pack hood and prisms, tube bands, fresnel rings)
            var cookie = Kind switch
            {
                Fixture.Cage => LR2LampCookies.Kind.Cage, Fixture.Wall => LR2LampCookies.Kind.Wall,
                Fixture.Tube => LR2LampCookies.Kind.Tube, Fixture.Beacon => LR2LampCookies.Kind.Beacon, _ => (LR2LampCookies.Kind)(-1),
            };
            if ((int)cookie >= 0) _full *= LR2LampCookies.Apply(lamp, cookie, _state);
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
            if (_fallen || NetWorld.Holds(this)) return 0f;      // B329: on a client of a network match the server says when it breaks (NetBreak)
            Vector3 dir = info.direction.sqrMagnitude > 1e-6f ? info.direction.normalized : Vector3.down;
            bool blast = info.type != DamageType.Bullet && info.amount > 25f;
            string by = info.type == DamageType.Bullet ? "by=bullet" : "by=blast";
            if (!_broken)
            {
                Break(info.point, dir, by, info.attacker);
                if (blast) Fall(dir, 3.5f, by, info.attacker);
            }
            else Fall(dir, blast ? 3.5f : 2.2f, by, info.attacker);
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
                if (NetWorld.Holds(l)) { l.Push(away, 30f); continue; }
                if (!l._broken) l.Break(c, away, "by=blast", e.source);
                if (d < 4f) l.Fall(away, Mathf.Lerp(6f, 2.5f, d / 4f), "by=blast", e.source);
                else l.Push(away, 30f);
            }
        }

        private static void OnMatchState(MatchStateEvent e)
        {
            if (e.current != MatchState.Countdown && e.current != MatchState.Warmup) return;
            if (NetWorld.On) return;       // the map of a network match is always fresh, and this word can come after the server's first broken lamp
            for (int i = 0; i < All.Count; i++) if (All[i] != null) All[i].Restore();
        }

        private Vector3 Centre()
        {
            if (glow != null && glow.Length > 0 && glow[0] != null) return glow[0].bounds.center;
            return (body != null ? body : transform).position;
        }

        // ---- what holds it (12-19, user: "there are floating lights") ------------------------------------------------------------

        private static readonly RaycastHit[] s_hits = new RaycastHit[8];
        internal bool Fallen => _fallen;

        /// <summary>
        /// True when the wall behind a wall lamp, the ceiling over a tube or a cage lamp, or the top under a beacon is there. The lamps
        /// were placed against the maps as they stood then; a later change of a map, or a wall that breaks in play, can take that
        /// away and leave the fixture in the air. Its own colliders do not count.
        /// </summary>
        internal bool Held()
        {
            Vector3 p = transform.position, f = transform.forward, from, dir;
            float len;
            switch (Kind)
            {
                case Fixture.Wall: from = p + f * 0.04f; dir = -f; len = 0.3f; break;
                case Fixture.Cage: from = p - Vector3.up * 0.06f; dir = Vector3.up; len = 0.4f; break;
                case Fixture.Tube: from = p + Vector3.up * 0.04f; dir = Vector3.up; len = 4f; break;   // up its rods to the ceiling
                case Fixture.Beacon: from = p + Vector3.up * 0.06f; dir = Vector3.down; len = 0.4f; break;
                default: return true;
            }
            int n = Physics.RaycastNonAlloc(from, dir, s_hits, len, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = s_hits[i].collider;
                if (c == null || c.transform.IsChildOf(transform) || (body != null && c.transform.IsChildOf(body))) continue;
                return true;
            }
            return false;
        }

        /// <summary>
        /// 12-19 (user: "the floating lights those are lame"): Proving Grounds' wall tops were shot away in bites after its lamps were
        /// placed (B253). The bites are drawn only (the colliders kept the whole wall), so a lamp could hang beside a bite with
        /// nothing drawn around it while <see cref="Held"/> still found the wall. This reads the drawn wall: the highest point of the
        /// wall's mesh within 30 cm to either side of the lamp. A lamp whose top is less than 30 cm under it moves down to 45 cm
        /// under it; with no room for that (under 2.1 m over the floor) it answers false and the lamp is taken out.
        /// </summary>
        internal bool UnderDrawnTop()
        {
            if (Kind != Fixture.Wall) return true;
            Vector3 p = transform.position, n = transform.forward, along = Vector3.Cross(Vector3.up, n);
            int hits = Physics.RaycastNonAlloc(p + n * 0.04f, -n, s_hits, 0.3f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore);
            Collider wall = null;
            for (int i = 0; i < hits; i++)
            {
                var c = s_hits[i].collider;
                if (c != null && !c.transform.IsChildOf(transform) && (body == null || !c.transform.IsChildOf(body))) { wall = c; break; }
            }
            if (wall == null || !wall.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null || !mf.sharedMesh.isReadable) return true;
            var verts = mf.sharedMesh.vertices;
            var m = mf.transform.localToWorldMatrix;
            float top = float.MinValue;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 w = m.MultiplyPoint3x4(verts[i]) - p;
                if (Mathf.Abs(Vector3.Dot(w, along)) > 0.3f || Mathf.Abs(Vector3.Dot(w, n)) > 0.8f) continue;
                if (w.y > top) top = w.y;
            }
            if (top == float.MinValue) return true;          // nothing of the drawn wall beside it: leave it to Held
            const float lampTop = 0.12f;                    // the hood over the lamp's middle
            if (top >= lampTop + 0.3f) return true;          // whole wall above it
            float drop = lampTop + 0.45f - top;              // down to 45 cm under the drawn top
            if (!Physics.Raycast(p + Vector3.up * 0.1f, Vector3.down, out var floor, 8f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)
                || floor.distance - 0.1f - drop < 2.1f) return false;
            transform.position = p - Vector3.up * drop;     // the body, light and glass are under the root and go with it
            Debug.Log($"[LR2] Lamps: {name} moved down {drop:0.00} m under the broken top of {wall.name}");
            return true;
        }

        /// <summary>What held it is gone in play: the glass breaks and the fixture drops.</summary>
        internal void LoseHold()
        {
            if (_fallen) return;
            Vector3 away = Kind == Fixture.Wall ? transform.forward : Vector3.down;
            if (!_broken) Break(Centre(), away, "by=wall", null);
            Fall(away, Kind == Fixture.Wall ? 1.2f : 0.3f, "by=wall", null);
        }

        /// <summary>Held by nothing from the start: the lamp is taken out of the map before anyone sees it.</summary>
        internal void Retire()
        {
            All.Remove(this);
            Destroy(gameObject);
        }

        /// <summary>For the match log: what a lamp lights is what a player can see, and its state cannot be worked out later.</summary>
        private void LogLamp(string type, string by, Combatant actor)
        {
            if (!GameEvents.WorldLogWanted) return;
            NetWorld.Row(new WorldLogEvent { type = type, actor = actor, position = Centre(), item = WallBreach.PathOf(transform, true), extra = by });
        }

        private static bool? s_lampAudio;
        private static bool LampAudioEnabled => s_lampAudio ??= !LR2RunFlags.HasFlag("-lr2NoLampAudio");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetLampAudio() { s_lampAudio = null; }

        /// <summary>The glass breaks: a pop of light, sparks, then dark with a few sputters of the wiring.</summary>
        private void Break(Vector3 at, Vector3 dir, string by, Combatant actor)
        {
            LogLamp("LAMP_BREAK", by, actor);
            if (NetWorld.Decides) NetWorld.Broken(this, false, dir, 0f, by, actor);
            _broken = true;
            enabled = true;
            _popUntil = Time.time + 0.07f;
            _sputters = 2 + (int)(Draw() * 4f);
            _nextSputter = Time.time + 0.25f + Draw() * 0.9f;
            Vector3 c = Centre();
            if (!KillcamDirector.IsPlaying)
            {
                Sparks(c);
                if (LampAudioEnabled)
                {
                    LR2BreakSounds.Play(SurfaceType.Glass, c, Vector3.one * 0.45f);
                    var zap = LR2ShortCircuit.Zap();
                    if (zap != null) LR2Audio.PlayClip(zap, c, 0.55f, 0.92f + LR2QolAudio.Next() * 0.16f, 2f, 24f, 1f, AudioCategory.Sfx, 110);
                }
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
        private void Fall(Vector3 dir, float speed, string by, Combatant actor)
        {
            if (_fallen || body == null) return;
            LogLamp("LAMP_FALL", by, actor);
            if (NetWorld.Decides) NetWorld.Broken(this, true, dir, speed, by, actor);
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
            if (LampAudioEnabled)
            {
                if (!KillcamDirector.IsPlaying)
                {
                    var zap = LR2ShortCircuit.Zap();
                    if (zap != null) LR2Audio.PlayClip(zap, Centre(), 0.45f, 0.90f + LR2QolAudio.Next() * 0.18f, 2f, 24f, 1f, AudioCategory.Sfx, 110);
                }
                if (!body.gameObject.TryGetComponent<LampFallAudio>(out _)) body.gameObject.AddComponent<LampFallAudio>();
            }
            if (!KillcamDirector.IsPlaying) Sparks(Centre());
            Show(0f);
        }

        private sealed class LampFallAudio : MonoBehaviour
        {
            private int _hits;
            private float _lastHit = -1f;

            private void OnCollisionEnter(Collision c)
            {
                float speed = c.relativeVelocity.magnitude;
                if (_hits >= 2 || speed < 0.9f || Time.time - _lastHit < 0.08f) return;
                _lastHit = Time.time;
                var sl = SurfaceLibrary.Instance;
                var fx = sl != null ? sl.Get(SurfaceType.Metal) : null;
                if (fx == null || fx.impactSound == null || !fx.impactSound.IsValid) return;
                Vector3 pt = c.contactCount > 0 ? c.GetContact(0).point : transform.position;
                LR2QolAudio.PlaySet(fx.impactSound, pt, Mathf.Clamp(speed / 5f, 0.25f, 1f) * (_hits == 0 ? 1f : 0.45f));
                _hits++;
            }
        }

        /// <summary>B329: the server of a network match says that the glass broke or that the fixture fell.</summary>
        internal void NetBreak(bool fell, Vector3 dir, float speed, string by, Combatant actor)
        {
            if (_block == null) return;      // switched off on this PC
            if (fell) Fall(dir, speed, by, actor);
            else if (!_broken) Break(Centre(), dir, by, actor);
        }

        /// <summary>It broke before this PC came into the match: dark, or gone, without a sound. Its row for the match log.</summary>
        internal WorldLogEvent NetGone(bool fell, string by)
        {
            var row = new WorldLogEvent { type = fell ? "LAMP_FALL" : "LAMP_BREAK", position = Centre(), item = WallBreach.PathOf(transform, true), extra = by };
            ShowBroken(fell);
            if (fell) gameObject.SetActive(false);
            else if (_block != null) Show(0f);
            return row;
        }

        /// <summary>Whole again, at the start of a match.</summary>
        internal void Restore()     // also called by the replay (TelemetryMatchReplayer.World)
        {
            if (!_broken && !_fallen) return;
            if (_fallen && body != null)
            {
                if (body.TryGetComponent<LampFallAudio>(out var lfa)) Destroy(lfa);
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
                    if (LampAudioEnabled && !KillcamDirector.IsPlaying)
                    {
                        var zap = LR2ShortCircuit.Zap();
                        if (zap != null) LR2Audio.PlayClip(zap, Centre(), 0.28f, 0.95f + LR2QolAudio.Next() * 0.22f, 1.5f, 18f, 1f, AudioCategory.Sfx, 130);
                    }
                    Show(0.5f);
                    return;
                }
                Show(0f);
                if (_sputters <= 0 && swinging == null) enabled = false;
                return;
            }
            if (now < _dipUntil) { Show(Mathf.PerlinNoise(now * 90f, _slot) > 0.62f ? 0.85f : 0f); return; }   // the short: hard off, a strike or two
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
                        _lit = !_lit;                                           // a short drop out, then even light for a while
                        _target = _lit ? 1f : 0f;                               // 12-19 (user): a flicker goes fully dark
                        _until = now + (_lit ? 4f + Draw() * 9f : 0.05f + Draw() * 0.09f);
                    }
                    break;
                case LampFault.Stutter:
                    if (now >= _until)
                    {
                        if (_lit && _flashes == 0)
                        {
                            _lit = false; _target = 0f;                         // out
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
                            _lit = false; _target = 0f;                         // and out again between two strikes
                            _until = now + 0.04f + Draw() * 0.16f;
                        }
                    }
                    break;
                case LampFault.Dying:
                    if (now >= _until)
                    {
                        _lit = !_lit;
                        _target = _lit ? 0.7f + Draw() * 0.3f : 0f;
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

        /// <summary>12-19 (user: "super dark when its not [sunny] so the lights ... pops"): every lamp burns up to this much brighter
        /// in the dark (WeatherSystem.Night); LR2LampSet sets it and shows each lamp again when it moves.</summary>
        internal static float NightGain = 1f;
        /// <summary>12-26: how much farther the light reaches in the dark, so that a lamp lays a real pool on the ground.</summary>
        internal static float NightReach = 1f;
        private float _asked = 1f;
        internal void Reshow() { _shown = -1f; Show(_asked); }

        private void Show(float level)
        {
            _asked = level;
            float thrown = level * NightGain;   // the light only: brighter glass turned every bulb into a white ball
            if (Mathf.Abs(thrown - _shown) < 0.004f) return;
            _shown = thrown;
            if (lamp != null) { lamp.intensity = _full * thrown; lamp.range = _range * NightReach; }
            if (glow == null) return;
            // 12-19 (user: "flickering lights should completely turn off"): out is out, the glass goes dark with the light
            Color c = glowColor * (glowNits * (LR2LightLook.Pools ? level : thrown));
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
            bool off = !NetWorld.On && (LR2RunFlags.HasFlag("-lr2NoLamps") || (LR2RunFlags.IsAutomatedRun && !LR2RunFlags.HasFlag("-lr2Look")));
            if (!off) { _hum = !LR2RunFlags.HasFlag(NoHumFlag); _cables = true; _live = true; return; }
            for (int i = 0; i < transform.childCount; i++) transform.GetChild(i).gameObject.SetActive(false);
        }

        // ---- B293 B5 (user 12-18: "make the game audio much more realistic"): lamps hum ----------------------------------------
        // A burning lamp gives the hum of the mains (100 Hz and its multiples); a worn one buzzes on top of it. Faint: heard
        // within a few metres in a quiet moment, gone under gunfire (the ambience group is lowered by loud sound). Three voices
        // for the whole map go to the three burning lamps nearest to the listener; a lamp that flickers takes its hum with it.

        public const string NoHumFlag = "-lr2NoLampHum";
        private bool _cables;

        private bool _live;
        private int _holdIdx;
        private float _nextHoldCheck;

        private System.Collections.IEnumerator Start()
        {
            if (!_live) yield break;
            yield return null;                  // the breakable walls and what is added at runtime have set up
            Physics.SyncTransforms();
            RetireUnheld();
            // B304: the torn, shorting cables beside the lamps (once per map; every lamp has woken by now)
            if (_cables && LR2ShortCircuit.Count == 0) LR2ShortCircuit.Populate();
        }

        /// <summary>12-19 (user: "there are floating lights"): a lamp of this map with no wall or ceiling where it is fixed is
        /// taken out, and the log names it.</summary>
        private void RetireUnheld()
        {
            var lamps = LR2Lamp.Lamps;
            var gone = new System.Text.StringBuilder();
            int n = 0, total = 0;
            for (int i = lamps.Count - 1; i >= 0; i--)
            {
                var l = lamps[i];
                if (l == null || !l.gameObject.activeInHierarchy || !l.transform.IsChildOf(transform)) continue;
                total++;
                if (l.Held() && l.UnderDrawnTop()) continue;
                n++;
                Vector3 p = l.transform.position;
                gone.Append($" {l.name} ({p.x:0.0}, {p.y:0.0}, {p.z:0.0})");
                l.Retire();
            }
            Debug.Log(n == 0 ? $"[LR2] Lamps: all {total} are held by a wall or a ceiling"
                             : $"[LR2] Lamps: {n} of {total} had nothing holding them and are left out:{gone}");
        }

        /// <summary>A few lamps every tenth of a second (each about once a second): one whose wall or ceiling broke away falls.</summary>
        private void CheckHolds()
        {
            var lamps = LR2Lamp.Lamps;
            int count = lamps.Count;
            for (int k = 0; k < 3 && count > 0; k++)
            {
                _holdIdx = (_holdIdx + 1) % count;
                var l = lamps[_holdIdx];
                if (l == null || l.Fallen || !l.gameObject.activeInHierarchy) continue;
                if (!l.Held()) l.LoseHold();
            }
        }
        private const int HumVoices = 3;
        private const float HumReach = 8f, HumLevel = 0.085f;
        private bool _hum;
        private AudioSource[] _voices;
        private LR2Lamp[] _on;
        private float _nextPick;
        private static AudioClip s_humClip, s_buzzClip;

        // 1.7 cost 1.2 ms a frame on Foundry (more of the screen for every lamp); 1.35 keeps most of the pool
        private static float? s_lampReach;
        private static float LampReach => s_lampReach ??= LR2RunFlags.Number("-lr2LampReach", 1.35f);
        private static float? s_nightLamps;
        private static float NightLamps => s_nightLamps ??= LR2RunFlags.Number("-lr2NightLamps", LR2LightLook.Pools ? 2f : LR2LightLook.Lamps ? 1f : 1.5f);

        private void Update()
        {
            if (_live && Time.time >= _nextHoldCheck && !NetWorld.Shows) { _nextHoldCheck = Time.time + 0.1f; CheckHolds(); }
            if (_live)
            {
                float gain = Mathf.Lerp(1f, NightLamps, WeatherSystem.Night);
                if (Mathf.Abs(gain - LR2Lamp.NightGain) > 0.02f || (gain == 1f && LR2Lamp.NightGain != 1f))
                {
                    LR2Lamp.NightGain = gain;
                    LR2Lamp.NightReach = LR2LightLook.Pools ? Mathf.Lerp(1f, LampReach, WeatherSystem.Night) : 1f;
                    var all = LR2Lamp.Lamps;
                    for (int i = 0; i < all.Count; i++) if (all[i] != null && !all[i].Fallen) all[i].Reshow();
                }
            }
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
