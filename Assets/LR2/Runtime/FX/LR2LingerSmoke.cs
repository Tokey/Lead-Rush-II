using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// 12-22 (user 16:31: "There can be in general smokes from destruction in the map"): the smoke that stays after something broke. The
    /// burst of a break (<see cref="LR2WallDust"/>, <see cref="LR2Blast"/>) is over in one to five seconds; this is what comes after it:
    /// <list type="bullet">
    /// <item><see cref="Rubble"/>: thin dust that rises off a heap of rubble for 20 to 45 s, more for a bigger fall, and a few veils that hang
    /// over head height and drift off with the wind.</item>
    /// <item><see cref="Burnt"/>: a narrow dark column over a drum that burnt out, 35 to 60 s.</item>
    /// <item><see cref="Crater"/> and <see cref="Wreck"/>: a wisp off a crater or a wrecked prop, 8 to 20 s.</item>
    /// <item><see cref="Fallen"/>: along something large that came down; it also starts a tall column far outside the map
    /// (<see cref="Far"/>), at most three, two to three minutes each.</item>
    /// </list>
    /// Held back on purpose: a soldier must stay visible. What rises starts small and thin and is wide only above head height, the wide veils
    /// are born over 2.7 m, puffs fade out in front of the eye (2.4 m), a source beside the viewer sends less, and there are never more than
    /// 14 sources and 190 near puffs. The part close to the floor goes to <see cref="LR2GroundHaze.AddSmoke"/>. Look only: bots do not see it,
    /// nothing is logged, no random number of the game is used. One set of systems for the scene, sent by hand.
    /// Off with <c>-lr2NoLingerSmoke</c>; scripted runs need <c>-lr2Look</c> or <c>-lr2LingerSmoke</c> (and the weapon effects v2).
    /// </summary>
    public sealed class LR2LingerSmoke : MonoBehaviour
    {
        public static bool Enabled => (s_enabled ??= !LR2RunFlags.HasFlag("-lr2NoLingerSmoke")
            && (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2Look") || LR2RunFlags.HasFlag("-lr2LingerSmoke"))) && LR2WeaponFxSettings.Enabled && !s_failed;
        /// <summary>For a comparison of what it costs, and for checks.</summary>
        internal static bool Hidden { get => s_hidden; set { s_hidden = value; if (s_it != null) s_it.Hide(); } }
        public static int Sent { get; private set; }

        private const int MaxSources = 14, MaxNear = 190, MaxColumns = 3;

        private struct Source
        {
            public Vector3 at, along;        // middle, and half the length of a long heap
            public float radius, strength, born, seconds, next, every, rise, life, size, ceiling;
            public Color colour;
            public bool dust, indoors, shaded;       // shaded: the colour has the dark of a roof in it already
        }

        private struct Pillar { public Vector3 at; public float born, seconds, next, strength; public LR2SmokeColumns.Column column; }

        private static LR2LingerSmoke s_it;
        private static bool? s_enabled;
        private static bool s_failed, s_hidden;
        private static uint s_seq = 991u;

        private readonly List<Source> _sources = new List<Source>(MaxSources);
        private readonly List<Pillar> _pillars = new List<Pillar>(MaxColumns);
        private ParticleSystem _wisps, _veils, _far;
        private Material _nearMat, _farMat;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_it = null; s_enabled = null; s_failed = s_hidden = false; s_seq = 991u; Sent = 0; }

        /// <summary>Makes the systems (with those of the wall dust, while a map loads).</summary>
        /// <summary>B424: whether any smoke stands anywhere.</summary>
        internal static bool Any => s_it != null && s_it._sources.Count > 0;

        /// <summary>B424: how thick the smoke that stands about is at a point, 0 to 1.</summary>
        internal static float Density(Vector3 p)
        {
            if (s_it == null) return 0f;
            float sum = 0f, now = Time.time;
            foreach (var s in s_it._sources)
            {
                float left = 1f - (now - s.born) / Mathf.Max(1f, s.seconds);
                if (left <= 0f) continue;
                Vector3 d = p - s.at;
                if (d.y > 0f) d.y *= 0.45f;      // it rises
                float reach = s.radius + 1f;
                float q = d.sqrMagnitude / (reach * reach);
                if (q < 1f) sum += (1f - q) * s.strength * left;
            }
            return Mathf.Min(1f, sum);
        }

        public static bool Ready()
        {
            if (s_it != null) return true;
            if (!Enabled) return false;
            var lib = LR2FxLibrary.Instance;
            if (lib == null || lib.smokeLit == null) { s_failed = true; return false; }
            LR2ParticleLightSync.Ensure();
            var go = new GameObject("[LR2 Linger Smoke]");
            DontDestroyOnLoad(go);
            s_it = go.AddComponent<LR2LingerSmoke>();
            s_it.Build(lib);
            return true;
        }

        /// <summary>Everything in the air goes, and nothing goes on smoking (a new map, a jump in a replay).</summary>
        public static void Clear()
        {
            if (s_it == null) return;
            s_it._sources.Clear();
            foreach (var p in s_it._pillars) LR2SmokeColumns.Drop(s_it.transform, p.column);
            s_it._pillars.Clear();
            s_it._wisps.Clear();
            s_it._veils.Clear();
            s_it._far.Clear();
        }

        public static string Describe() => s_it == null ? "linger smoke off"
            : $"linger smoke: {s_it._sources.Count} sources, {s_it._pillars.Count} far columns, {s_it._wisps.particleCount} wisps, {s_it._veils.particleCount} veils, {s_it._far.particleCount} far puffs, {Sent} sent";

        // ------------------------------------------------------------------------------------------------ what smokes

        /// <summary>A piece of wall of <paramref name="area"/> m2 came to rest at <paramref name="at"/> (on the floor).</summary>
        public static void Rubble(Vector3 at, float area, Color colour)
        {
            if (area < 0.12f || !Enabled || !Ready()) return;
            // the pieces of one fall land within a second or two: one heap, one source
            var list = s_it._sources;
            for (int i = 0; i < list.Count; i++)
            {
                var s = list[i];
                if (!s.dust || (s.at - at).sqrMagnitude > 2.6f * 2.6f) continue;
                float more = Mathf.Min(1f, s.strength + area * 0.16f);
                if (more - s.strength > 0.02f && Time.time - s.born > 6f) s.born = Time.time - 3f;       // it is stirred up again
                s.strength = more;
                s.seconds = Mathf.Lerp(20f, 45f, more);
                s.radius = Mathf.Min(1.6f, s.radius + area * 0.08f);
                list[i] = s;
                return;
            }
            Add(new Source
            {
                at = at, radius = Mathf.Clamp(0.4f + area * 0.15f, 0.4f, 1.2f), strength = Mathf.Clamp01(0.18f + area * 0.16f), seconds = Mathf.Lerp(20f, 45f, Mathf.Clamp01(area * 0.2f)),
                every = 0.75f, rise = 0.32f, life = 9f, size = 0.55f, colour = colour, dust = true, shaded = true
            });
        }

        /// <summary>A drum or a gas bottle burnt out here; <paramref name="size"/> as for <see cref="LR2Blast.Fuel"/>.</summary>
        public static void Burnt(Vector3 at, float size)
        {
            if (!Enabled || !Ready()) return;
            float k = Mathf.Clamp(size, 0.5f, 2.5f);
            Vector3 foot = Floor(at);
            Add(new Source
            {
                at = foot + Vector3.up * 0.2f, radius = 0.18f, strength = 1f, seconds = 30f + 12f * k, every = 0.42f, rise = 1.0f, life = 6.5f, size = 0.30f + 0.12f * k,
                colour = new Color(0.13f, 0.125f, 0.12f, 0.95f)
            });
            LR2GroundHaze.AddSmoke(foot, 1.8f + 0.5f * k, 0.35f, new Color(0.22f, 0.21f, 0.20f), 25f);
        }

        /// <summary>12-24: rain on something hot: one small pale wisp. The caller sends them at its own uneven times.</summary>
        public static void Steam(Vector3 at, float share)
        {
            if (share < 0.05f || LR2World.AirDensity < 0.05f || !Enabled || !Ready() || s_it._wisps.particleCount + s_it._veils.particleCount >= MaxNear) return;
            Vector2 wind = LR2FireKit.WindNow;
            Vector3 from = at + new Vector3(R(-0.2f, 0.2f), R(0f, 0.2f), R(-0.2f, 0.2f));
            Send(s_it._wisps, from, new Vector3(wind.x * 0.18f + R(-0.15f, 0.15f), R(0.55f, 1.1f), wind.y * 0.18f + R(-0.15f, 0.15f)), R(1.6f, 2.8f), R(0.18f, 0.4f),
                new Color(0.72f, 0.74f, 0.77f), 0.24f * share * R(0.35f, 1f));
        }

        /// <summary>A grenade went off here.</summary>
        public static void Crater(Vector3 at)
        {
            if (!Enabled || !Ready()) return;
            Vector3 foot = Floor(at);
            Add(new Source { at = foot, radius = 0.4f, strength = 0.55f, seconds = 18f, every = 0.6f, rise = 0.45f, life = 6f, size = 0.35f, colour = new Color(0.50f, 0.48f, 0.45f, 0.8f), dust = true });
            LR2GroundHaze.AddSmoke(foot, 2.4f, 0.30f, new Color(0.48f, 0.46f, 0.43f), 16f);
        }

        /// <summary>B424: the thin grey smoke of a magazine fired in one place, for pictures and films.</summary>
        internal static void Gun(Vector3 at, float strength, float seconds)
        {
            if (!Enabled || !Ready()) return;
            Add(new Source { at = at, radius = 0.5f, strength = strength, seconds = seconds, every = 0.32f, rise = 0.10f, life = 6f, size = 0.5f, colour = new Color(0.44f, 0.43f, 0.42f, 0.3f), shaded = true });
        }

        /// <summary>A prop broke apart (not its glass).</summary>
        public static void Wreck(Vector3 centre, Vector3 size, SurfaceType surface)
        {
            if (surface == SurfaceType.Glass || surface == SurfaceType.Plastic || size.x * size.y * size.z < 0.25f || !Enabled || !Ready()) return;
            LR2DustSim.Wrecked(centre, size, surface);
            Vector3 foot = Floor(centre);
            Color c = surface == SurfaceType.Wood ? new Color(0.58f, 0.50f, 0.40f, 0.8f) : surface == SurfaceType.Metal ? new Color(0.42f, 0.38f, 0.34f, 0.8f) : new Color(0.62f, 0.60f, 0.56f, 0.8f);
            Add(new Source { at = foot, radius = Mathf.Clamp(Mathf.Max(size.x, size.z) * 0.4f, 0.3f, 1f), strength = 0.35f, seconds = 11f, every = 0.8f, rise = 0.35f, life = 6f, size = 0.45f, colour = c, dust = true });
        }

        /// <summary>Something large lies from <paramref name="from"/> to <paramref name="to"/> (on the floor) now: smoke all along it, veils over it, and a
        /// tall column far away.</summary>
        public static void Fallen(Vector3 from, Vector3 to, float width, Color colour)
        {
            if (!Enabled || !Ready()) return;
            float length = Vector3.Distance(from, to);
            int parts = Mathf.Clamp(Mathf.RoundToInt(length / 4f), 1, 4);
            for (int i = 0; i < parts; i++)
            {
                float a = (i + 0.5f) / parts;
                Vector3 low = Vector3.Lerp(from, to, a), at = Floor(low + Vector3.up * 2f);      // the top of what lies there
                Add(new Source
                {
                    at = at + Vector3.up * 0.4f, along = (to - from) * (0.5f / parts), radius = width * 0.6f, strength = 1f, seconds = 60f, every = 0.5f, rise = 0.4f, life = 11f, size = 0.8f,
                    colour = colour, dust = true
                });
                LR2GroundHaze.AddSmoke(low, width + 2.2f, 0.75f, colour, 45f);
            }
            Far((from + to) * 0.5f);
        }

        /// <summary>A tall column behind the edge of the map, on the side of <paramref name="near"/>: something out there burns too.</summary>
        public static void Far(Vector3 near)
        {
            if (!Enabled || !Ready() || s_it._pillars.Count >= MaxColumns) return;
            // away from the middle of the map (all maps lie round the origin), never behind another one
            float turn = near.x * near.x + near.z * near.z > 9f ? Mathf.Atan2(near.x, near.z) : Next() * Mathf.PI * 2f;
            Vector3 at = Vector3.zero;
            for (int tries = 0; tries < 8; tries++)
            {
                float a = turn + R(-0.7f, 0.7f) + tries * 0.5f, d = R(95f, 135f);
                at = new Vector3(Mathf.Sin(a) * d, -1.5f, Mathf.Cos(a) * d);
                bool free = true;
                foreach (var p in s_it._pillars) if (Vector3.Angle(p.at, at) < 35f) free = false;
                if (free) break;
            }
            var pillar = new Pillar { at = at, born = Time.time + 1.5f, seconds = R(130f, 180f), strength = R(0.8f, 1f) };
            // the simulated column, where its sheets are: it comes up and goes as the puffs would
            if (LR2SmokeColumns.Enabled)
            {
                int seed = Mathf.RoundToInt(at.x * 17f) * 7919 ^ Mathf.RoundToInt(at.z * 17f);
                pillar.column = LR2SmokeColumns.Add(s_it.transform, at, 38f + 22f * (pillar.strength - 0.8f) * 5f, false, 0.92f, 0.6f, seed);
                pillar.column.Strength = 0f;
            }
            s_it._pillars.Add(pillar);
        }

        private static void Add(Source s)
        {
            float air = LR2AirVolume.AirAt(s.at);
            if (air < 0.02f) return;
            if (air < 0.99f)
            {
                float k = Mathf.Sqrt(air);
                s.seconds *= Mathf.Lerp(0.18f, 1f, k);
                s.life *= Mathf.Lerp(0.32f, 1f, k);
                s.rise *= air;
            }
            var list = s_it._sources;
            // full: the weakest one that is nearly over makes room
            if (list.Count >= MaxSources)
            {
                int worst = 0;
                float least = float.MaxValue;
                for (int i = 0; i < list.Count; i++)
                {
                    float left = Left(list[i]);
                    if (left < least) { least = left; worst = i; }
                }
                if (least > s.strength) return;
                list.RemoveAt(worst);
            }
            s.born = Time.time;
            s.next = Time.time + 0.5f;       // the burst of the break is thick enough for the first moment
            s.ceiling = Physics.Raycast(s.at + Vector3.up * 0.3f, Vector3.up, out var roof, 14f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? roof.distance + 0.3f : 99f;
            s.indoors = s.ceiling < 90f;
            if (s.dust)
            {
                var weather = WeatherSystem.Instance;
                if (weather != null && !s.indoors) s.strength *= Mathf.Lerp(1f, 0.4f, weather.Wetness);      // rain binds dust
                if (s.indoors && !s.shaded) { s.colour.r *= 0.62f; s.colour.g *= 0.62f; s.colour.b *= 0.62f; }            // no sky lights it there (as LR2WallDust)
            }
            list.Add(s);
        }

        private static float Left(in Source s) => s.strength * Mathf.Clamp01(1f - (Time.time - s.born) / Mathf.Max(1f, s.seconds));

        private static Vector3 Floor(Vector3 at) =>
            Physics.Raycast(at + Vector3.up * 0.3f, Vector3.down, out var hit, 6f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? hit.point : at;

        // ------------------------------------------------------------------------------------------------ every frame

        private void Update()
        {
            float now = Time.time;
            if (_sources.Count > 0 || _pillars.Count > 0) LR2FireKit.Tick();
            if (_sources.Count > 0)
            {
                bool eyes = LR2ParticleLightSync.HasView;
                Vector2 wind = LR2FireKit.WindNow;
                for (int i = _sources.Count - 1; i >= 0; i--)
                {
                    var s = _sources[i];
                    float age = now - s.born;
                    if (age > s.seconds) { _sources.RemoveAt(i); continue; }
                    if (now < s.next) continue;
                    float left = Mathf.Clamp01(1f - age / s.seconds);
                    float wait = s.every * Mathf.Lerp(1.9f, 1f, left);
                    float share = s.strength * Mathf.Pow(left, 0.8f);
                    if (eyes)
                    {
                        Vector3 eye = LR2ParticleLightSync.ViewNear(s.at);
                        Vector3 flat = eye - s.at;
                        float far = flat.magnitude;
                        flat.y = 0f;
                        if (far > 90f) { s.next = now + 1f; _sources[i] = s; continue; }      // nobody sees it
                        // beside the viewer: thinner, so that he does not stand in it
                        if (flat.magnitude < s.radius + s.along.magnitude + 1.6f) { share *= 0.35f; wait *= 1.6f; }
                    }
                    s.next = now + wait * R(0.75f, 1.25f);
                    if (_wisps.particleCount + _veils.particleCount < MaxNear)
                    {
                        Wisp(s, share, s.indoors ? Vector2.zero : wind);
                        // veils over head height: the first ones soon, then fewer and fewer
                        if (s.dust && s.strength > 0.4f && s.ceiling > 3.4f && _veils.particleCount < 26 && Next() < 0.16f * left) Veil(s, share, s.indoors ? Vector2.zero : wind);
                    }
                    _sources[i] = s;
                }
            }
            if (_pillars.Count > 0) Pillars(now);
        }

        private void Wisp(in Source s, float share, Vector2 wind)
        {
            float life = s.life * R(0.8f, 1.2f), rise = s.rise * R(0.75f, 1.3f);
            // under a roof it stops below it
            if (s.indoors) rise = Mathf.Min(rise, Mathf.Max(0.05f, (s.ceiling - 0.9f) / life));
            float a = Next() * Mathf.PI * 2f, r = s.radius * Mathf.Sqrt(Next());
            Vector3 at = s.at + s.along * R(-1f, 1f) + new Vector3(Mathf.Cos(a) * r, R(0f, 0.15f), Mathf.Sin(a) * r);
            float alpha = s.colour.a * share * (s.dust ? 0.10f : 0.32f);
            Color colour = s.colour;
            // what still burns in the rain: its black smoke turns grey-white
            if (!s.dust && !s.indoors && LR2FireKit.Enabled) colour = Color.Lerp(colour, new Color(0.5f, 0.51f, 0.53f, colour.a), 0.7f * LR2FireKit.Soak.z);
            float apart = s.indoors ? 0.08f : 0.18f;       // m/s to the sides: under a roof there are walls close by
            Send(_wisps, at, new Vector3(wind.x * 0.18f + R(-apart, apart), rise, wind.y * 0.18f + R(-apart, apart)), life, s.size * R(0.8f, 1.25f), colour, alpha);
        }

        private void Veil(in Source s, float share, Vector2 wind)
        {
            float a = Next() * Mathf.PI * 2f, r = 0.5f + 1.6f * Next(), size = R(2.1f, 3.1f);
            float low = 2.7f + size * 0.3f, high = Mathf.Min(s.ceiling - 0.7f, low + 1.6f);
            if (high < low) return;
            Vector3 at = s.at + s.along * R(-1f, 1f) + new Vector3(Mathf.Cos(a) * r, R(low, high), Mathf.Sin(a) * r);
            float life = R(18f, 32f);
            float rise = s.indoors ? 0f : R(0.03f, 0.09f);
            float apart = s.indoors ? 0.05f : 0.12f;       // they live up to half a minute: more would carry them through walls
            Send(_veils, at, new Vector3(wind.x * 0.15f + R(-apart, apart), rise, wind.y * 0.15f + R(-apart, apart)), life, size, s.colour, 0.075f * share);
        }

        private void Pillars(float now)
        {
            // the sun does not reach the smoke round a viewer who stands under a roof; this smoke stands in the open all the same
            _farMat.SetFloat(SunScale, 1f / Mathf.Max(0.1f, LR2ParticleLightSync.SunShare));
            Vector2 wind = LR2FireKit.WindNow;
            for (int i = _pillars.Count - 1; i >= 0; i--)
            {
                var p = _pillars[i];
                float age = now - p.born;
                if (age > p.seconds) { LR2SmokeColumns.Drop(transform, p.column); _pillars.RemoveAt(i); continue; }
                float strength = p.strength * Mathf.Clamp01(age / 12f) * Mathf.Clamp01((p.seconds - age) / 45f);
                if (p.column != null) { p.column.Strength = s_hidden ? 0f : Mathf.Clamp01(strength); continue; }
                if (age < 0f || now < p.next) continue;
                p.next = now + R(0.75f, 1.05f);
                _pillars[i] = p;
                Vector3 at = p.at + new Vector3(R(-1.5f, 1.5f), 0f, R(-1.5f, 1.5f));
                Send(_far, at, new Vector3(wind.x * 0.30f + R(-0.45f, 0.45f), R(2.0f, 2.9f), wind.y * 0.30f + R(-0.45f, 0.45f)), R(17f, 24f), R(5f, 7.5f), new Color(0.17f, 0.16f, 0.15f), 0.42f * strength);
            }
        }

        // ------------------------------------------------------------------------------------------------ the systems

        private static readonly int SunScale = Shader.PropertyToID("_SunScale");

        private void Build(LR2FxLibrary lib)
        {
            _nearMat = new Material(lib.smokeLit) { name = lib.smokeLit.name + " (linger)", hideFlags = HideFlags.DontSave };
            _nearMat.SetFloat("_SoftFade", 0.7f);
            _nearMat.SetFloat("_NearFade", 2.4f);
            _farMat = new Material(lib.smokeLit) { name = lib.smokeLit.name + " (far smoke)", hideFlags = HideFlags.DontSave };
            _farMat.SetFloat("_SoftFade", 2f);
            _farMat.SetFloat("_NearFade", 0f);
            _wisps = Make("Wisps", lib, _nearMat, 170, 4.2f, 0.42f, 0.45f, 0.45f, 0.12f);
            _veils = Make("Veils", lib, _nearMat, 30, 1.2f, 0.22f, 0.25f, 0.55f, 0.16f);
            _far = Make("Far", lib, _farMat, 90, 2.4f, 1.1f, 0.05f, 0.6f, 0.08f);
            Hide();
        }

        private void Hide()
        {
            foreach (var ps in new[] { _wisps, _veils, _far }) if (ps != null) ps.GetComponent<ParticleSystemRenderer>().enabled = !s_hidden;
        }

        private void OnDestroy()
        {
            if (_nearMat != null) Destroy(_nearMat);
            if (_farMat != null) Destroy(_farMat);
            if (s_it == this) s_it = null;
        }

        /// <param name="grow">How many times its size a puff gains over its life.</param>
        /// <param name="widest">The largest share of the picture's height one puff may fill.</param>
        /// <param name="fadeIn">Share of its life in which it comes up.</param>
        private ParticleSystem Make(string name, LR2FxLibrary lib, Material mat, int most, float grow, float stir, float swirl, float widest, float fadeIn)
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
            main.startRotation = 0f;       // the light is in the picture: a puff must not roll
            main.maxParticles = most;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var noise = ps.noise;
            noise.enabled = true;
            noise.damping = true;
            noise.quality = ParticleSystemNoiseQuality.Medium;
            noise.strength = stir;
            noise.frequency = swirl;
            noise.scrollSpeed = 0.24f;
            noise.octaveCount = 2;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f, 0f, grow * 1.5f), new Keyframe(1f, 1f + grow, grow * 0.6f, 0f)));
            var color = ps.colorOverLifetime;
            color.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, fadeIn), new GradientAlphaKey(0.7f, 0.45f), new GradientAlphaKey(0.28f, 0.75f), new GradientAlphaKey(0f, 1f) });
            color.color = g;
            var sheet = ps.textureSheetAnimation;
            sheet.enabled = true;
            sheet.mode = ParticleSystemAnimationMode.Grid;
            sheet.numTilesX = Mathf.Max(1, lib.smokeLitTiles.x);
            sheet.numTilesY = Mathf.Max(1, lib.smokeLitTiles.y);
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            // one picture of the sheet for each puff (startFrame picks only the first in the Unity 7 beta, see LR2Blast)
            sheet.startFrame = new ParticleSystem.MinMaxCurve(0f);
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0.999f);
            sheet.cycleCount = 1;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sortMode = ParticleSystemSortMode.Distance;
            r.maxParticleSize = widest;
            r.sortingFudge = 2f;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            ps.Play();
            return ps;
        }

        private static void Send(ParticleSystem ps, Vector3 at, Vector3 velocity, float life, float size, Color c, float alpha)
        {
            if (s_it == null || ps != s_it._far) alpha *= LR2DustSim.Edge(at, 0.35f);
            if (alpha < 0.004f) return;
            float shade = R(0.88f, 1.06f);
            var ep = new ParticleSystem.EmitParams
            {
                position = at, velocity = velocity, startLifetime = life, startSize = size, rotation = 0f,
                startColor = new Color(c.r * shade, c.g * shade, c.b * shade, Mathf.Clamp01(alpha)),
                randomSeed = s_seq * 2654435761u, applyShapeToPosition = false,
            };
            ps.Emit(ep, 1);
            Sent++;
        }

        // numbers of its own, so the game's random numbers do not move
        private static float Next()
        {
            uint h = s_seq++ * 0x9e3779b9u;
            h ^= h >> 15; h *= 0x2c1b3c6du; h ^= h >> 12; h *= 0x297a2d39u; h ^= h >> 15;
            return (h >> 8) * (1f / 16777216f);
        }

        private static float R(float a, float b) => a + (b - a) * Next();
    }
}
