using System.Collections.Generic;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World.City
{
    /// <summary>
    /// Lane D: the dust, the smoke and the glass of the city's events, up to the size of a street. Every puff, shard and lump is a function of the time since its
    /// birth alone, so a replay can be put to any moment. The dust front of the tower runs down the avenue and the street between the
    /// house fronts; in it one sees some 25 m between the puffs, less in them (two volumes of fog that grow with the front, and what <see cref="Through"/> tells the bots is the
    /// same). Close to the eye no puffs are drawn: there the fog does it, and it costs the same however thick it is.
    /// </summary>
    [DefaultExecutionOrder(300)]         // after LR2DustSim: its clouds come first in what the particle shaders know of the dust
    internal sealed class LR2CityDust : MonoBehaviour
    {
        internal struct Puff
        {
            public Vector3 from, speed;          // it comes to rest after speed * slows
            public float slows, born, life, small, big, grows, rise, sinks, alpha, hold, thins, shade;
            public Color colour;
            public uint look;
        }

        internal struct Shard { public Vector3 from, speed; public float born, size, floor, turns; }

        private const int MostPuffs = 760, MostShards = 700;
        private static LR2CityDust s_it;
        private readonly List<Puff> _puffs = new List<Puff>(MostPuffs);
        private readonly List<Shard> _shards = new List<Shard>(MostShards);
        private readonly ParticleSystem.Particle[] _p = new ParticleSystem.Particle[MostShards];
        private ParticleSystem _cloud, _glass;
        private Material _cloudMat, _glassMat;
        private readonly LocalVolumetricFog[] _fog = new LocalVolumetricFog[2];

        // the front of the tower: -1 none
        private float _frontAt = -1f;
        private const float Reach = 62f, Slows = 2.7f, ThickFor = 10f, Thins = 10.5f, Thick = 0.075f, High = 13f;
        /// <summary>Along the avenue the front starts from this stretch, along the street from the crossing.</summary>
        private const float FromZ = -3f, ToZ = 41f, FromX = 10f;

        public static readonly Color Dirt = new Color(0.745f, 0.65f, 0.588f), Dark = new Color(0.24f, 0.205f, 0.175f), Hazy = new Color(0.82f, 0.63f, 0.44f), Steam = new Color(0.74f, 0.75f, 0.76f);

        public static LR2CityDust Make(Transform home)
        {
            var go = new GameObject("[LR2 City Dust]");
            go.transform.SetParent(home, false);
            s_it = go.AddComponent<LR2CityDust>();
            var lib = LR2FxLibrary.Instance;
            if (lib == null || lib.smokeLit == null || !LR2WeaponFxSettings.Enabled) return s_it;
            LR2ParticleLightSync.Ensure();
            s_it._cloudMat = new Material(lib.smokeLit) { name = "LR2 city dust", hideFlags = HideFlags.DontSave };
            s_it._cloudMat.SetFloat("_SoftFade", 2.5f);
            s_it._cloudMat.SetFloat("_AmbientScale", 1.9f);
            s_it._cloudMat.SetFloat("_NearFade", 3f);
            s_it._cloudMat.SetFloat("_LampScale", 0.04f);
            s_it._glassMat = new Material(lib.smokeLit) { name = "LR2 city glass", hideFlags = HideFlags.DontSave };
            s_it._glassMat.SetFloat("_SoftFade", 0.02f);
            s_it._glassMat.SetFloat("_NearFade", 0.6f);
            s_it._glassMat.SetFloat("_LampScale", 1.5f);
            s_it._cloud = s_it.System_("Clouds", lib, s_it._cloudMat, MostPuffs, 1.6f, false);
            s_it._glass = s_it.System_("Glass", lib, s_it._glassMat, MostShards, 0.03f, true);
            for (int i = 0; i < 2; i++)
            {
                var f = new GameObject(i == 0 ? "Fog in the avenue" : "Fog in the street");
                f.SetActive(false);
                f.transform.SetParent(go.transform, false);
                s_it._fog[i] = f.AddComponent<LocalVolumetricFog>();
                s_it._fog[i].parameters = new LocalVolumetricFogArtistParameters(Hazy, 10f, 0f)
                {
                    size = Vector3.one, positiveFade = new Vector3(0.06f, 0.35f, 0.06f), negativeFade = new Vector3(0.06f, 0.01f, 0.06f), distanceFadeStart = 90f, distanceFadeEnd = 130f,
                    blendingMode = LocalVolumetricFogBlendingMode.Additive, falloffMode = LocalVolumetricFogFalloffMode.Linear
                };
            }
            return s_it;
        }

        private void OnDestroy()
        {
            if (_cloudMat != null) Destroy(_cloudMat);
            if (_glassMat != null) Destroy(_glassMat);
            if (s_it == this) s_it = null;
        }

        public static void Clear()
        {
            if (s_it == null) return;
            s_it._puffs.Clear();
            s_it._shards.Clear();
            s_it._frontAt = -1f;
            LR2DustSim.CityFront(0f, default, default, default, default);
            if (s_it._cloud != null) { s_it._cloud.Clear(); s_it._glass.Clear(); }
            foreach (var f in s_it._fog) if (f != null) f.gameObject.SetActive(false);
        }

        public static void Add(in Puff p)
        {
            if (s_it == null || s_it._cloud == null || Time.time > p.born + p.life) return;
            if (s_it._puffs.Count < MostPuffs) s_it._puffs.Add(p);
        }

        public static void Add(in Shard s) { if (s_it != null && s_it._glass != null && s_it._shards.Count < MostShards && Time.time < s.born + 7f) s_it._shards.Add(s); }

        /// <summary>The tower hit the avenue at this moment (match clock of <see cref="Time.time"/>).</summary>
        public static void Front(float at) { if (s_it != null) s_it._frontAt = at; }

        public static string Describe() => s_it == null ? "no city dust" : System.FormattableString.Invariant($"city dust: {s_it._puffs.Count} puffs, {s_it._shown} drawn, {s_it._shards.Count} shards, thick {s_it.Now(Time.time):0.000} 1/m, front {s_it.Far(Time.time):0} m");
        private int _shown;

        private float Far(float now) => _frontAt < 0f || now < _frontAt ? 0f : Reach * (1f - Mathf.Exp(-(now - _frontAt) / Slows));
        private float Now(float now)
        {
            float t = now - _frontAt;
            if (_frontAt < 0f || t <= 0f || t > 75f) return 0f;
            // the simulation draws the wall of dust; this is the haze it leaves, in which lamps and fires have a glow
            if (LR2DustSim.HasCity) return 0.024f * Mathf.SmoothStep(0f, 1f, t / 3f) * (0.34f + 0.66f * Mathf.Exp(-Mathf.Max(0f, t - 6f) / 4.5f)) * Mathf.Exp(-Mathf.Max(0f, t - 14f) / 24f) * Mathf.Clamp01((75f - t) / 15f);
            return Thick * Mathf.SmoothStep(0f, 1f, t / 1.2f) * Mathf.Exp(-Mathf.Max(0f, t - ThickFor) / Thins) * Mathf.Clamp01((75f - t) / 15f);
        }

        /// <summary>The share of the light that gets from a to b through the dust front: what hides a soldier from the player hides them from the bots too.</summary>
        public static float Through(Vector3 a, Vector3 b)
        {
            if (s_it == null || s_it._frontAt < 0f) return 1f;
            float k = s_it.Now(Time.time);
            if (k < 0.004f) return 1f;
            float far = s_it.Far(Time.time), sum = 0f;
            for (int i = 0; i < 12; i++)
            {
                Vector3 p = Vector3.Lerp(a, b, (i + 0.5f) / 12f);
                if (p.y < -0.5f || p.y > High) continue;
                bool avenue = Mathf.Abs(p.x) < CityPlan.AvenueFront && Mathf.Max(FromZ - p.z, p.z - ToZ) < far, street = Mathf.Abs(p.z) < CityPlan.StreetFront && Mathf.Abs(p.x) - FromX < far;
                if (avenue || street) sum += 1f;
            }
            return Mathf.Exp(-k * sum / 12f * Vector3.Distance(a, b));
        }

        private void LateUpdate()
        {
            if (_cloud == null) return;
            float now = Time.time;
            Vector3 eye = LR2ParticleLightSync.HasView ? LR2ParticleLightSync.ViewPosition : Vector3.up * 1000f;
            Fog(now);
            Fronts(now);
            Clouds(now, eye);
            Glass(now);
            if (_puffs.Count > 0) LR2DustLights.Tick(new Vector3(0f, 0f, 6f));
        }

        /// <summary>The same two boxes for the shaders of smoke, flames, tracers and particles..</summary>
        private void Fronts(float now)
        {
            float k = Now(now), far = Far(now), z0 = Mathf.Max(FromZ - far, -62f), z1 = Mathf.Min(ToZ + far, 95f), x = Mathf.Min(FromX + far, 60f);
            // the fog thins towards its top: the box ends where that is half
            float a = CityPlan.AvenueFront, s = CityPlan.StreetFront, top = High * 0.8f;
            LR2DustSim.CityFront(k, new Vector3(-a, 0f, z0), new Vector3(a, top, z1), new Vector3(-x, 0f, -s), new Vector3(x, top, s));
        }

        private void Fog(float now)
        {
            float k = Now(now), far = Far(now);
            for (int i = 0; i < 2; i++)
            {
                var f = _fog[i];
                bool on = k > 0.003f;
                if (f.gameObject.activeSelf != on) f.gameObject.SetActive(on);
                if (!on) continue;
                float lo = i == 0 ? Mathf.Max(FromZ - far, -62f) : -Mathf.Min(FromX + far, 60f), hi = i == 0 ? Mathf.Min(ToZ + far, 95f) : Mathf.Min(FromX + far, 60f);
                f.transform.position = i == 0 ? new Vector3(0f, High * 0.5f, (lo + hi) * 0.5f) : new Vector3((lo + hi) * 0.5f, High * 0.5f, 0f);
                var size = i == 0 ? new Vector3(2f * CityPlan.AvenueFront + 1f, High, hi - lo) : new Vector3(hi - lo, High, 2f * CityPlan.StreetFront + 1f);
                f.parameters.size = size;
                // the front has a depth of some 8 m, the house fronts a hard side
                float soft = Mathf.Clamp01(8f / (hi - lo)) * 0.95f;
                f.parameters.positiveFade = f.parameters.negativeFade = i == 0 ? new Vector3(0.03f, 0.35f, soft) : new Vector3(soft, 0.35f, 0.03f);
                f.parameters.negativeFade.y = 0.01f;
                f.parameters.albedo = Hazy;
                f.parameters.meanFreePath = Mathf.Min(900f, 1f / k);
            }
        }

        /// <summary>Where a puff is at this age, how large and how thick; false: nothing to draw.</summary>
        internal static bool At(in Puff p, float t, float wind, out Vector3 at, out float size, out float alpha)
        {
            at = p.from; size = alpha = 0f;
            if (t <= 0f || t >= p.life) return false;
            alpha = p.alpha * Mathf.Clamp01(t / 0.18f) * (t < p.hold ? 1f : Mathf.Exp(-(t - p.hold) / p.thins)) * Mathf.Clamp01((p.life - t) / (0.3f * p.life));
            if (alpha < 0.012f) return false;
            size = Mathf.Lerp(p.small, p.big, 1f - Mathf.Exp(-t / p.grows));
            at += p.speed * (p.slows * (1f - Mathf.Exp(-t / p.slows)));
            at.y += p.rise * (1f - Mathf.Exp(-t / 2.2f)) - p.sinks * t;
            at.x += wind * 0.35f * Mathf.Max(0f, t - 2f);
            return true;
        }

        /// <summary>Film only: the places of its cameras, in place of the player's eye.</summary>
        internal static Vector3[] Eyes;
        private static float NearestEye(Vector3 at) { float n = 1e9f; foreach (var e in Eyes) n = Mathf.Min(n, (at - e).magnitude); return n; }

        private void Clouds(float now, Vector3 eye)
        {
            float wind = WeatherSystem.Wind;
            float dim = Now(now);
            int n = 0;
            for (int i = _puffs.Count - 1; i >= 0; i--)
            {
                var p = _puffs[i];
                float t = now - p.born;
                if (t > p.life) { _puffs[i] = _puffs[_puffs.Count - 1]; _puffs.RemoveAt(_puffs.Count - 1); continue; }
                if (!At(p, t, wind, out Vector3 at, out float size, out float alpha)) continue;
                float near = Eyes != null ? NearestEye(at) : (at - eye).magnitude;
                // not over the eye, and none behind so much fog that it would not be seen
                alpha *= Mathf.Clamp01((near - size * 0.32f) / (size * 0.35f));
                if (dim > 0.02f && near > 12f && at.y < High) alpha *= Mathf.Clamp01(1.3f * Mathf.Exp(-(near - 12f) * dim * 0.35f));
                if (alpha < 0.02f) continue;
                _p[n].position = at;
                _p[n].velocity = Vector3.zero;
                _p[n].startSize = size;
                _p[n].startColor = new Color(p.colour.r * p.shade, p.colour.g * p.shade, p.colour.b * p.shade, Mathf.Clamp01(alpha));
                _p[n].randomSeed = p.look;
                _p[n].startLifetime = 1000f;
                _p[n].remainingLifetime = 1000f * (1f - (LR2FalloutCloud.Picture(p.look) + 0.5f) / 16f);
                n++;
            }
            _shown = n;
            if (n > 0) _cloud.SetParticles(_p, n);
            else if (_cloud.particleCount > 0) _cloud.Clear();
        }

        private void Glass(float now)
        {
            int n = 0;
            for (int i = _shards.Count - 1; i >= 0; i--)
            {
                var s = _shards[i];
                float t = now - s.born;
                if (t < 0f) continue;
                // it reaches its speed of fall after about two seconds: 24 m/s
                const float Vt = 24f, Tau = Vt / 9.81f;
                float down = Vt * (t - Tau * (1f - Mathf.Exp(-t / Tau)));
                Vector3 at = s.from + s.speed * (1.6f * (1f - Mathf.Exp(-t / 1.6f)));
                at.y -= down;
                if (at.y < s.floor || t > 9f) { _shards[i] = _shards[_shards.Count - 1]; _shards.RemoveAt(_shards.Count - 1); continue; }
                // a pane turns over and flashes when it faces the light
                float face = Mathf.Abs(Mathf.Sin(t * s.turns + s.size * 90f)), flash = Mathf.Pow(face, 9f);
                float grey = Mathf.Lerp(0.20f, 1f, flash);
                _p[n].position = at;
                _p[n].velocity = Vector3.zero;
                _p[n].startSize = s.size * (0.45f + 0.55f * face);
                _p[n].startColor = new Color(grey, grey, grey * 0.97f, 0.9f);
                _p[n].randomSeed = (uint)(i * 104729 + 5);
                _p[n].startLifetime = 1000f;
                _p[n].remainingLifetime = 1000f * (1f - 5.5f / 16f);
                n++;
            }
            if (n > 0) _glass.SetParticles(_p, n);
            else if (_glass.particleCount > 0) _glass.Clear();
        }

        private ParticleSystem System_(string name, LR2FxLibrary lib, Material mat, int most, float widest, bool stretched)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;
            main.maxParticles = most;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var emission = ps.emission; emission.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            var sheet = ps.textureSheetAnimation;
            sheet.enabled = true;
            sheet.mode = ParticleSystemAnimationMode.Grid;
            sheet.numTilesX = Mathf.Max(1, lib.smokeLitTiles.x);
            sheet.numTilesY = Mathf.Max(1, lib.smokeLitTiles.y);
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.startFrame = new ParticleSystem.MinMaxCurve(0f);
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 0.999f));
            sheet.cycleCount = 1;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sortMode = ParticleSystemSortMode.Distance;
            r.maxParticleSize = widest;
            r.sortingFudge = stretched ? 0f : 2f;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            ps.Play();
            return ps;
        }
    }
}
