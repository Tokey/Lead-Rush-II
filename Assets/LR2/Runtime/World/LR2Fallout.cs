using System.Collections.Generic;
using LR2.Combat;
using LR2.Core;
using LR2.FX;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// 12-22 (user: "Dust and debris all over after, kinda like BF4", "Debris damage", "Similar to bf6"): what a large thing does to the place
    /// where it lands. A dust front runs out over the ground and is stopped by walls, dust hangs over a part of the map and thins out
    /// over a minute and a half, bricks, lumps and bent steel fly and stay where they come to rest, thin dust lies on the ground and a
    /// little smoke goes up there for the rest of the match.
    /// <para>The dust is a function of the time since the blow alone, and the pieces fly in fixed steps from fixed numbers, so a replay
    /// can be put to any moment. Everything is made while the map loads (<see cref="Prepare"/>). A soldier 15 m away can be seen again
    /// some 5 s after the blow: the numbers in <see cref="LR2FalloutCloud"/> and <see cref="Haze"/> are held to that (measured outside the game).</para>
    /// Only what <see cref="LR2Levolution"/> builds calls this. The look of it needs the weapon effects v2; the pieces and their hits do not.
    /// </summary>
    internal sealed partial class LR2Fallout : MonoBehaviour
    {
        public enum Kind { Brick, Concrete, Steel, Water }

        /// <summary>One blow: something came down on the ground here.</summary>
        public struct Blow
        {
            public Vector3 at, along, push;      // on the ground; half its length; flat direction in which it was going
            public Kind kind;
            public float power;                  // 1: a chimney's section, a counterweight; 0.4 a boom's end
            public float wide;                   // half the width of what lies there: the pieces start beside it
            public int seed;
            public bool ownDust;                 // the simulated cloud stays away: the city's events bring theirs, the size of a street
        }

        private const int MaxPuffs = 210, Rays = LR2FalloutCloud.Rays, Veils = 15, Motes = 70, MaxMarks = 5;
        private const float FrontLife = 16f, HangLife = 100f;
        // the light of lamps and fires in the dust, over what one surface would get: it goes from grain to grain (LR2DustLights)
        private const float LampScale = 1.7f;

        private static LR2Fallout s_it;
        private readonly List<LR2FalloutCloud.Puff> _puffs = new List<LR2FalloutCloud.Puff>(MaxPuffs);
        private ParticleSystem _front, _hang, _dots;
        private readonly ParticleSystem.Particle[] _p = new ParticleSystem.Particle[Drops + Hops];     // the most that any of the systems has
        private Material _frontMat, _dotMat;
        private LocalVolumetricFog _fog;
        private Vector3 _hangAt;
        private float _hangFrom = -999f, _hangPower, _nextWisp;
        private Color _hangColour;
        private readonly List<(Vector3 at, Color colour)> _smokes = new List<(Vector3, Color)>();
        private readonly DecalProjector[] _marks = new DecalProjector[MaxMarks];
        private readonly float[] _markSize = new float[MaxMarks];
        private int _marksUsed;
        private float _findLamps;
        private Material _markMat;
        private Texture2D _markTex;
        private static readonly float[] s_low = new float[Rays], s_over = new float[Rays];

        /// <summary>For the log and the picture runs.</summary>
        /// <summary>Film stage: how much of the hanging dust there is in this shot (1 = as in play).</summary>
        internal static float HangsMuch = 1f;
        internal static bool Lit { get; private set; }     // it keeps LR2DustLights going
        public static string Describe() => s_it == null ? "no fallout"
            : System.FormattableString.Invariant($"fallout: {s_it._puffs.Count} puffs, {Flying} of {Thrown} pieces in the air, hits {Hits}, haze {Haze(Time.time - s_it._hangFrom) * s_it._hangPower:0.00}, {s_it._marksUsed} marks");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_it = null; Hits = 0; Lit = false; }

        /// <summary>Makes all of it for a structure under <paramref name="owner"/> (dies with the map).</summary>
        public static void Prepare(Transform owner, Kind kind, Material brick, Material core, Material steel, Material dark)
        {
            if (s_it != null) return;
            var go = new GameObject("[LR2 Fallout]");
            go.transform.SetParent(owner.parent, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            s_it = go.AddComponent<LR2Fallout>();
            s_it.MakePieces(kind, brick, core, steel, dark);
            var lib = LR2FxLibrary.Instance;
            if (lib == null || lib.smokeLit == null || !LR2WeaponFxSettings.Enabled) return;
            LR2ParticleLightSync.Ensure();
            s_it.MakeDust(lib);
            if (kind == Kind.Water) s_it.MakeWater(lib);
            s_it._findLamps = Time.time + 3f;
            s_it.MakeMarks(lib, kind);
        }

        public static Color ColourOf(Kind kind)
        {
            switch (kind)
            {
                case Kind.Brick: return new Color(0.60f, 0.49f, 0.41f);
                case Kind.Concrete: return new Color(0.62f, 0.59f, 0.54f);
                case Kind.Water: return new Color(0.55f, 0.55f, 0.53f);
                default: return new Color(0.57f, 0.54f, 0.49f);
            }
        }

        /// <summary>A blow that fell <paramref name="since"/> seconds ago (0: now). <paramref name="hurts"/>: its pieces hit soldiers
        /// (never in a replay).</summary>
        public static void Drop(in Blow b, float since, bool hurts, Combatant by)
        {
            if (s_it == null) return;
            long from = LR2LevoClock.Begin;
            s_it.Throw(b, since, hurts && !NetWorld.Shows, by);      // a client's pieces fly, the server's hurt
            LR2LevoClock.Took("pieces thrown", from);
            if (s_it._front == null) return;
            from = LR2LevoClock.Begin;
            s_it.Dust(b, since);
            if (!b.ownDust) LR2DustSim.Fell(b.at, b.along, b.push, b.wide, b.power, (int)b.kind, b.seed, since);
            LR2LevoClock.Took("dust set off", from);
            if (b.kind == Kind.Water && b.power > 0.8f) s_it.Spill(b, since);
        }

        /// <summary>A little smoke of its own colour off a hot or crushed place, for some 12 s.</summary>
        public static void Smoulder(Vector3 at, Color colour, float size, int puffs)
        {
            if (s_it == null || s_it._front == null) return;
            colour.a = 1f;
            for (int i = 0; i < puffs && s_it._puffs.Count < MaxPuffs; i++)
                s_it._puffs.Add(new LR2FalloutCloud.Puff
                {
                    from = at, dir = new Vector3(R(puffs, i, -1f, 1f), 0f, R(puffs, i + 50, -1f, 1f)), reach = size * 1.6f, born = Time.time + i * 0.35f, size = size * R(puffs, i + 70, 1.6f, 2.8f),
                    high = R(puffs, i + 90, 1.5f, 4f), alpha = 0.34f, hold = 1.5f, thins = 3f, life = 13f, shade = 1f, look = (uint)(i * 6151 + 11), own = colour
                });
        }

        /// <summary>Its n-th object is on for a frame with nothing to see in it, the one before goes off; false when there is none left.</summary>
        public static bool Warm(int n)
        {
            var f = s_it;
            if (f == null || f._marksUsed > 0 || f._flightEnds >= 0f || f._puffs.Count > 0) return false;
            GameObject At(int i) => i < 0 ? null : i < f._heaps.Count ? f._heaps[i].go : i == f._heaps.Count ? f._marks[0] != null ? f._marks[0].gameObject : null : i == f._heaps.Count + 1 ? f._wave : null;
            GameObject was = At(n - 1), now = At(n);
            if (was != null) was.SetActive(false);
            if (now != null) now.SetActive(true);
            return n < f._heaps.Count + 2;
        }

        /// <summary>Nothing has fallen (a replay goes back).</summary>
        public static void Clear()
        {
            if (s_it == null) return;
            s_it._puffs.Clear();
            s_it._smokes.Clear();
            s_it._hangFrom = -999f;
            s_it._hangPower = 0f;
            for (int i = 0; i < s_it._marksUsed; i++) if (s_it._marks[i] != null) s_it._marks[i].gameObject.SetActive(false);
            s_it._marksUsed = 0;
            s_it.TakeBackPieces();
            if (s_it._front != null) { s_it._front.Clear(); s_it._hang.Clear(); s_it._dots.Clear(); }
            if (s_it._fog != null) s_it._fog.gameObject.SetActive(false);
            s_it.DryWater();
            LR2DustLights.Off();
        }

        // ------------------------------------------------------------------------------------------------ how thick, by time

        /// <summary>What hangs in the air afterwards, 0..1.</summary>
        public static float Haze(float t) => t <= 0f ? 0f : Mathf.SmoothStep(0f, 1f, t / 5f) * Mathf.Exp(-Mathf.Max(0f, t - 5f) / 38f) * Mathf.Clamp01((HangLife - t) / 20f);

        /// <summary>Metres one can look through the haze at its thickest (the light falls to 1/e).</summary>
        public const float ThickestPath = 55f;

        private static float R(int seed, int n, float a, float b) => Mathf.Lerp(a, b, LR2ShellMesh.Rnd(seed, n, 5171));

        // ------------------------------------------------------------------------------------------------ dust

        private void Dust(in Blow b, float since)
        {
            Color colour = ColourOf(b.kind);
            var weather = WeatherSystem.Instance;
            // wet ground binds some of it, but what was inside the thing is dry
            float dry = weather != null ? Mathf.Lerp(1f, 0.72f, weather.Wetness) : 1f, much = b.power * dry * (b.kind == Kind.Water ? 0.85f : 1f);
            float born = Time.time - since;
            if (since < FrontLife)
            {
                for (int i = 0; i < Rays; i++)
                {
                    float a = i * Mathf.PI * 2f / Rays;
                    var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                    s_low[i] = Way(b.at + Vector3.up * 0.7f, dir);
                    s_over[i] = Way(b.at + Vector3.up * 2.5f, dir);
                }
                LR2FalloutCloud.Make(_puffs, MaxPuffs, b.at, b.along, b.push, b.power, Mathf.Clamp01(0.25f + 0.75f * much), b.seed, born, s_low, s_over);
                if (since < 0.5f)
                {
                    LR2GroundHaze.Blast(b.at + Vector3.up * 0.3f, Mathf.Lerp(6f, 13f, b.power), Mathf.Lerp(0.8f, 1.6f, b.power));
                    for (int i = 0; i < 3; i++)
                    {
                        Vector3 at = b.at + b.along * (i - 1) * 0.8f + b.push * (i * 1.5f);
                        LR2GroundHaze.AddSmoke(at, 5.5f, 0.6f * much, colour, 5f);
                    }
                }
            }
            if (since < 60f) LR2GroundHaze.AddSmoke(b.at, 6f, 0.6f * much * (1f - since / 60f), colour, 60f - since);
            if (_hangPower <= 0f || Time.time - _hangFrom > HangLife)
            {
                _hangFrom = born;
                _hangAt = b.at;
                _hangPower = much;
                _hangColour = colour;
            }
            else
            {
                _hangPower = Mathf.Min(1f, _hangPower + 0.4f * much);
                if (b.at.y < _hangAt.y - 1f) _hangAt = b.at;       // the roof went first, the rest is on the ground
            }
            _smokes.Add((b.at + b.along * 0.5f, colour));
            _nextWisp = Time.time + 20f;
            Mark(b, since);
        }

        private static float Way(Vector3 eye, Vector3 dir) =>
            Physics.Raycast(eye, dir, out var hit, 30f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? hit.distance : 30f;

        private void LateUpdate()
        {
            long from = LR2LevoClock.Begin;
            bool flies = _flightEnds >= 0f;
            Fly();
            if (flies) LR2LevoClock.Took("pieces in the air", from);
            if (_front == null) return;
            float now = Time.time;
            if (_findLamps > 0f && now >= _findLamps) { _findLamps = -1f; LR2DustLights.Find(); }
            bool hangs = _hangPower > 0f && now - _hangFrom < HangLife;
            if (hangs || _puffs.Count > 0) LR2DustLights.Tick(hangs ? _hangAt : _puffs[0].from);
            else if (!LR2DustSim.Busy) LR2DustLights.Off();
            Lit = hangs || _puffs.Count > 0;
            if (_spillFrom > -900f || _wetGrows >= 0f) Water(now);
            if (_smokes.Count > 0 && now >= _nextWisp)
            {
                // a little goes on rising out of the heap until the match is over
                _nextWisp = now + 17f;
                int i = (int)(now * 0.06f) % _smokes.Count;
                LR2LingerSmoke.Rubble(_smokes[i].at, 0.9f, _smokes[i].colour);
            }
            if (_puffs.Count > 0) Front(now);
            else if (_front.particleCount > 0) _front.Clear();
            Hang(now);
        }

        private void Front(float now)
        {
            int n = 0;
            float wind = WeatherSystem.Wind;
            Vector3 eye = LR2ParticleLightSync.HasView ? LR2ParticleLightSync.ViewPosition : Vector3.up * 1000f;
            Color c = _hangColour;
            for (int i = _puffs.Count - 1; i >= 0; i--)
            {
                var p = _puffs[i];
                float t = now - p.born;
                if (t > p.life) { _puffs.RemoveAt(i); continue; }
                if (!LR2FalloutCloud.At(p, t, wind, out Vector3 at, out float size, out float alpha)) continue;
                // no puff right in front of the eye: it would fill the picture and cost the most
                float near = (at - eye).magnitude;
                alpha *= Mathf.Clamp01((near - size * 0.12f) / (size * 0.3f)) * (p.own.a > 0f ? 1f : LR2DustSim.Edge(at, 0.2f));     // the simulated dust stands there
                if (alpha < 0.004f) continue;
                if (p.own.a > 0f) Put(n++, at, size, new Color(p.own.r, p.own.g, p.own.b, alpha), p.look);
                else Put(n++, at, size, new Color(c.r * p.shade, c.g * p.shade, c.b * p.shade, alpha), p.look);
            }
            _front.SetParticles(_p, n);
        }

        private void Put(int i, Vector3 at, float size, Color c, uint look)
        {
            _p[i].position = at;
            _p[i].velocity = Vector3.zero;
            _p[i].startSize = size;
            _p[i].startColor = c;
            _p[i].randomSeed = look;
            _p[i].startLifetime = 1000f;
            _p[i].remainingLifetime = 1000f * (1f - (LR2FalloutCloud.Picture(look) + 0.5f) / 16f);      // which picture of the sheet
        }

        private void Hang(float now)
        {
            float t = now - _hangFrom, k = t < HangLife ? Haze(t) * _hangPower * HangsMuch * LR2DustSim.Edge(_hangAt, 0.45f) : 0f;
            if (_fog != null)
            {
                bool on = k > 0.012f;
                if (_fog.gameObject.activeSelf != on) _fog.gameObject.SetActive(on);
                if (on)
                {
                    _fog.transform.position = _hangAt + Vector3.up * 3f;
                    _fog.parameters.albedo = _hangColour;
                    _fog.parameters.meanFreePath = Mathf.Min(900f, ThickestPath / k);
                }
            }
            if (k <= 0.012f)
            {
                if (_hang.particleCount > 0) _hang.Clear();
                if (_dots.particleCount > 0) _dots.Clear();
                return;
            }
            float wind = WeatherSystem.Wind;
            for (int i = 0; i < Veils; i++)
            {
                float a = i * 2.39996f, r = 22f * Mathf.Sqrt((i + 0.5f) / Veils), breathe = 0.7f + 0.3f * Mathf.Sin(now * 0.21f + i * 1.7f);
                var at = new Vector3(Mathf.Cos(a) * r + wind * 0.22f * t, R(i, 71, 1.8f, 5.6f), Mathf.Sin(a) * r);
                Put(i, _hangAt + at, R(i, 72, 7.5f, 11f), new Color(_hangColour.r, _hangColour.g, _hangColour.b, 0.17f * k * breathe * (1.15f - r / 36f)), (uint)(i * 7919 + 13));
            }
            _hang.SetParticles(_p, Veils);
            // fine grains in the light round the eye
            Vector3 eye = LR2ParticleLightSync.HasView ? LR2ParticleLightSync.ViewPosition : _hangAt;
            float close = Mathf.Clamp01(1.4f - (eye - _hangAt).magnitude / 26f) * Mathf.Clamp01(k * 1.6f);
            int n = 0;
            for (int i = 0; close > 0.02f && i < Motes; i++)
            {
                Vector3 g = new Vector3(R(i, 81, 0f, 9f) + (0.10f + 0.3f * wind) * t, R(i, 82, 0f, 4f) - 0.035f * t, R(i, 83, 0f, 9f) + 0.25f * Mathf.Sin(t * 0.4f + i));
                g = new Vector3(Mathf.Repeat(g.x - eye.x, 9f) - 4.5f, Mathf.Repeat(g.y - eye.y, 4f) - 2f, Mathf.Repeat(g.z - eye.z, 9f) - 4.5f);
                float edge = Mathf.Clamp01((4.5f - Mathf.Max(Mathf.Abs(g.x), Mathf.Abs(g.z))) / 1.2f) * Mathf.Clamp01((g.magnitude - 0.7f) / 0.8f);
                Put(n++, eye + g, R(i, 84, 0.012f, 0.026f), new Color(1f, 0.96f, 0.9f, 0.5f * close * edge), (uint)(i * 104729 + 5));
            }
            _dots.SetParticles(_p, n);
        }

        private void MakeDust(LR2FxLibrary lib)
        {
            _frontMat = new Material(lib.smokeLit) { name = lib.smokeLit.name + " (fallout)", hideFlags = HideFlags.DontSave };
            _frontMat.SetFloat("_SoftFade", 1.5f);
            _frontMat.SetFloat("_AmbientScale", 1.25f);       // tall and pale: it gets the sky from all sides
            _frontMat.SetFloat("_NearFade", 1.8f);
            _frontMat.SetFloat("_LampScale", LampScale);
            _dotMat = new Material(lib.smokeLit) { name = lib.smokeLit.name + " (fallout grains)", hideFlags = HideFlags.DontSave };
            _dotMat.SetFloat("_SoftFade", 0.02f);
            _dotMat.SetFloat("_NearFade", 0.3f);
            _dotMat.SetFloat("_LampScale", LampScale);
            _front = System_("Front", lib, _frontMat, MaxPuffs, 0.95f);
            _hang = System_("Hang", lib, _frontMat, Veils, 0.8f);
            _dots = System_("Grains", lib, _dotMat, Motes, 0.05f);
            var go = new GameObject("Hanging dust");
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            _fog = go.AddComponent<LocalVolumetricFog>();
            _fog.parameters = new LocalVolumetricFogArtistParameters(Color.grey, ThickestPath, 0f)
            {
                size = new Vector3(66f, 10f, 66f), positiveFade = new Vector3(0.42f, 0.5f, 0.42f), negativeFade = new Vector3(0.42f, 0.05f, 0.42f), distanceFadeStart = 90f, distanceFadeEnd = 120f,
                blendingMode = LocalVolumetricFogBlendingMode.Additive, falloffMode = LocalVolumetricFogFalloffMode.Linear
            };
        }

        private ParticleSystem System_(string name, LR2FxLibrary lib, Material mat, int most, float widest)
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
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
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
            r.sortingFudge = 1f;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            ps.Play();
            return ps;
        }

        // ------------------------------------------------------------------------------------------------ dust that lies

        private void MakeMarks(LR2FxLibrary lib, Kind kind)
        {
            if (lib.blastScorch == null || kind == Kind.Water && lib.blastScorch == null) return;
            const int s = 256;
            _markTex = new Texture2D(s, s, TextureFormat.RGBA32, true, false) { name = "LR2 fallout dust", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4, hideFlags = HideFlags.DontSave };
            _markTex.SetPixels32(MarkPixels(s, kind == Kind.Water ? new Color(0.13f, 0.12f, 0.11f) : ColourOf(kind), kind == Kind.Water));
            _markTex.Apply(true, true);
            _markMat = new Material(lib.blastScorch) { name = "LR2 fallout dust (runtime)", hideFlags = HideFlags.DontSave };
            if (_markMat.HasProperty("_BaseColorMap")) _markMat.SetTexture("_BaseColorMap", _markTex);
            if (_markMat.HasProperty("_BaseColor")) _markMat.SetColor("_BaseColor", Color.white);
            if (_markMat.HasProperty("_Smoothness")) _markMat.SetFloat("_Smoothness", kind == Kind.Water ? 0.9f : 0.04f);
            for (int i = 0; i < MaxMarks; i++)
            {
                var go = new GameObject("Dust on the ground");
                go.SetActive(false);
                go.transform.SetParent(transform, false);
                var d = go.AddComponent<DecalProjector>();
                d.material = _markMat;
                d.pivot = Vector3.zero;
                d.startAngleFade = 45f;
                d.endAngleFade = 80f;
                d.drawDistance = 200f;
                d.fadeScale = 0.9f;
                d.fadeFactor = 0f;
                _marks[i] = d;
            }
        }

        /// <summary>Dust as it settles: thick in the middle, blown out in tongues, with grit in it; the sheet ends in single specks, no edge.</summary>
        public static Color32[] MarkPixels(int size, Color c, bool wet = false)
        {
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f, r = Mathf.Sqrt(u * u + v * v), a = Mathf.Atan2(v, u);
                    float tongue = 0.62f + 0.34f * Mathf.PerlinNoise(Mathf.Cos(a) * 2.2f + 7f, Mathf.Sin(a) * 2.2f + 3f);
                    float body = Mathf.SmoothStep(1f, 0f, r / tongue);
                    float patch = 0.55f + 0.6f * Mathf.PerlinNoise(u * 5f + 20f, v * 5f + 9f) * Mathf.PerlinNoise(u * 13f + 2f, v * 13f + 31f) * 2f;
                    if (wet) patch = 0.86f + 0.14f * Mathf.Min(1f, patch);
                    float speck = !wet && LR2ShellMesh.Rnd(x, y, 5) < 0.09f * (1f - r) ? 0.85f : 0f;
                    float cover = Mathf.Clamp01(Mathf.Max(body * patch * 0.95f, r < 0.97f ? speck : 0f));
                    float shade = (speck > 0f ? 0.62f : 0.86f) + 0.24f * LR2ShellMesh.Rnd(x / 2, y / 2, 6);
                    px[y * size + x] = new Color(c.r * shade, c.g * shade, c.b * shade, cover);
                }
            return px;
        }

        private void Mark(in Blow b, float since)
        {
            if (_markMat == null || _marksUsed >= MaxMarks) return;
            for (int i = 0; i < _marksUsed; i++) if ((_marks[i].transform.position - b.at).sqrMagnitude < 9f) return;
            var d = _marks[_marksUsed++];
            float size = b.kind == Kind.Water ? Mathf.Lerp(12f, 27f, b.power) : Mathf.Lerp(14f, 27f, b.power);
            _markSize[_marksUsed - 1] = size;
            if (b.kind == Kind.Water) { if (_wetGrows < 0f) _wetGrows = Time.time - since; size *= 0.22f; }
            d.transform.SetPositionAndRotation(b.at + Vector3.up * 0.1f, Quaternion.Euler(90f, R(b.seed, 700, 0f, 360f), 0f));
            d.size = new Vector3(size, size, 1.3f);
            d.fadeFactor = 1f;
            d.gameObject.SetActive(true);
        }

        private void OnDestroy()
        {
            if (_frontMat != null) Destroy(_frontMat);
            if (_dotMat != null) Destroy(_dotMat);
            if (_markMat != null) Destroy(_markMat);
            if (_markTex != null) Destroy(_markTex);
            FreePieces();
            FreeWater();
            LR2DustLights.Off();
            Lit = false;
            if (s_it == this) s_it = null;
        }
    }
}
