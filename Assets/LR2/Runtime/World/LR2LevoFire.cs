using LR2.Audio;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// 12-23: what burns after lightning: the place it hit at the top of the thing (hot metal or brick, a small fire, embers that fall
    /// behind as it comes down), and a torn cable on the ground where it lands, which burns a little and goes on shorting. One small light
    /// each, no shadows, out after 20 to 40 s. How bright it is at a moment follows from the time and the seed alone, so a replay shows the
    /// same; flames and sparks are particles that simply go on from there. Made while the map loads, switched off until then.
    /// <para>12-24: in rain (<see cref="LR2FireKit.Soak"/>) it burns lower, redder and ragged, throws fewer embers and steams.</para>
    /// </summary>
    internal sealed class LR2LevoFire : MonoBehaviour
    {
        private const float Slot = 1.15f;           // one chance of a short circuit in this time
        private const int ArcPoints = 9;

        private bool _cable;
        private float _size, _burns, _from, _emit;
        private int _seed, _flick = -1;
        private LR2BigThing _of;
        private Light _fire, _arc;
        private ParticleSystem _flames, _sparks;
        private LineRenderer _bolt, _line;
        private readonly Vector3[] _pts = new Vector3[ArcPoints];
        private float _wet, _ember, _steam, _roofNext, _steamNext;
        private bool _roofed;
        private static AudioClip s_zap;

        /// <summary>Where it burns now.</summary>
        public Vector3 At { get => transform.position; set => transform.position = value; }
        public bool Burns => gameObject.activeSelf;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => s_zap = null;

        /// <param name="size">Width of the fire in metres.</param>
        public static LR2LevoFire Make(LR2BigThing of, string name, bool cable, float size)
        {
            var lib = LR2FxLibrary.Instance;
            if (lib == null || lib.fire == null || lib.embers == null || !LR2WeaponFxSettings.Enabled) return null;
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(of.transform, false);
            var f = go.AddComponent<LR2LevoFire>();
            f._of = of;
            f._cable = cable;
            f._size = size;
            f._flames = f.Flames(lib, size);
            f._sparks = f.Sparks(lib);
            f._fire = f.Lamp("Fire light", new Vector3(0f, 0.25f + 0.3f * size, 0f), new Color(1f, 0.46f, 0.16f), cable ? 7f : 10f);
            if (!cable) return f;
            f._arc = f.Lamp("Arc light", Vector3.up * 0.15f, new Color(0.72f, 0.84f, 1f), 9f);
            f._line = f.Line("Cable", LR2ShortCircuit.CableMaterial(), 0.016f, ShadowCastingMode.On);
            f._bolt = f.Line("Arc", LR2ShortCircuit.ArcMaterial(), 0.016f, ShadowCastingMode.Off);
            return f;
        }

        private Light Lamp(string name, Vector3 at, Color c, float range)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = at;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = c;
            l.range = range;
            l.shadows = LightShadows.None;
            l.lightUnit = LightUnit.Candela;
            l.intensity = 0f;
            var hd = go.AddComponent<HDAdditionalLightData>();
            hd.fadeDistance = 70f;
            l.enabled = false;
            LR2DustLights.Own(l);
            return l;
        }

        private LineRenderer Line(string name, Material m, float wide, ShadowCastingMode shadows)
        {
            if (m == null) return null;
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var r = go.AddComponent<LineRenderer>();
            r.useWorldSpace = true;
            r.alignment = LineAlignment.View;
            r.textureMode = LineTextureMode.Stretch;
            r.positionCount = ArcPoints;
            r.sharedMaterial = m;
            r.widthMultiplier = wide;
            r.shadowCastingMode = shadows;
            r.receiveShadows = false;
            r.enabled = false;
            return r;
        }

        private ParticleSystem New(string name, Material m, int most)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = most;
            var em = ps.emission;
            em.enabled = false;
            var sh = ps.shape;
            sh.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        // narrow tongues, taller than wide, as the fires of the map have them (FireHazard, B296)
        private ParticleSystem Flames(LR2FxLibrary lib, float s)
        {
            var ps = New("Flames", lib.fire, 60);
            var main = ps.main;
            main.startSize3D = true;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.95f, 0.8f), 0f), new GradientColorKey(new Color(1f, 0.78f, 0.42f), 0.25f), new GradientColorKey(new Color(1f, 0.53f, 0.17f), 0.55f), new GradientColorKey(new Color(0.55f, 0.46f, 0.36f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(0.85f, 0.5f), new GradientAlphaKey(0.1f, 0.88f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var sz = ps.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.3f)));
            LR2FxLibrary.ApplyFlipbook(ps, lib.fireTiles);
            return ps;
        }

        // embers and sparks: streaks that fall, bounce once and go out
        private ParticleSystem Sparks(LR2FxLibrary lib)
        {
            var ps = New("Embers", lib.embers, 120);
            var main = ps.main;
            main.gravityModifier = 1f;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.95f, 0.85f), 0f), new GradientColorKey(new Color(1f, 0.55f, 0.18f), 0.45f), new GradientColorKey(new Color(0.8f, 0.2f, 0.05f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var hit = ps.collision;
            hit.enabled = true;
            hit.type = ParticleSystemCollisionType.World;
            hit.mode = ParticleSystemCollisionMode.Collision3D;
            hit.bounce = new ParticleSystem.MinMaxCurve(0.2f, 0.45f);
            hit.dampen = new ParticleSystem.MinMaxCurve(0.4f, 0.65f);
            hit.lifetimeLoss = 0.2f;
            hit.quality = ParticleSystemCollisionQuality.High;
            hit.collidesWith = LR2Layers.EnvironmentMask;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.06f;
            r.lengthScale = 2.2f;
            return ps;
        }

        // ------------------------------------------------------------------------------------------------ it burns

        /// <summary>From the moment <paramref name="from"/> of the fall on (seconds after the bolt).</summary>
        public void Go(Vector3 at, float from, int seed, Vector3 away)
        {
            _from = from;
            _seed = seed;
            _burns = Mathf.Lerp(22f, 38f, LR2ShellMesh.Rnd(seed, 1, 677));
            _flick = -1;
            _emit = 0f;
            _roofNext = _steamNext = 0f;
            _wet = _ember = _steam = 0f;
            transform.SetPositionAndRotation(at, Quaternion.identity);
            gameObject.SetActive(true);
            _flames.Clear();
            _sparks.Clear();
            _flames.Play();
            _sparks.Play();
            if (_line == null) return;
            // the torn end of a cable that comes out of the wreck, on the ground
            Vector3 side = Vector3.Cross(Vector3.up, away);
            for (int i = 0; i < ArcPoints; i++)
            {
                float u = i / (ArcPoints - 1f);
                Vector3 p = at - away * (1.9f * u) + side * (0.22f * Mathf.Sin(u * 7f + seed) * u);
                if (Physics.Raycast(p + Vector3.up * 1.2f, Vector3.down, out var floor, 2f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) p.y = floor.point.y + 0.014f;
                _pts[i] = p;
            }
            _line.SetPositions(_pts);
            _line.enabled = true;
        }

        /// <summary>On for a frame at load, dark and empty, so that nothing of it wakes for the first time in the fall.</summary>
        public void Wake()
        {
            _from = 0f;
            _burns = 1f;
            gameObject.SetActive(true);
        }

        public void Out()
        {
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        /// <summary>How strong it burns, 1 at first, 0 when it is out.</summary>
        private float Level(float t) => t <= 0f || t >= _burns ? 0f : Mathf.Clamp01(t / 0.15f) * Mathf.SmoothStep(0f, 1f, (_burns - t) / (_burns * 0.55f));

        private void LateUpdate()
        {
            if (_of == null) return;
            float t = _of.Seconds - _from, k = Level(t);
            if (t > _burns + 2f) { Out(); return; }
            float noise = 0.62f + 0.38f * Mathf.PerlinNoise(t * 8f, _seed * 0.37f % 91f);
            Rain();
            Set(_fire, (_cable ? 1500f : 3800f) * k * noise * (1f - 0.45f * _wet));
            // a fresh strike glows white hot for a second
            Color cool = Color.Lerp(new Color(1f, 0.46f, 0.16f), new Color(1f, 0.34f, 0.1f), _wet);
            _fire.color = _cable ? cool : Color.Lerp(cool, new Color(1f, 0.82f, 0.6f), Mathf.Exp(-t / 0.8f));
            Burn(k);
            Steam(k);
            if (_cable) Short(t, k);
        }

        private void Rain()
        {
            if (!LR2FireKit.Enabled) return;
            LR2FireKit.Tick();
            if (Time.unscaledTime >= _roofNext)
            {
                _roofNext = Time.unscaledTime + 1f;      // it may still be falling
                _roofed = LR2FireKit.Roofed(transform.position + Vector3.up * 0.6f);
            }
            Vector3 soak = _roofed ? Vector3.zero : LR2FireKit.Soak;
            _wet = soak.x * soak.x * (3f - 2f * soak.x);
            _ember = soak.y;
            _steam = soak.z;
        }

        private void Steam(float k)
        {
            if (_steam <= 0.05f || k <= 0f || Time.deltaTime <= 0f || Time.time < _steamNext) return;
            _steamNext = Time.time + Rnd(0.15f, 0.6f);       // uneven, never a row
            LR2LingerSmoke.Steam(transform.position + Vector3.up * 0.15f, _steam * (0.5f + 0.5f * k));
        }

        private static void Set(Light l, float candela)
        {
            bool on = candela > 4f;
            if (l.enabled != on) l.enabled = on;
            if (on) l.intensity = candela;
        }

        private void Burn(float k)
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || k <= 0f) return;
            _emit = Mathf.Min(_emit + dt, 0.1f);
            const float every = 1f / 32f;
            while (_emit >= every)
            {
                _emit -= every;
                if (_wet > 0f && Rnd(0f, 1f) < 0.4f * _wet) continue;      // ragged: gaps in the stream of tongues
                float s = _size * (0.45f + 0.55f * k) * (1f - 0.45f * _wet);
                var p = new ParticleSystem.EmitParams
                {
                    position = transform.position + new Vector3(Rnd(-0.32f, 0.32f), 0f, Rnd(-0.32f, 0.32f)) * s,
                    velocity = new Vector3(Rnd(-0.15f, 0.15f), Rnd(0.5f, 1.3f) * (0.6f + s), Rnd(-0.15f, 0.15f)),
                    startLifetime = Rnd(0.32f, 0.6f), startColor = Color.white, startSize3D = new Vector3(Rnd(0.30f, 0.5f) * s, Rnd(0.6f, 1f) * s, 1f), rotation = Rnd(-8f, 8f)
                };
                _flames.Emit(p, 1);
                if (Rnd(0f, 1f) < 0.22f * k * (1f - 0.8f * _ember)) Ember(new Vector3(Rnd(-0.6f, 0.6f), Rnd(-0.2f, 0.9f), Rnd(-0.6f, 0.6f)), Rnd(0.9f, 1.9f));
            }
        }

        private void Ember(Vector3 speed, float life) =>
            _sparks.Emit(new ParticleSystem.EmitParams { position = transform.position + Vector3.up * 0.06f, velocity = speed, startLifetime = life, startSize = Rnd(0.014f, 0.032f), startColor = Color.white }, 1);

        private uint _draw = 77u;
        private float Rnd(float a, float b)
        {
            _draw ^= _draw << 13; _draw ^= _draw >> 17; _draw ^= _draw << 5;
            return Mathf.Lerp(a, b, (_draw >> 8) * (1f / 16777216f));
        }

        /// <summary>The bare end shorts: up to four flicks in a row, at moments fixed by the seed, rarer towards the end.</summary>
        private void Short(float t, float k)
        {
            float light = 0f;
            int slot = Mathf.FloorToInt(Mathf.Max(0f, t) / Slot), now = -1;
            for (int q = Mathf.Max(0, slot - 1); q <= slot; q++)
            {
                if (t <= 0f || LR2ShellMesh.Rnd(_seed, q, 681) > 0.35f + 0.6f * k) continue;
                float at = (q + 0.5f * LR2ShellMesh.Rnd(_seed, q, 683)) * Slot;
                int n = 1 + (int)(LR2ShellMesh.Rnd(_seed, q, 685) * 3.99f);
                for (int i = 0; i < n; i++, at += 0.05f + 0.07f * LR2ShellMesh.Rnd(_seed, q * 8 + i, 687))
                {
                    if (t < at) break;
                    now = q * 8 + i;
                    light = (0.55f + 0.45f * LR2ShellMesh.Rnd(_seed, q * 8 + i, 689)) * Mathf.Exp(-(t - at) / 0.045f);
                }
            }
            Set(_arc, 17000f * light);
            bool on = light > 0.12f && _bolt != null;
            if (_bolt != null && _bolt.enabled != on) _bolt.enabled = on;
            if (on)
            {
                float a = LR2ShellMesh.Rnd(_seed, now, 691) * Mathf.PI * 2f, l = 0.25f + 0.55f * LR2ShellMesh.Rnd(_seed, now, 693);
                Vector3 from = transform.position, way = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * l, across = Vector3.Cross(Vector3.up, way);
                for (int i = 0; i < ArcPoints; i++)
                {
                    float u = i / (ArcPoints - 1f), keep = Mathf.Sin(u * Mathf.PI);
                    _pts[i] = from + way * u + (across * Rnd(-0.32f, 0.32f) + Vector3.up * (l * Rnd(0.05f, 0.38f))) * keep;
                }
                _bolt.SetPositions(_pts);
                _bolt.widthMultiplier = 0.02f * (0.5f + 0.6f * light);
            }
            if (now == _flick || now < 0) return;
            bool fresh = light > 0.3f && Time.deltaTime > 0f;
            _flick = now;
            if (!fresh) return;
            for (int i = 0; i < 9; i++) Ember(new Vector3(Rnd(-2f, 2f), Rnd(0.8f, 3.6f), Rnd(-2f, 2f)), Rnd(0.35f, 1.1f));
            if (now % 8 == 0)
            {
                s_zap ??= LR2ShortCircuit.Zap();
                if (s_zap != null) LR2Audio.PlayClip(s_zap, transform.position, 0.32f, Rnd(0.92f, 1.08f), 2.5f, 20f, 1f, AudioCategory.Sfx, 150);
            }
        }
    }
}
