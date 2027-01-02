using System.Collections.Generic;
using LR2.Audio;
using LR2.Combat;
using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.Game
{
    /// <summary>
    /// B252: the capture point as a machine (user 12-15: "instead of flag, make it something like a sci fi tower... with lights,
    /// flashing.... and sound playing"). A metal column that comes out of the ground where the zone is and goes back into it when
    /// the zone moves. Its lights and sounds say what the zone is doing, so it can be read from across the map and by ear:
    /// <list type="bullet">
    /// <item>nobody there: dim amber bars with a pulse that climbs the column every 2.4 s, a slow beacon, a low hum;</item>
    /// <item>being captured: the twelve bars fill from the ground up in the colour of the side that leads, the next bar flashes
    /// faster the further it is, with one beep per flash (high for the own side, low for the enemy), and the hum rises;</item>
    /// <item>contested: the two colours change places, two beams turn at the head, a two-tone alarm;</item>
    /// <item>captured: one white flash, a chord, and the tower sinks;</item>
    /// <item>the last eight seconds before the zone moves: a red beacon with a soft double blip.</item>
    /// </list>
    /// No light flashes more than three times a second (WCAG 2.2, 2.3.1).
    /// Everything is made at runtime from simple shapes. <see cref="FlagZoneVisuals"/> owns it and runs it; bots read only
    /// <see cref="FlagZoneController"/>. The column stops players and bullets, but only where the visuals are allowed, so the
    /// scripted runs of the bot bench have no new collider.
    /// </summary>
    public sealed class CaptureTower : MonoBehaviour
    {
        private const int Levels = 12, Sections = 3, BarsPerSection = Levels / Sections;
        private const float FootTop = 0.34f, SectionLength = 1.15f, Collapsed = 0.12f;
        private const float HeadHeight = 0.62f, AntennaHeight = 0.55f;
        private const float RiseSeconds = 1.5f, SinkSeconds = 1.15f, FlashSeconds = 0.5f;
        private const float WarningSeconds = 8f;
        private static readonly float[] Radius = { 0.30f, 0.25f, 0.20f };
        private static readonly Color Amber = new Color(1f, 0.62f, 0.16f);
        private static readonly Color Alert = new Color(1f, 0.16f, 0.10f);

        private static readonly int IdMain = Shader.PropertyToID("_MainTex");
        private static readonly int IdColor = Shader.PropertyToID("_Color");
        private static readonly int IdIntensity = Shader.PropertyToID("_Intensity");

        private enum Lamp { Bar, Strip, Foot, Core, Beacon }

        /// <summary>A run of vertices in the light mesh that share one colour.</summary>
        private struct LampRun
        {
            public Lamp kind;
            public int first, count, level, section;   // section -1 = foot, 3 = head
            public bool halo;
        }

        /// <summary>One column. There are two, so the old one can sink while the new one rises.</summary>
        private sealed class Body
        {
            public GameObject root;
            public Transform tf, head, ringA, ringB, beams, glint;
            public readonly Transform[] sections = new Transform[Sections];
            public readonly List<MeshRenderer> renderers = new List<MeshRenderer>(16);
            public MeshRenderer lightRenderer, beamRenderer, glintRenderer;
            public Mesh lightMesh, beamMesh, glintMesh;
            public Vector3[] rest, verts;
            public sbyte[] part;
            public Color32[] cols;
            public CapsuleCollider body;
            public AudioSource hum, alarm;
            public Vector3 ground;
            public float raised;          // 0 = in the ground, 1 = up
            public float reach = 1f;      // less than 1 under a low ceiling
            public float shownRaised = -1f;
            public float headY;
            public bool leaving, flash, sinkSounded, solid;
            public float time;            // since it started to come or to go
            public Color flashColor;
        }

        private readonly Body[] _bodies = new Body[2];
        private int _now;
        private Material _metalMat, _lightMat, _beamMat;
        private Texture2D _metalTex, _lampTex;
        private readonly List<LampRun> _runs = new List<LampRun>(128);
        private ParticleSystem _dust;
        private CaptureTowerSounds _sounds;
        private bool _built, _visible = true;
        private float _flashPhase, _beaconPhase, _contestTime, _hum, _lastProg;
        private bool _wasContested;
        private float _nextBodyCheck;
        private static readonly Collider[] s_near = new Collider[16];

        /// <summary>Height of the top of the head over the ground, now (m).</summary>
        public float TopHeight => _built ? Mathf.Max(0.5f, _bodies[_now].headY + HeadHeight) : 4.4f;

        /// <summary>How bright the lights are together, 0 to about 1.5; the zone's point light follows it.</summary>
        public float LightLevel { get; private set; }

        // ------------------------------------------------------------------ build

        public static CaptureTower Create(Transform parent, Shader unlit, Texture beamTex)
        {
            var lit = Shader.Find("HDRP/Lit");
            if (unlit == null || lit == null) return null;
            var go = new GameObject("CaptureTower");
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<CaptureTower>();
            t.Build(unlit, lit, beamTex);
            return t;
        }

        private void Build(Shader unlit, Shader lit, Texture beamTex)
        {
            _metalTex = BuildMetalTex();
            _lampTex = BuildLampTex();
            _metalMat = new Material(lit) { name = "CaptureTowerMetal" };
            _metalMat.SetTexture("_BaseColorMap", _metalTex);
            _metalMat.SetColor("_BaseColor", Color.white);
            _metalMat.SetFloat("_Metallic", 0.55f);
            _metalMat.SetFloat("_Smoothness", 0.46f);
            _lightMat = Glow(unlit, _lampTex, 3.4f);
            _beamMat = Glow(unlit, beamTex, 1.5f);

            var foot = FootMesh();
            var sections = new Mesh[Sections];
            for (int k = 0; k < Sections; k++) sections[k] = SectionMesh(k);
            var head = HeadMesh();
            var ringA = RingMesh(0.29f, 0.36f, 0.075f, 2, 130f);
            var ringB = RingMesh(0.40f, 0.445f, 0.045f, 3, 88f);
            for (int b = 0; b < 2; b++) _bodies[b] = BuildBody(b, foot, sections, head, ringA, ringB);
            BuildDust();
            _sounds = CaptureTowerSounds.Get();
            _built = true;
        }

        private static Material Glow(Shader unlit, Texture tex, float intensity)
        {
            var m = new Material(unlit);
            if (tex != null) m.SetTexture(IdMain, tex);
            m.SetColor(IdColor, Color.white);
            m.SetFloat(IdIntensity, intensity);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.One);
            m.SetFloat("_Cull", 0f);
            m.renderQueue = 3000;
            return m;
        }

        private Body BuildBody(int index, Mesh foot, Mesh[] sections, Mesh head, Mesh ringA, Mesh ringB)
        {
            var b = new Body { root = new GameObject("Tower_" + index) };
            b.tf = b.root.transform;
            b.tf.SetParent(transform, false);
            Part(b, "Foot", b.tf, foot, _metalMat, true);
            for (int k = 0; k < Sections; k++) b.sections[k] = Part(b, "Section_" + k, b.tf, sections[k], _metalMat, true).transform;
            b.head = Part(b, "Head", b.tf, head, _metalMat, true).transform;
            b.ringA = Part(b, "RingInner", b.head, ringA, _metalMat, false).transform;
            b.ringB = Part(b, "RingOuter", b.head, ringB, _metalMat, false).transform;
            b.ringA.localPosition = b.ringB.localPosition = new Vector3(0f, 0.35f, 0f);

            BuildLights(b, index == 0);
            b.lightRenderer = Part(b, "Lights", b.tf, b.lightMesh, _lightMat, false);

            b.beamMesh = BeamMesh();
            b.beamRenderer = Part(b, "Beams", b.head, b.beamMesh, _beamMat, false);
            b.beams = b.beamRenderer.transform;
            b.beams.localPosition = new Vector3(0f, 0.35f, 0f);
            b.beamRenderer.enabled = false;

            b.glintMesh = GlintMesh();
            b.glintRenderer = Part(b, "BeaconGlint", b.head, b.glintMesh, _lightMat, false);
            b.glint = b.glintRenderer.transform;
            b.glint.localPosition = new Vector3(0f, HeadHeight + AntennaHeight * 0.8f, 0f);

            var solid = new GameObject("TowerBody") { layer = LR2Layers.Default };
            solid.transform.SetParent(b.tf, false);
            b.body = solid.AddComponent<CapsuleCollider>();
            b.body.radius = 0.34f;
            b.body.enabled = false;
            solid.AddComponent<SurfaceIdentifier>().surface = SurfaceType.Metal;

            b.hum = Loop(b, "Hum", 3f, 26f);
            b.alarm = Loop(b, "Alarm", 6f, 55f);
            b.root.SetActive(false);
            return b;
        }

        private static AudioSource Loop(Body b, string name, float min, float max)
        {
            var go = new GameObject(name);
            go.transform.SetParent(b.tf, false);
            go.transform.localPosition = new Vector3(0f, 2.2f, 0f);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = true;
            s.spatialBlend = 1f;
            s.dopplerLevel = 0f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = min;
            s.maxDistance = max;
            s.priority = 96;
            s.volume = 0f;
            return s;
        }

        private static MeshRenderer Part(Body b, string name, Transform parent, Mesh mesh, Material mat, bool shadow)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = shadow;
            b.renderers.Add(r);
            return r;
        }

        private void BuildDust()
        {
            var lib = LR2.FX.LR2FxLibrary.Instance;
            if (lib == null || lib.smokeLit == null) return;
            LR2.FX.LR2ParticleLightSync.Ensure();
            var go = new GameObject("TowerDust");
            go.transform.SetParent(transform, false);
            go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            _dust = go.AddComponent<ParticleSystem>();
            _dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _dust.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.9f, 2.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.38f);
            main.startRotation = 0f;
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.62f, 0.55f, 0.45f, 0.16f), new Color(0.70f, 0.64f, 0.55f, 0.34f));
            main.gravityModifier = LR2World.DustGravityModifier(-0.01f);
            main.maxParticles = 60;
            var em = _dust.emission;
            em.rateOverTime = 0f;
            var shape = _dust.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 72f;
            shape.radius = 0.55f;
            var vel = _dust.velocityOverLifetime;
            vel.enabled = true;
            vel.speedModifier = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f, 0f, -3f), new Keyframe(0.4f, 0.3f, -0.8f, -0.8f), new Keyframe(1f, 0.08f, 0f, 0f)));
            var size = _dust.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 3.2f));
            var col = _dust.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var sheet = _dust.textureSheetAnimation;
            sheet.enabled = true;
            sheet.mode = ParticleSystemAnimationMode.Grid;
            sheet.numTilesX = Mathf.Max(1, lib.smokeLitTiles.x);
            sheet.numTilesY = Mathf.Max(1, lib.smokeLitTiles.y);
            sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.3f);
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 0.6f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = lib.smokeLit;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.maxParticleSize = 2f;
        }

        // ------------------------------------------------------------------ zone moved

        /// <summary>The zone is at a new place: the column there comes up, the one at the old place goes down.</summary>
        public void Place(Vector3 ground, bool initial)
        {
            if (!_built) return;
            if (!initial)
            {
                var old = _bodies[_now];
                if (old.root.activeSelf && !old.leaving)
                {
                    old.leaving = true;
                    old.time = 0f;
                    old.sinkSounded = false;
                    old.flash = Mathf.Abs(_lastProg) > 0.9f;
                    old.flashColor = FlagZoneVisuals.OwnerColor(_lastProg);
                    SetSolid(old, false);
                    old.alarm.Stop();
                    if (old.flash && _visible)
                        Say(old, _lastProg > 0f ? _sounds.Won : _sounds.Lost, 0.85f, 1f, 8f, 70f);
                }
                _now ^= 1;
            }
            var b = _bodies[_now];
            b.leaving = false;
            b.flash = false;
            b.time = 0f;
            b.ground = ground;
            b.raised = initial ? 1f : 0f;
            b.shownRaised = -1f;
            b.tf.position = ground;
            b.tf.rotation = Quaternion.identity;
            // under a roof the column comes out only as far as it fits
            float free = 99f;
            if (Physics.SphereCast(ground + Vector3.up * 1.0f, 0.3f, Vector3.up, out var hit, 6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                free = hit.distance + 1.3f;
            float full = FootTop + Sections * SectionLength + HeadHeight + AntennaHeight;
            float least = FootTop + Sections * Collapsed + HeadHeight + AntennaHeight;
            b.reach = Mathf.Clamp01((free - 0.15f - least) / (full - least));
            b.root.SetActive(_visible);
            SetSolid(b, false);
            _flashPhase = 0f;
            _lastProg = 0f;
            _wasContested = false;
            Pose(b);
            if (!initial && _visible)
            {
                Say(b, _sounds.Rise, 0.75f, 1f, 5f, 45f);
                Dust(ground, 26);
            }
        }

        public void SetVisible(bool on)
        {
            if (!_built || _visible == on) return;
            _visible = on;
            var b = _bodies[_now];
            b.root.SetActive(on);
            if (!on) SetSolid(b, false);
            _bodies[_now ^ 1].root.SetActive(false);
            _bodies[_now ^ 1].leaving = false;
        }

        private void Dust(Vector3 at, int n)
        {
            if (_dust == null) return;
            _dust.transform.position = at + Vector3.up * 0.05f;
            _dust.Emit(n);
        }

        private void Say(Body b, AudioClip clip, float volume, float pitch, float min, float max)
        {
            if (clip != null) LR2Audio.PlayClip(clip, b.tf.position + Vector3.up * 2.2f, volume, pitch, min, max, 1f, AudioCategory.Sfx, 70);
        }

        private static void SetSolid(Body b, bool on)
        {
            if (b.solid == on && b.body.enabled == on) return;
            b.solid = on;
            b.body.enabled = on;
        }

        // ------------------------------------------------------------------ per frame

        /// <param name="prog">-1 the enemy has it, 0 nobody, +1 the player's side has it.</param>
        public void Tick(float prog, FlagZoneController.ZoneState state, float rotationRemaining, Camera cam)
        {
            if (!_built || !_visible) return;
            float dt = Time.deltaTime, t = Time.time;
            _sounds.Poll();
            var b = _bodies[_now];
            b.time += dt;
            if (b.raised < 1f) b.raised = Mathf.Clamp01(b.time / RiseSeconds);
            Pose(b);
            if (!b.solid && b.raised >= 1f && t >= _nextBodyCheck)
            {
                _nextBodyCheck = t + 0.25f;
                if (!SoldierAt(b.ground)) SetSolid(b, true);
            }

            bool contested = state == FlagZoneController.ZoneState.Contested;
            bool moving = state == FlagZoneController.ZoneState.Capturing || state == FlagZoneController.ZoneState.Losing;
            bool warn = rotationRemaining < WarningSeconds && !contested;
            float abs = Mathf.Abs(prog);
            Color owner = abs > 0.02f ? FlagZoneVisuals.OwnerColor(prog) : Amber;
            if (contested && !_wasContested) _contestTime = t;
            _wasContested = contested;

            // the flash of the next bar, and a beep with it
            float rate = Mathf.Lerp(1.1f, 2.6f, abs);
            float before = _flashPhase;
            if (moving) _flashPhase += dt * rate;
            bool beat = moving && Mathf.Floor(_flashPhase) > Mathf.Floor(before);
            if (beat && b.raised > 0.6f)
            {
                bool mine = state == FlagZoneController.ZoneState.Capturing;
                Say(b, mine ? _sounds.BeepOwn : _sounds.BeepEnemy, mine ? 0.5f : 0.55f, 1f + 0.35f * abs, 5f, 42f);
            }
            float beaconRate = warn ? Mathf.Lerp(2.4f, 1.4f, rotationRemaining / WarningSeconds) : 0.8f;
            float beaconBefore = _beaconPhase;
            _beaconPhase += dt * beaconRate;
            if (warn && rotationRemaining > 0.2f && Mathf.Floor(_beaconPhase) > Mathf.Floor(beaconBefore)) Say(b, _sounds.Warn, 0.34f, 1f, 4f, 30f);

            Lights(b, t, prog, abs, owner, contested, moving, warn);
            Spin(b, dt, t, contested, warn, abs);
            Loops(b, dt, contested, moving, abs);
            Glint(b, cam, owner, warn);

            var old = _bodies[_now ^ 1];
            if (old.leaving) Leave(old, dt, t, cam);
            _lastProg = prog;
        }

        private void Leave(Body b, float dt, float t, Camera cam)
        {
            b.time += dt;
            float wait = b.flash ? FlashSeconds : 0f;
            float down = Mathf.Clamp01((b.time - wait) / SinkSeconds);
            if (b.time >= wait && !b.sinkSounded)
            {
                b.sinkSounded = true;
                Say(b, _sounds.Sink, 0.6f, 1f, 5f, 40f);
                Dust(b.ground, 16);
            }
            b.raised = 1f - down;
            Pose(b);
            float k = b.flash ? Mathf.Exp(-b.time / 0.22f) : 0f;        // one flash, not a series
            Color c = Color.Lerp(b.flash ? b.flashColor : Amber, Color.white, k);
            float bright = Mathf.Lerp(b.flash ? 0.8f : 0.3f, 1.5f, k) * (1f - 0.7f * down);
            foreach (var run in _runs) Paint(b, run, c, bright * Shown(b, run));
            b.lightMesh.SetColors(b.cols);
            b.hum.volume = Mathf.MoveTowards(b.hum.volume, 0f, dt * 0.6f);
            b.beamRenderer.enabled = false;
            b.glintRenderer.enabled = false;
            b.ringA.localRotation *= Quaternion.Euler(0f, 220f * dt, 0f);
            if (down >= 1f)
            {
                b.leaving = false;
                b.hum.Stop();
                b.root.SetActive(false);
            }
        }

        /// <summary>Puts the parts where the column is now: first the head and the foot out of the ground, then the sections out of each other.</summary>
        private void Pose(Body b)
        {
            if (Mathf.Approximately(b.shownRaised, b.raised)) return;
            b.shownRaised = b.raised;
            float emerge = Ease(b.raised / 0.35f);
            float collapsed = FootTop + Sections * Collapsed + HeadHeight + AntennaHeight;
            float sink = -(collapsed + 0.05f) * (1f - emerge);
            b.tf.position = b.ground + new Vector3(0f, sink, 0f);
            float top = FootTop;
            for (int k = 0; k < Sections; k++)
            {
                float e = Ease((b.raised - 0.28f - 0.17f * k) / 0.38f) * b.reach;
                top += Mathf.Lerp(Collapsed, SectionLength, e);
                b.sections[k].localPosition = new Vector3(0f, top - SectionLength, 0f);
            }
            b.head.localPosition = new Vector3(0f, top, 0f);
            b.headY = top + sink;
            for (int i = 0; i < b.rest.Length; i++)
            {
                int p = b.part[i];
                float y = p < 0 ? 0f : p < Sections ? b.sections[p].localPosition.y : top;
                b.verts[i] = new Vector3(b.rest[i].x, b.rest[i].y + y, b.rest[i].z);
            }
            b.lightMesh.SetVertices(b.verts, 0, b.verts.Length, MeshUpdateFlags.DontRecalculateBounds);
            float h = Mathf.Max(0.8f, top + HeadHeight);
            b.body.height = h;
            b.body.center = new Vector3(0f, h * 0.5f, 0f);
        }

        /// <summary>1 when the part of the column that carries the lamp is out, 0 while it is inside the one below.</summary>
        private static float Shown(Body b, in LampRun run)
        {
            if (run.section < 0 || run.section >= Sections) return 1f;
            float y = b.sections[run.section].localPosition.y;
            float under = run.section == 0 ? FootTop - SectionLength : b.sections[run.section - 1].localPosition.y;
            return Mathf.Clamp01((y - under) / SectionLength * 1.15f - 0.15f);
        }

        private void Lights(Body b, float t, float prog, float abs, Color owner, bool contested, bool moving, bool warn)
        {
            Color own = TeamUtil.FriendlyColor, foe = FlagZoneVisuals.OwnerColor(-1f);
            float filled = abs * Levels;
            float flash = Blip(_flashPhase - Mathf.Floor(_flashPhase), 0.5f);
            bool swap = Mathf.Repeat((t - _contestTime) / CaptureTowerSounds.AlarmSeconds, 1f) < 0.5f;
            float climb = Mathf.Repeat(t / 2.4f, 1f) * (Levels + 6) - 2f;
            float beacon = Blip(Mathf.Repeat(_beaconPhase, 1f), warn ? 0.5f : 0.28f);
            float sum = 0f;
            for (int r = 0; r < _runs.Count; r++)
            {
                var run = _runs[r];
                Color c = owner;
                float a = 0f;
                switch (run.kind)
                {
                    case Lamp.Bar:
                        if (contested)
                        {
                            bool mine = ((run.level / 2) & 1) == 0;
                            c = mine ? own : foe;
                            a = mine == swap ? 1.1f : 0.10f;
                        }
                        else
                        {
                            float wave = Mathf.Exp(-Mathf.Pow((run.level - climb) / 1.15f, 2f));
                            if (abs > 0.02f || moving)
                            {
                                if (run.level < Mathf.FloorToInt(filled)) a = 0.95f + 0.25f * wave;
                                else if (run.level == Mathf.FloorToInt(filled)) a = moving ? 0.12f + 1.0f * flash : 0.35f;
                                else a = 0.07f + 0.10f * wave;
                            }
                            else { c = Amber; a = 0.16f + 0.62f * wave; }
                        }
                        if (!run.halo) sum += a;
                        break;
                    case Lamp.Strip:
                        c = contested ? (swap ? own : foe) : owner;
                        a = contested ? 0.7f : moving ? 0.55f : 0.28f + 0.35f * abs;
                        break;
                    case Lamp.Foot:
                        c = contested ? (((run.level & 1) == 0) == swap ? own : foe) : owner;
                        a = contested ? 0.8f : 0.45f;
                        break;
                    case Lamp.Core:
                        c = contested ? Color.Lerp(own, foe, swap ? 0f : 1f) : owner;
                        a = contested ? 1.2f : 0.55f + 0.55f * abs + (moving ? 0.35f * flash : 0.12f * Mathf.Sin(t * 1.9f));
                        break;
                    case Lamp.Beacon:
                        c = warn ? Alert : contested ? Color.white : Color.Lerp(owner, Alert, 0.15f);
                        a = 0.08f + 1.3f * beacon;
                        break;
                }
                Paint(b, run, c, a * Shown(b, run));
            }
            b.lightMesh.SetColors(b.cols);
            LightLevel = Mathf.Lerp(LightLevel, (sum / (Levels * 3f)) * 1.1f + 0.25f * beacon, 1f - Mathf.Exp(-Time.deltaTime * 18f)) * b.raised;
        }

        /// <summary>Colour and brightness of one lamp. A bright lamp goes toward white in its middle, as a camera sees it.</summary>
        private static void Paint(Body b, in LampRun run, Color c, float a)
        {
            float hot = run.halo ? 0f : Mathf.Clamp01(a - 0.55f) * 0.55f;
            Color l = Color.Lerp(c, Color.white, hot).linear;
            if (run.halo) a = a * a * 0.34f;
            var px = (Color32)new Color(l.r, l.g, l.b, Mathf.Clamp01(a * 0.8f));
            for (int i = run.first, end = run.first + run.count; i < end; i++) b.cols[i] = px;
        }

        private void Spin(Body b, float dt, float t, bool contested, bool warn, float abs)
        {
            float speed = contested ? 150f : 22f + 120f * abs;
            b.ringA.localRotation *= Quaternion.Euler(0f, speed * dt, 0f);
            b.ringB.localRotation = Quaternion.Euler(9f * Mathf.Sin(t * 0.7f), -t * 26f, 9f * Mathf.Cos(t * 0.7f));
            // no air on the moon: a beam has nothing to light there and would stand in the black sky (the lamps still tell it)
            bool beams = (contested || warn) && b.raised > 0.95f && !LR2World.IsVacuum;
            if (b.beamRenderer.enabled != beams) b.beamRenderer.enabled = beams;
            if (!beams) return;
            // two beams at 0.55 turns a second: one passes a standing viewer 1.1 times a second
            b.beams.localRotation = Quaternion.Euler(0f, t * (contested ? 198f : 120f), 0f);
            Color own = contested ? TeamUtil.FriendlyColor : Alert, foe = contested ? FlagZoneVisuals.OwnerColor(-1f) : Alert;
            Color32 one = own.linear, two = foe.linear;
            one.a = two.a = (byte)(contested ? 92 : 50);
            var cols = s_beamCols;
            for (int i = 0; i < cols.Length; i++) cols[i] = i < cols.Length / 2 ? one : two;
            b.beamMesh.SetColors(cols);
        }

        private static readonly Color32[] s_beamCols = new Color32[16];
        private static readonly Color32[] s_glintCols = new Color32[4];

        private void Loops(Body b, float dt, bool contested, bool moving, float abs)
        {
            float gain = LR2Audio.CategoryVolume(AudioCategory.Sfx);
            float want = (contested ? 0.20f : moving ? 0.34f : 0.20f) * b.raised;
            _hum = Mathf.MoveTowards(_hum, want, dt * 0.5f);
            if (b.hum.clip == null && _sounds.Hum != null) b.hum.clip = _sounds.Hum;
            if (b.hum.clip != null && !b.hum.isPlaying) b.hum.Play();
            b.hum.volume = _hum * gain;
            b.hum.pitch = Mathf.MoveTowards(b.hum.pitch, moving || abs > 0.02f ? 1f + 0.5f * abs : 1f, dt * 0.4f);

            if (b.alarm.clip == null && _sounds.Alarm != null) b.alarm.clip = _sounds.Alarm;
            if (contested && b.raised > 0.6f)
            {
                if (b.alarm.clip != null && !b.alarm.isPlaying)
                {
                    b.alarm.time = Mathf.Repeat(Time.time - _contestTime, b.alarm.clip.length);   // the tones change with the lights
                    b.alarm.Play();
                }
                b.alarm.volume = 0.42f * gain;
            }
            else if (b.alarm.isPlaying)
            {
                b.alarm.volume = Mathf.MoveTowards(b.alarm.volume, 0f, dt * 3f);
                if (b.alarm.volume <= 0.001f) b.alarm.Stop();
            }
        }

        /// <summary>The beacon's glare: it faces the camera and does not get smaller than a few pixels, so the tower is found from afar.</summary>
        private void Glint(Body b, Camera cam, Color owner, bool warn)
        {
            float beacon = Blip(Mathf.Repeat(_beaconPhase, 1f), warn ? 0.5f : 0.28f);
            bool on = cam != null && b.raised > 0.9f && beacon > 0.02f;
            if (b.glintRenderer.enabled != on) b.glintRenderer.enabled = on;
            if (!on) return;
            float dist = Vector3.Distance(cam.transform.position, b.glint.position);
            b.glint.rotation = cam.transform.rotation;
            b.glint.localScale = Vector3.one * Mathf.Clamp(dist * 0.028f, 0.35f, 2.4f);
            Color32 c = (warn ? Alert : owner).linear;
            c.a = (byte)(170f * beacon);
            for (int i = 0; i < 4; i++) s_glintCols[i] = c;
            b.glintMesh.SetColors(s_glintCols);
        }

        private static bool SoldierAt(Vector3 ground)
        {
            int n = Physics.OverlapCapsuleNonAlloc(ground + Vector3.up * 0.3f, ground + Vector3.up * 2.2f, 0.7f, s_near, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (s_near[i] != null && s_near[i].GetComponentInParent<Combatant>() != null) return true;
            return false;
        }

        /// <summary>1 in the first <paramref name="duty"/> of the period with soft edges, else 0.</summary>
        private static float Blip(float phase, float duty)
        {
            return Ease(phase / 0.08f) * (1f - Ease((phase - duty) / 0.16f));
        }

        private static float Ease(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        private void OnDestroy()
        {
            for (int i = 0; i < 2; i++)
            {
                var b = _bodies[i];
                if (b == null) continue;
                if (i == 0) foreach (var r in b.renderers) if (r != null && r.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null) Destroy(mf.sharedMesh);
                if (i == 1) { Destroy(b.lightMesh); Destroy(b.beamMesh); Destroy(b.glintMesh); }
            }
            foreach (Object o in new Object[] { _metalMat, _lightMat, _beamMat, _metalTex, _lampTex }) if (o != null) Destroy(o);
        }

        // ------------------------------------------------------------------ shapes

        /// <summary>Collects flat-shaded quads. Texture: one metre per tile.</summary>
        private sealed class Shape
        {
            private readonly List<Vector3> _v = new List<Vector3>(), _n = new List<Vector3>();
            private readonly List<Vector2> _uv = new List<Vector2>();
            private readonly List<int> _t = new List<int>();

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
            {
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-12f) n = Vector3.Cross(c - a, d - a);
                n.Normalize();
                int i = _v.Count;
                _v.Add(a); _v.Add(b); _v.Add(c); _v.Add(d);
                _uv.Add(ua); _uv.Add(ub); _uv.Add(uc); _uv.Add(ud);
                bool flip = Vector3.Dot(n, outward) < 0f;
                if (flip) n = -n;
                for (int k = 0; k < 4; k++) _n.Add(n);
                if (flip) { _t.Add(i); _t.Add(i + 2); _t.Add(i + 1); _t.Add(i); _t.Add(i + 3); _t.Add(i + 2); }
                else { _t.Add(i); _t.Add(i + 1); _t.Add(i + 2); _t.Add(i); _t.Add(i + 2); _t.Add(i + 3); }
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
            {
                float w = Vector3.Distance(a, b), h = Vector3.Distance(b, c);
                Quad(a, b, c, d, outward, Vector2.zero, new Vector2(w, 0f), new Vector2(w, h), new Vector2(0f, h));
            }

            /// <summary>Walls between two outlines of the same number of points, and a lid on top when wanted.</summary>
            public void Wall(Vector2[] low, float y0, Vector2[] high, float y1, bool lid)
            {
                int n = low.Length;
                float along = 0f;
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    Vector3 a = At(low[i], y0), b = At(low[j], y0), c = At(high[j], y1), d = At(high[i], y1);
                    float w = Vector3.Distance(a, b);
                    Vector3 outward = new Vector3(low[i].x + low[j].x, 0f, low[i].y + low[j].y);
                    if (Mathf.Abs(y1 - y0) < 0.001f) outward = Vector3.up;
                    Quad(a, b, c, d, outward, new Vector2(along, y0), new Vector2(along + w, y0), new Vector2(along + w, y1), new Vector2(along, y1));
                    along += w;
                }
                if (lid) Lid(high, y1);
            }

            public void Lid(Vector2[] o, float y, bool up = true)
            {
                for (int i = 0; i < o.Length; i++)
                {
                    int j = (i + 1) % o.Length;
                    Vector3 a = At(o[i], y), b = At(o[j], y), c = new Vector3(0f, y, 0f);
                    Quad(a, b, c, c, up ? Vector3.up : Vector3.down, o[i], o[j], Vector2.zero, Vector2.zero);
                }
            }

            /// <summary>A box standing on the direction <paramref name="angle"/>: from r0 to r1 outward, width w, with its outer edges cut.</summary>
            public void Fin(float angle, float r0, float r1, float w, float y0, float y1, float cut, float slope)
            {
                var q = Quaternion.Euler(0f, angle, 0f);
                float h = w * 0.5f;
                Vector3 P(float x, float y, float z) => q * new Vector3(x, y, z);
                // outline seen from above: in-left, out-left, cut, cut, out-right, in-right
                var o = new[] { new Vector2(-h, r0), new Vector2(-h, r1 - cut), new Vector2(-h + cut, r1), new Vector2(h - cut, r1), new Vector2(h, r1 - cut), new Vector2(h, r0) };
                for (int i = 0; i < o.Length - 1; i++)
                {
                    float b0 = (o[i].y - r0) * slope, b1 = (o[i + 1].y - r0) * slope;   // the ends run in at a slope
                    var mid = (o[i] + o[i + 1]) * 0.5f;
                    Vector3 outward = P(mid.x * 4f, 0f, i == 0 || i == 4 ? 0f : 1f);
                    Quad(P(o[i].x, y0 + b0, o[i].y), P(o[i + 1].x, y0 + b1, o[i + 1].y), P(o[i + 1].x, y1 - b1, o[i + 1].y), P(o[i].x, y1 - b0, o[i].y), outward);
                }
                Vector3 up = P(0f, 1f, 0f);
                float bo = (r1 - cut - r0) * slope, be = (r1 - r0) * slope;
                Quad(P(-h, y1, r0), P(h, y1, r0), P(h, y1 - bo, r1 - cut), P(-h, y1 - bo, r1 - cut), up);
                Quad(P(-h, y1 - bo, r1 - cut), P(h, y1 - bo, r1 - cut), P(h - cut, y1 - be, r1), P(-h + cut, y1 - be, r1), up);
                Quad(P(-h, y0, r0), P(h, y0, r0), P(h, y0 + bo, r1 - cut), P(-h, y0 + bo, r1 - cut), -up);
                Quad(P(-h, y0 + bo, r1 - cut), P(h, y0 + bo, r1 - cut), P(h - cut, y0 + be, r1), P(-h + cut, y0 + be, r1), -up);
            }

            public Mesh Done(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(_v);
                m.SetNormals(_n);
                m.SetUVs(0, _uv);
                m.SetTriangles(_t, 0);
                m.RecalculateTangents();
                m.RecalculateBounds();
                return m;
            }

            private static Vector3 At(Vector2 p, float y) => new Vector3(p.x, y, p.y);
        }

        /// <summary>A hexagon with its corners cut: 12 points, flat sides at 0, 60, 120 ... degrees from north.</summary>
        private static Vector2[] Hex(float r, float cut = 0.16f)
        {
            var c = new Vector2[6];
            for (int i = 0; i < 6; i++)
            {
                float a = (30f + 60f * i) * Mathf.Deg2Rad;
                c[i] = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r;
            }
            var o = new Vector2[12];
            for (int i = 0; i < 6; i++)
            {
                o[i * 2] = Vector2.Lerp(c[i], c[(i + 5) % 6], cut);
                o[i * 2 + 1] = Vector2.Lerp(c[i], c[(i + 1) % 6], cut);
            }
            return o;
        }

        private static Vector2[] Round(float r, int n)
        {
            var o = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                o[i] = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r;
            }
            return o;
        }

        private static float Apothem(float r) => r * 0.8660254f;

        private static Mesh FootMesh()
        {
            var s = new Shape();
            s.Wall(Hex(0.66f), -0.6f, Hex(0.66f), 0.07f, false);
            s.Wall(Hex(0.66f), 0.07f, Hex(0.60f), 0.11f, false);
            s.Wall(Hex(0.60f), 0.11f, Hex(0.46f), 0.29f, false);
            s.Wall(Hex(0.46f), 0.29f, Hex(0.42f), FootTop, true);
            for (int i = 0; i < 3; i++) s.Fin(i * 120f, 0.40f, 0.94f, 0.20f, -0.4f, 0.27f, 0.035f, 0.42f);
            return s.Done("TowerFoot");
        }

        private static Mesh SectionMesh(int k)
        {
            float r = Radius[k];
            var s = new Shape();
            s.Wall(Hex(r), -0.02f, Hex(r), SectionLength - 0.13f, false);
            // collar at the top that the next section comes out of
            s.Wall(Hex(r), SectionLength - 0.13f, Hex(r + 0.035f), SectionLength - 0.105f, false);
            s.Wall(Hex(r + 0.035f), SectionLength - 0.105f, Hex(r + 0.035f), SectionLength - 0.025f, false);
            s.Wall(Hex(r + 0.035f), SectionLength - 0.025f, Hex(r + 0.012f), SectionLength, true);
            for (int i = 0; i < 3; i++) s.Fin(i * 120f, Apothem(r) - 0.01f, Apothem(r) + 0.075f, 0.085f, 0.03f, SectionLength - 0.15f, 0.016f, 0.8f);
            return s.Done("TowerSection" + k);
        }

        private static Mesh HeadMesh()
        {
            var s = new Shape();
            s.Wall(Round(0.12f, 12), -0.1f, Round(0.12f, 12), 0.05f, false);
            s.Wall(Round(0.14f, 16), 0.05f, Round(0.25f, 16), 0.10f, false);
            s.Wall(Round(0.25f, 16), 0.10f, Round(0.25f, 16), 0.14f, false);
            s.Wall(Round(0.25f, 16), 0.14f, Round(0.19f, 16), 0.17f, true);
            s.Lid(Round(0.19f, 16), 0.53f, false);
            s.Wall(Round(0.19f, 16), 0.53f, Round(0.24f, 16), 0.555f, false);
            s.Wall(Round(0.24f, 16), 0.555f, Round(0.22f, 16), 0.60f, false);
            s.Wall(Round(0.22f, 16), 0.60f, Round(0.09f, 16), 0.67f, true);
            for (int i = 0; i < 3; i++)      // struts that carry the cap past the core
                s.Fin(60f + i * 120f, 0.165f, 0.20f, 0.028f, 0.15f, 0.55f, 0.006f, 0f);
            for (int i = 0; i < 3; i++)      // antennas, the first one the tallest
            {
                var q = Quaternion.Euler(0f, i * 120f, 0f) * Vector3.forward * (i == 0 ? 0f : 0.13f);
                float top = HeadHeight + AntennaHeight * (i == 0 ? 0.78f : i == 1 ? 0.5f : 0.36f), w = 0.011f;
                for (int f = 0; f < 4; f++)
                {
                    var d = Quaternion.Euler(0f, f * 90f, 0f);
                    Vector3 a = d * new Vector3(-w, 0f, w), b = d * new Vector3(w, 0f, w), o = d * Vector3.forward;
                    s.Quad(q + a + Vector3.up * 0.60f, q + b + Vector3.up * 0.60f, q + b * 0.6f + Vector3.up * top, q + a * 0.6f + Vector3.up * top, o);
                }
            }
            return s.Done("TowerHead");
        }

        /// <summary>A ring in pieces: <paramref name="parts"/> arcs of <paramref name="degrees"/> each.</summary>
        private static Mesh RingMesh(float inner, float outer, float height, int parts, float degrees)
        {
            var s = new Shape();
            const int steps = 10;
            float h = height * 0.5f;
            for (int p = 0; p < parts; p++)
                for (int i = 0; i < steps; i++)
                {
                    float a0 = (p * 360f / parts + degrees * i / steps) * Mathf.Deg2Rad, a1 = (p * 360f / parts + degrees * (i + 1) / steps) * Mathf.Deg2Rad;
                    Vector3 d0 = new Vector3(Mathf.Sin(a0), 0f, Mathf.Cos(a0)), d1 = new Vector3(Mathf.Sin(a1), 0f, Mathf.Cos(a1)), up = Vector3.up * h;
                    s.Quad(d0 * outer - up, d1 * outer - up, d1 * outer + up, d0 * outer + up, d0);
                    s.Quad(d0 * inner - up, d1 * inner - up, d1 * inner + up, d0 * inner + up, -d0);
                    s.Quad(d0 * inner + up, d1 * inner + up, d1 * outer + up, d0 * outer + up, Vector3.up);
                    s.Quad(d0 * inner - up, d1 * inner - up, d1 * outer - up, d0 * outer - up, Vector3.down);
                    if (i == 0) s.Quad(d0 * inner - up, d0 * outer - up, d0 * outer + up, d0 * inner + up, d0 - d1);
                    if (i == steps - 1) s.Quad(d1 * inner - up, d1 * outer - up, d1 * outer + up, d1 * inner + up, d1 - d0);
                }
            return s.Done("TowerRing");
        }

        // ------------------------------------------------------------------ the light mesh

        private void BuildLights(Body b, bool describe)
        {
            var v = new List<Vector3>(700);
            var uv = new List<Vector2>(700);
            var tri = new List<int>(1100);
            var part = new List<sbyte>(700);

            void Run(Lamp kind, int section, int level, bool halo, int first)
            {
                if (describe) _runs.Add(new LampRun { kind = kind, section = section, level = level, halo = halo, first = first, count = v.Count - first });
            }
            void Quad(Vector3 c, Vector3 right, Vector3 up, bool glow, int section)
            {
                int i = v.Count;
                v.Add(c - right - up); v.Add(c + right - up); v.Add(c + right + up); v.Add(c - right + up);
                float u0 = glow ? 0.5f : 0f;
                uv.Add(new Vector2(u0, 0f)); uv.Add(new Vector2(u0 + 0.5f, 0f)); uv.Add(new Vector2(u0 + 0.5f, 1f)); uv.Add(new Vector2(u0, 1f));
                for (int k = 0; k < 4; k++) part.Add((sbyte)section);
                tri.Add(i); tri.Add(i + 2); tri.Add(i + 1); tri.Add(i); tri.Add(i + 3); tri.Add(i + 2);
            }

            // twelve levels of bars on the three free sides of the column
            for (int k = 0; k < Sections; k++)
            {
                float a = Apothem(Radius[k]);
                for (int j = 0; j < BarsPerSection; j++)
                {
                    float y = 0.15f + j * 0.235f;
                    int level = k * BarsPerSection + j;
                    for (int pass = 0; pass < 2; pass++)
                    {
                        int first = v.Count;
                        for (int side = 0; side < 3; side++)
                        {
                            var q = Quaternion.Euler(0f, 60f + side * 120f, 0f);
                            Vector3 o = q * Vector3.forward, r = q * Vector3.right;
                            float w = Radius[k] * 0.36f;
                            if (pass == 0) Quad(o * (a + 0.006f) + Vector3.up * y, r * w, Vector3.up * 0.072f, false, k);
                            else Quad(o * (a + 0.045f) + Vector3.up * y, r * (w * 2.6f), Vector3.up * 0.24f, true, k);
                        }
                        Run(Lamp.Bar, k, level, pass == 1, first);
                    }
                }
                // a thin line down the edge of every fin
                for (int pass = 0; pass < 2; pass++)
                {
                    int first = v.Count;
                    for (int side = 0; side < 3; side++)
                    {
                        var q = Quaternion.Euler(0f, side * 120f, 0f);
                        Vector3 o = q * Vector3.forward, r = q * Vector3.right;
                        float y = SectionLength * 0.5f - 0.06f;
                        if (pass == 0) Quad(o * (a + 0.079f) + Vector3.up * y, r * 0.014f, Vector3.up * 0.40f, false, k);
                        else Quad(o * (a + 0.088f) + Vector3.up * y, r * 0.085f, Vector3.up * 0.47f, true, k);
                    }
                    Run(Lamp.Strip, k, k, pass == 1, first);
                }
            }
            // six lamps on the slope of the foot
            for (int i = 0; i < 6; i++)
            {
                if (i % 2 == 0) continue;        // the struts are there
                var q = Quaternion.Euler(0f, i * 60f, 0f);
                Vector3 slope = (q * new Vector3(0f, 0.18f, -0.1212f)).normalized, n = (q * new Vector3(0f, 0.1212f, 0.18f)).normalized;
                Vector3 c = q * new Vector3(0f, 0.20f, Apothem(0.53f));
                for (int s = -1; s <= 1; s += 2)
                {
                    int first = v.Count;
                    Vector3 at = c + q * Vector3.right * (0.13f * s);
                    Quad(at + n * 0.008f, q * Vector3.right * 0.055f, slope * 0.035f, false, -1);
                    Run(Lamp.Foot, -1, (i + s + 6) / 2, false, first);
                    first = v.Count;
                    Quad(at + n * 0.03f, q * Vector3.right * 0.17f, slope * 0.13f, true, -1);
                    Run(Lamp.Foot, -1, (i + s + 6) / 2, true, first);
                }
            }
            // the core between the discs of the head
            {
                int first = v.Count;
                for (int i = 0; i < 8; i++)
                {
                    var q = Quaternion.Euler(0f, i * 45f, 0f);
                    Quad(q * Vector3.forward * 0.10f + Vector3.up * 0.35f, q * Vector3.right * 0.0415f, Vector3.up * 0.18f, false, Sections);
                }
                Run(Lamp.Core, Sections, 0, false, first);
                first = v.Count;
                for (int i = 0; i < 3; i++)
                {
                    var q = Quaternion.Euler(0f, i * 60f, 0f);
                    Quad(Vector3.up * 0.35f, q * Vector3.right * 0.55f, Vector3.up * 0.50f, true, Sections);
                }
                Run(Lamp.Core, Sections, 0, true, first);
            }
            // beacons at the tips of the antennas
            for (int i = 0; i < 3; i++)
            {
                Vector3 q = Quaternion.Euler(0f, i * 120f, 0f) * Vector3.forward * (i == 0 ? 0f : 0.13f);
                Vector3 c = q + Vector3.up * (HeadHeight + AntennaHeight * (i == 0 ? 0.80f : i == 1 ? 0.52f : 0.38f));
                int first = v.Count;
                for (int k = 0; k < 2; k++) Quad(c, Quaternion.Euler(0f, k * 90f, 0f) * Vector3.right * 0.024f, Vector3.up * 0.034f, false, Sections);
                Run(Lamp.Beacon, Sections, i, false, first);
                first = v.Count;
                for (int k = 0; k < 2; k++) Quad(c, Quaternion.Euler(0f, k * 90f, 0f) * Vector3.right * 0.12f, Vector3.up * 0.12f, true, Sections);
                Run(Lamp.Beacon, Sections, i, true, first);
            }

            b.rest = v.ToArray();
            b.verts = v.ToArray();
            b.part = part.ToArray();
            b.cols = new Color32[b.rest.Length];
            b.lightMesh = new Mesh { name = "TowerLights" };
            b.lightMesh.MarkDynamic();
            b.lightMesh.SetVertices(b.verts);
            b.lightMesh.SetUVs(0, uv);
            b.lightMesh.SetColors(b.cols);
            b.lightMesh.SetTriangles(tri, 0);
            b.lightMesh.bounds = new Bounds(new Vector3(0f, 2.6f, 0f), new Vector3(2.4f, 6f, 2.4f));
        }

        /// <summary>Two beams, opposite each other, each a flat and an upright sheet that widens outward.</summary>
        private static Mesh BeamMesh()
        {
            var v = new Vector3[16];
            var uv = new Vector2[16];
            var tri = new int[24];
            const float r0 = 0.30f, r1 = 6.5f, w0 = 0.09f, w1 = 0.95f;
            for (int i = 0; i < 4; i++)
            {
                var q = Quaternion.Euler(0f, i < 2 ? 0f : 180f, 0f);
                Vector3 side = (i & 1) == 0 ? q * Vector3.right : Vector3.up, f = q * new Vector3(0f, -0.05f, 1f);
                int k = i * 4;
                v[k] = f * r0 - side * w0; v[k + 1] = f * r0 + side * w0; v[k + 2] = f * r1 + side * w1; v[k + 3] = f * r1 - side * w1;
                uv[k] = new Vector2(0f, 0.05f); uv[k + 1] = new Vector2(1f, 0.05f); uv[k + 2] = new Vector2(1f, 1f); uv[k + 3] = new Vector2(0f, 1f);
                int t = i * 6;
                tri[t] = k; tri[t + 1] = k + 1; tri[t + 2] = k + 2; tri[t + 3] = k; tri[t + 4] = k + 2; tri[t + 5] = k + 3;
            }
            var m = new Mesh { name = "TowerBeams" };
            m.MarkDynamic();
            m.vertices = v;
            m.uv = uv;
            m.triangles = tri;
            m.colors32 = new Color32[16];
            m.bounds = new Bounds(Vector3.zero, new Vector3(13f, 3f, 13f));
            return m;
        }

        private static Mesh GlintMesh()
        {
            var m = new Mesh { name = "TowerGlint" };
            m.MarkDynamic();
            m.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
            m.uv = new[] { new Vector2(0.5f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 1f) };
            m.colors32 = new Color32[4];
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            return m;
        }

        // ------------------------------------------------------------------ textures

        /// <summary>Left half: a lamp with a soft rim. Right half: a round glow.</summary>
        private static Texture2D BuildLampTex()
        {
            const int w = 128, h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "TowerLamp" };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float a;
                    if (x < w / 2)
                    {
                        float u = Mathf.Abs((x + 0.5f) / (w / 2) * 2f - 1f), v = Mathf.Abs((y + 0.5f) / h * 2f - 1f);
                        float rim = Mathf.Min(Ease((0.97f - u) / 0.14f), Ease((0.97f - v) / 0.22f));
                        a = rim * (0.80f + 0.20f * (1f - v * v));
                    }
                    else
                    {
                        float u = (x - w / 2 + 0.5f) / (w / 2) * 2f - 1f, v = (y + 0.5f) / h * 2f - 1f;
                        float r = Mathf.Sqrt(u * u + v * v);
                        a = Mathf.Pow(Mathf.Clamp01(1f - r), 2.2f);
                    }
                    px[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f));
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        /// <summary>Dark painted steel: plates half a metre wide with seams and bolts, scuffs, and bare metal at the plate edges.</summary>
        private static Texture2D BuildMetalTex()
        {
            const int s = 256;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, name = "TowerMetal", anisoLevel = 4 };
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float u = (x + 0.5f) / s, v = (y + 0.5f) / s;
                    float n = Wrapped(u, v, 5f, 3.7f) * 0.6f + Wrapped(u, v, 17f, 9.1f) * 0.4f, fine = Wrapped(u, v, 60f, 21.3f);
                    float lum = 0.17f + 0.07f * (n - 0.5f) + 0.03f * (fine - 0.5f);
                    float pu = Mathf.Abs(Mathf.Repeat(u * 2f + 0.5f, 1f) - 0.5f) * 0.5f, pv = Mathf.Abs(Mathf.Repeat(v * 2f + 0.5f, 1f) - 0.5f) * 0.5f;
                    float seam = Mathf.Min(pu, pv);
                    if (seam < 0.006f) lum *= 0.35f;
                    else if (seam < 0.016f && fine + n > 1.0f) lum = 0.36f;                      // paint gone along the edge
                    float bu = Mathf.Abs(pu - 0.03f), bv = Mathf.Abs(pv - 0.03f), bolt = Mathf.Sqrt(bu * bu + bv * bv);
                    if (bolt < 0.009f) lum = 0.30f;
                    else if (bolt < 0.013f) lum *= 0.5f;
                    if (n > 0.70f && fine > 0.55f) lum += 0.10f;                                 // scuffs
                    Color c = new Color(lum * 0.94f, lum, lum * 1.07f);
                    if (n < 0.24f && fine > 0.45f) c = Color.Lerp(c, new Color(0.30f, 0.17f, 0.09f), 0.55f);   // rust
                    px[y * s + x] = c;
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        /// <summary>Perlin noise that repeats after one tile.</summary>
        private static float Wrapped(float u, float v, float f, float o)
        {
            float a = Mathf.PerlinNoise(u * f + o, v * f + o), b = Mathf.PerlinNoise((u - 1f) * f + o, v * f + o);
            float c = Mathf.PerlinNoise(u * f + o, (v - 1f) * f + o), d = Mathf.PerlinNoise((u - 1f) * f + o, (v - 1f) * f + o);
            return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
        }
    }
}
