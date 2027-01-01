using System.Collections.Generic;
using LR2.Audio;
using LR2.Combat;
using LR2.Core;
using LR2.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// B352 (user 12-22: "Add more dust particles while breaking ... Follow bf6"): the dust and the small debris of walls that break.
    ///
    /// Until now every wall event borrowed the picture of a single bullet hit, with fewer puffs because it was drawn as an exit hole:
    /// a wall section coming down made six puffs of 30 cm, and the cells nibbled off an edge vanished without a trace. Now what
    /// leaves the wall is what makes the dust:
    /// <list type="bullet">
    /// <item><see cref="Broke"/>: material torn out of a wall. A burst out of the far side and a smaller one back at the shooter,
    /// broken bits, and thin flakes of the coat that turn as they sink.</item>
    /// <item><see cref="Seam"/>: along the line where a piece lets go, in the frame it lets go.</item>
    /// <item><see cref="Trail"/> and <see cref="Landed"/>: what a falling piece loses on its way, and the low wide cloud that rolls
    /// out where it lands, the second and larger one of a collapse.</item>
    /// <item><see cref="Shaken"/>: a blast shakes thin dust off the faces around it.</item>
    /// <item><see cref="Muzzle"/>: the gas of a shot blows dust off the ground or a wall close to the muzzle.</item>
    /// </list>
    /// The dust is dense for a moment and gone soon (most of it in one to three seconds), in the colour of the wall and lit like the
    /// other smoke. The bits are real lit stone of the wall's own core. One set of systems for the whole scene, sent by hand:
    /// nothing is created or woken per event. Look only: no physics object, no random number the game uses.
    /// Off with <c>-lr2OldBreaks</c>; scripted runs need the weapon effects v2.
    /// </summary>
    public static class LR2WallDust
    {
        public enum Kind { Concrete, Brick, Render, Wood, Metal }

        public static bool Enabled => LR2WeaponFxSettings.Enabled && !LR2RunFlags.HasFlag("-lr2OldBreaks") && Ready();
        /// <summary>For the picture runs: particles sent since the start, and alive now.</summary>
        public static int PuffsSent { get; private set; }
        public static int BitsSent { get; private set; }
        public static int Alive => (s_dust != null ? s_dust.particleCount : 0) + (s_haze != null ? s_haze.particleCount : 0) + Count(s_bitsRed) + Count(s_bitsGrey) + Count(s_bitsWood) + Count(s_flakes);

        private const float Drag = 9f;
        private static GameObject s_root;
        private static ParticleSystem s_dust, s_haze, s_bitsRed, s_bitsGrey, s_bitsWood, s_flakes;
        private static Material s_dustMat;
        private static uint s_seq = 77u;
        private static float s_windSet = -9f, s_air = 1f;
        private static bool s_failed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            s_root = null;
            s_dust = s_haze = s_bitsRed = s_bitsGrey = s_bitsWood = s_flakes = null;
            s_kindOf.Clear();
            s_failed = false;
            s_windSet = -9f;
            PuffsSent = BitsSent = 0;
            System.Array.Clear(s_spots, 0, s_spots.Length);
            s_muzzleOff = null;
        }

        /// <summary>Makes the systems (called while a map loads, so the first break does not pay for it).</summary>
        public static bool Ready()
        {
            if (s_root != null)
            {
                if (s_air == LR2World.AirDensity) return true;
                Object.Destroy(s_root);     // it lives across scenes: its drag and weight were those of another world's air
                s_root = null;
                s_windSet = -9f;
            }
            if (s_failed) return false;
            var lib = LR2FxLibrary.Instance;
            if (lib == null || lib.smokeLit == null) { s_failed = true; return false; }
            LR2ParticleLightSync.Ensure();
            s_root = new GameObject("[LR2 Wall Dust]");
            s_air = LR2World.AirDensity;
            Object.DontDestroyOnLoad(s_root);
            if (s_dustMat == null)
            {
                s_dustMat = new Material(lib.smokeLit) { name = lib.smokeLit.name + " (wall dust)", hideFlags = HideFlags.DontSave };
                // puffs of one to three metres that stand in walls and on floors: a wide soft edge, and none of them in the eye
                s_dustMat.SetFloat("_SoftFade", 0.45f);
                s_dustMat.SetFloat("_NearFade", 0.9f);
            }
            s_dust = Puffs(lib, "Dust", 620, 3.1f, new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.03f), new GradientAlphaKey(0.72f, 0.2f), new GradientAlphaKey(0.3f, 0.55f), new GradientAlphaKey(0f, 1f) });
            s_haze = Puffs(lib, "Haze", 70, 1.6f, new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.18f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) });
            s_bitsRed = Bits("Bits red", lib.wallCoreRed, 420, false);
            s_bitsGrey = Bits("Bits grey", lib.wallCoreGrey, 420, false);
            s_bitsWood = Bits("Bits wood", lib.wallSplinter, 260, true);
            s_flakes = Flakes(lib.wallCoat != null ? lib.wallCoat : lib.wallCoreGrey);
            LR2LingerSmoke.Ready();
            return true;
        }

        // ------------------------------------------------------------------------------------------------ events

        /// <summary>Takes away everything in the air and on the floor (a replay jump, a new scene).</summary>
        public static void Clear()
        {
            foreach (var ps in new[] { s_dust, s_haze, s_bitsRed, s_bitsGrey, s_bitsWood, s_flakes })
                if (ps != null) ps.Clear();
            LR2LingerSmoke.Clear();
            LR2DustSim.Clear();
        }

        /// <summary>One gone cell's place on the wall's middle plane; the caller fills this before an event.</summary>
        public static readonly System.Collections.Generic.List<Vector3> Places = new System.Collections.Generic.List<Vector3>(256);

        /// <summary>
        /// Material torn out of a wall at <see cref="Places"/> (<paramref name="area"/> m2 of wall face). <paramref name="through"/>:
        /// unit vector through the wall, the way it goes.
        /// </summary>
        public static void Broke(Kind kind, Vector3 through, float thick, float area, float power)
        {
            if (Places.Count == 0 || area <= 0f || !Enabled) return;
            LR2DustSim.Broke(kind, through, area, power, Places);
            float near = Nearness(Places[0]);
            if (near <= 0f) return;
            Color dust = DustOf(kind, Places[0]);
            float size = Mathf.Clamp(Mathf.Sqrt(area), 0.1f, 1.2f);
            int puffs = Mathf.CeilToInt(Mathf.Clamp(2f + area * 38f, 3f, 26f) * Mathf.Lerp(0.5f, 1f, near));
            for (int i = 0; i < puffs; i++)
            {
                bool back = i % 4 == 3;                    // one in four comes back at the shooter
                Vector3 d = back ? -through : through;
                Vector3 v = (d + Ball() * 0.65f).normalized * (R(1.6f, 6.5f) * power * (back ? 0.6f : 1f));
                Puff(s_dust, Place() + d * (thick * 0.5f + 0.03f), v, R(0.9f, 2.6f), R(0.16f, 0.34f) * (0.7f + size), dust, R(0.55f, 0.95f));
            }
            if (area > 0.25f)
                for (int i = 0; i < 2; i++)
                    Puff(s_haze, Place() + through * (thick + 0.3f), through * R(0.5f, 1.2f) + Vector3.up * 0.15f, R(3.5f, 5.5f), R(1f, 1.6f) * (0.7f + size), dust, 0.13f);
            int bits = Mathf.CeilToInt(Mathf.Clamp(5f + area * 190f, 6f, 90f) * Mathf.Lerp(0.3f, 1f, near) * (thick < 0.06f ? 0.6f : 1f));
            for (int i = 0; i < bits; i++)
            {
                Vector3 d = i % 5 == 4 ? -through : through;
                Vector3 v = (d + Ball() * 0.75f + Vector3.up * 0.15f).normalized * (R(1f, 6f) * power);
                Bit(kind, Place() + d * (thick * R(0.1f, 0.5f)), v, Skewed(0.012f, 0.075f));
            }
            if (kind == Kind.Render || kind == Kind.Concrete) Flake(Mathf.CeilToInt(Mathf.Clamp(2f + area * 45f, 2f, 24f) * near), through, thick);
        }

        /// <summary>Dust out of the line along which a piece lets go: <see cref="Places"/> on that line.</summary>
        public static void Seam(Kind kind, Vector3 side, float thick, float area)
        {
            if (Places.Count == 0 || !Enabled) return;
            LR2DustSim.Seam(kind, side, area, Places);
            float near = Nearness(Places[0]);
            if (near <= 0f) return;
            Color dust = DustOf(kind, Places[0]);
            int puffs = Mathf.CeilToInt(Mathf.Clamp(8f + area * 9f, 10f, 46f) * Mathf.Lerp(0.5f, 1f, near));
            for (int i = 0; i < puffs; i++)
            {
                Vector3 d = (i & 1) == 0 ? side : -side;
                Vector3 v = (d + Ball() * 0.5f).normalized * R(1.2f, 4.5f) + Vector3.down * R(0f, 0.8f);
                Puff(s_dust, Place() + d * (thick * 0.5f + 0.04f), v, R(1.1f, 2.7f), R(0.3f, 0.6f), dust, R(0.6f, 1f));
            }
            int bits = Mathf.CeilToInt(Mathf.Clamp(20f + area * 26f, 24f, 130f) * Mathf.Lerp(0.3f, 1f, near));
            for (int i = 0; i < bits; i++)
            {
                Vector3 d = (i & 1) == 0 ? side : -side;
                Bit(kind, Place() + d * (thick * R(0f, 0.5f)), (d * R(0.2f, 1f) + Ball() * 0.6f) * R(0.6f, 2.6f), Skewed(0.015f, 0.09f));
            }
            if (kind == Kind.Render || kind == Kind.Concrete) Flake(Mathf.CeilToInt(Mathf.Clamp(8f + area * 6f, 8f, 40f) * near), side, thick);
            for (int i = 0; i < 3; i++)
                Puff(s_haze, Place() + side * R(-0.6f, 0.9f), Ball() * 0.3f + Vector3.up * 0.1f, R(4f, 6.5f), R(1.6f, 2.6f), dust, 0.14f);
        }

        /// <summary>A piece on its way down loses dust and grit.</summary>
        public static void Trail(Kind kind, Bounds b, Vector3 velocity)
        {
            if (!Enabled) return;
            float near = Nearness(b.center);
            if (near < 0.15f) return;
            Puff(s_dust, In(b), velocity * 0.35f + Ball() * 0.4f, R(0.8f, 1.7f), R(0.2f, 0.45f), DustOf(kind, b.center), R(0.3f, 0.55f));
            for (int i = 0; i < 2; i++) Bit(kind, In(b), velocity * 0.7f + Ball() * 0.8f, Skewed(0.012f, 0.05f));
        }

        /// <summary>Something of <paramref name="area"/> m2 hit the ground: dust rolls out low and wide, bits jump.</summary>
        public static void Landed(Kind kind, Bounds b, float area, float speed)
        {
            if (!Enabled) return;
            LR2DustSim.Landed(kind, b, area, speed);
            float near = Nearness(b.center);
            if (near <= 0f) return;
            Color dust = DustOf(kind, b.center);
            float hard = Mathf.Clamp(speed / 5f, 0.35f, 1.4f);
            if (area > 0.25f) LR2GroundHaze.Blast(b.center, 1.2f + Mathf.Min(area, 2f), 0.35f * hard);
            Vector3 foot = new Vector3(b.center.x, b.min.y + 0.06f, b.center.z);
            float reach = Mathf.Max(0.1f, Mathf.Min(b.extents.x + b.extents.z, 1.6f) * 0.5f);
            int puffs = Mathf.CeilToInt(Mathf.Clamp(2f + area * 13f, 2f, 12f) * Mathf.Lerp(0.4f, 1f, near));
            for (int i = 0; i < puffs; i++)
            {
                float a = Next() * Mathf.PI * 2f;
                Vector3 o = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Puff(s_dust, foot + o * (reach * R(0.2f, 1f)), (o * R(1.4f, 4.6f) + Vector3.up * R(0.15f, 1.3f)) * hard, R(1.2f, 3f), R(0.28f, 0.6f) * (0.7f + Mathf.Min(1f, area)), dust, R(0.5f, 0.9f));
            }
            LR2LingerSmoke.Rubble(foot, area, dust);
            if (area > 0.2f) Puff(s_haze, foot + Vector3.up * 0.5f, Ball() * 0.3f, R(3.5f, 6f), R(1.6f, 2.4f), dust, 0.12f);
            int bits = Mathf.CeilToInt(Mathf.Clamp(3f + area * 34f, 3f, 28f) * Mathf.Lerp(0.3f, 1f, near));
            for (int i = 0; i < bits; i++)
            {
                float a = Next() * Mathf.PI * 2f;
                Bit(kind, foot + new Vector3(Mathf.Cos(a), 0.5f, Mathf.Sin(a)) * (reach * R(0.1f, 0.9f)), new Vector3(Mathf.Cos(a) * R(0.4f, 2.4f), R(0.5f, 2.6f), Mathf.Sin(a) * R(0.4f, 2.4f)) * hard, Skewed(0.012f, 0.07f));
            }
        }

        /// <summary>A blast at <paramref name="at"/> shakes dust off the hard faces it reaches: thin, off the wall and sinking.</summary>
        public static void Shaken(Vector3 at, float power)
        {
            if (!Enabled || Nearness(at) < 0.1f) return;
            const float Far = 7f;
            for (int i = 0; i < 18; i++)
            {
                // even over the ball above the ground (a spiral), so a room is veiled on all sides
                float y = 1f - (i + 0.5f) / 18f * 1.15f, r = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y)), a = i * 2.39996f;
                var d = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
                if (!Physics.Raycast(at + Vector3.up * 0.15f, d, out var hit, Far, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                if (hit.normal.y > 0.5f) continue;                                                   // walls and ceilings
                var s = LR2.Combat.SurfaceDetector.Detect(hit.collider);
                if (s != LR2.Combat.SurfaceType.Concrete && s != LR2.Combat.SurfaceType.Default) continue;
                float k = Mathf.Clamp01(1f - hit.distance / Far) * power;
                Color dust = DustOf(Kind.Concrete, hit.point + hit.normal * 0.2f);
                for (int n = 0; n < 3; n++)
                {
                    Vector3 side = Vector3.Cross(hit.normal, Vector3.up) * R(-0.7f, 0.7f) + Vector3.up * R(-0.6f, 0.6f);
                    Puff(s_dust, hit.point + side + hit.normal * 0.08f, hit.normal * R(0.5f, 1.6f) + Vector3.down * R(0.3f, 0.9f), R(1.2f, 2.4f), R(0.4f, 0.8f), dust, R(0.12f, 0.3f) * (0.4f + k));
                }
                for (int n = 0; n < 4; n++) Bit(Kind.Concrete, hit.point + hit.normal * 0.05f + Ball() * 0.4f, hit.normal * R(0.3f, 1.4f), Skewed(0.008f, 0.03f));
            }
        }

        // loose dust left under the muzzles: the first rounds take most of it, it settles again in a few seconds
        private struct Spot { public Vector3 at; public float left, seen; }
        private static readonly Spot[] s_spots = new Spot[12];
        private static int s_nextSpot;
        private static bool? s_muzzleOff;

        /// <summary>
        /// B290 (plan, 1.3): a shot fired close over the ground or along a wall blows dust off it. It runs out to the sides and stays
        /// low, so it does not stand in the line of sight, and the same place gives less with every round.
        /// Off with <c>-lr2NoMuzzleDust</c>.
        /// </summary>
        public static void Muzzle(Vector3 muzzle, Vector3 ahead, bool suppressed)
        {
            s_muzzleOff ??= LR2RunFlags.HasFlag("-lr2NoMuzzleDust");
            if (s_muzzleOff.Value || !Enabled) return;
            float near = Nearness(muzzle);
            if (near < 0.75f) return;                                    // nobody sees it from 40 m
            Vector3 right = Vector3.Cross(Vector3.up, ahead);
            if (right.sqrMagnitude < 1e-4f) return;
            right.Normalize();
            Gust(muzzle, ahead, Vector3.down, 0.7f, suppressed);
            Gust(muzzle, ahead, Next() < 0.5f ? right : -right, 0.4f, suppressed);
        }

        private static void Gust(Vector3 muzzle, Vector3 ahead, Vector3 to, float reach, bool suppressed)
        {
            // the gas goes ahead of the muzzle before it spreads
            if (!Physics.Raycast(muzzle, (to + ahead * 0.35f).normalized, out var hit, reach, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) return;
            var surface = SurfaceDetector.Detect(hit.collider);
            if (surface != SurfaceType.Concrete && surface != SurfaceType.Default && surface != SurfaceType.Dirt) return;
            var weather = WeatherSystem.Instance;
            if (weather != null && weather.Wetness > 0.25f && !LR2Audio.IsIndoors(hit.point + hit.normal * 0.3f)) return;     // wet dust stays down

            int spot = -1;
            for (int i = 0; i < s_spots.Length; i++)
                if (s_spots[i].seen > 0f && (s_spots[i].at - hit.point).sqrMagnitude < 0.5f * 0.5f) { spot = i; break; }
            if (spot < 0)
            {
                spot = s_nextSpot++ % s_spots.Length;
                s_spots[spot] = new Spot { at = hit.point, left = 1f };
            }
            else s_spots[spot].left = Mathf.Min(1f, s_spots[spot].left + (Time.time - s_spots[spot].seen) * 0.22f);
            s_spots[spot].seen = Mathf.Max(0.001f, Time.time);
            float loose = s_spots[spot].left, power = (1f - 0.7f * hit.distance / reach) * (suppressed ? 0.55f : 1f);
            s_spots[spot].left = loose * 0.80f;
            if (loose * power < 0.08f) return;

            Vector3 n = hit.normal, along = Vector3.ProjectOnPlane(ahead, n).normalized, aside = Vector3.Cross(n, along);
            Color dust = surface == SurfaceType.Dirt ? new Color(0.55f, 0.47f, 0.37f, 0.8f) : HitDust(hit.transform, surface, hit.point + n * 0.2f, new Color(0.6f, 0.57f, 0.53f, 0.8f));
            int puffs = loose > 0.6f ? 4 : 2;
            for (int i = 0; i < puffs; i++)
            {
                float side = (i & 1) == 0 ? 1f : -1f;
                Vector3 way = aside * (side * R(0.7f, 1.2f)) + along * R(0.1f, 0.8f) + n * R(0.02f, 0.16f);
                Puff(s_dust, hit.point + n * 0.03f + aside * (side * R(0.04f, 0.16f)) + along * R(0f, 0.25f), way * (R(1.6f, 3.6f) * power),
                     R(0.5f, 1.3f), R(0.07f, 0.13f) * (0.8f + 0.4f * power), dust, R(0.22f, 0.42f) * loose * power);
            }
            if (Next() < 0.5f * loose)
                Bit(Kind.Concrete, hit.point + n * 0.02f + along * R(0f, 0.2f), (aside * R(-1f, 1f) + along * R(0.2f, 1f)) * R(0.5f, 1.6f) + n * R(0.5f, 1.4f), R(0.004f, 0.011f));
        }

        // ------------------------------------------------------------------------------------------------ one particle

        /// <summary>1 near the viewer, 0 where nothing is worth sending.</summary>
        private static float Nearness(Vector3 at)
        {
            if (!LR2ParticleLightSync.HasView) return 1f;
            return 1f - Mathf.Clamp01((Vector3.Distance(at, LR2ParticleLightSync.ViewNear(at)) - 22f) / 75f);
        }

        /// <summary>The colour of the dust: the wall's own, paler, as ground stone is; darker under a roof, where the sky that lights
        /// the particles does not reach.</summary>
        private static Color DustOf(Kind kind, Vector3 at)
        {
            Color c;
            switch (kind)
            {
                case Kind.Brick: c = new Color(0.66f, 0.55f, 0.48f, 0.85f); break;
                case Kind.Render: c = new Color(0.73f, 0.69f, 0.64f, 0.85f); break;
                case Kind.Wood: c = new Color(0.62f, 0.52f, 0.40f, 0.45f); break;
                case Kind.Metal: c = new Color(0.50f, 0.42f, 0.36f, 0.30f); break;
                default: c = new Color(0.68f, 0.65f, 0.60f, 0.85f); break;
            }
            if (LR2Audio.IsIndoors(at)) { c.r *= 0.62f; c.g *= 0.62f; c.b *= 0.62f; }
            return c;
        }

        private static readonly Dictionary<Transform, int> s_kindOf = new Dictionary<Transform, int>();

        /// <summary>The dust a round throws off this object: a brick wall gives the dust of brick. <paramref name="other"/> when it is
        /// not stone.</summary>
        internal static Color HitDust(Transform struck, SurfaceType surface, Vector3 at, Color other)
        {
            if (surface != SurfaceType.Concrete && surface != SurfaceType.Default) return other;
            int kind = -1;
            if (struck != null && !s_kindOf.TryGetValue(struck, out kind))
            {
                if (s_kindOf.Count > 600) s_kindOf.Clear();
                kind = (int)CellWall.DustKindOf(struck, surface);
                s_kindOf[struck] = kind;
            }
            Color c = kind >= 0 ? DustOf((Kind)kind, at) : other;
            // many rounds a second into one place: the puffs lie over each other, so each is darker than the dust of a break
            c.r *= 0.74f; c.g *= 0.74f; c.b *= 0.74f;
            c.a = other.a;
            return c;
        }

        private static Vector3 Place() => Places[Mathf.Min(Places.Count - 1, (int)(Next() * Places.Count))] + Ball() * 0.03f;
        private static Vector3 In(Bounds b) => new Vector3(R(b.min.x, b.max.x), R(b.min.y, b.max.y), R(b.min.z, b.max.z));

        private static void Puff(ParticleSystem ps, Vector3 at, Vector3 velocity, float life, float size, Color c, float alpha)
        {
            if (ps == null) return;
            alpha *= LR2DustSim.Edge(at, ps == s_haze ? 0f : 0.35f);      // where the simulation has the dust only the fine edge is left
            if (alpha < 0.004f) return;
            float wind = WeatherSystem.Wind;
            if (Mathf.Abs(wind - s_windSet) > 0.05f)
            {
                s_windSet = wind;
                Blow(s_dust, wind * 1.6f);
                Blow(s_haze, wind * 1.9f);
            }
            float shade = R(0.86f, 1.06f);
            var ep = new ParticleSystem.EmitParams
            {
                position = at, velocity = velocity, startLifetime = life, startSize = size, rotation = 0f,
                startColor = new Color(c.r * shade, c.g * shade, c.b * shade, Mathf.Clamp01(c.a * alpha)),
                randomSeed = s_seq * 2654435761u, applyShapeToPosition = false,
            };
            ps.Emit(ep, 1);
            PuffsSent++;
        }

        private static void Bit(Kind kind, Vector3 at, Vector3 velocity, float size)
        {
            bool wood = kind == Kind.Wood;
            var ps = wood ? s_bitsWood : kind == Kind.Brick || kind == Kind.Render ? s_bitsRed : s_bitsGrey;
            // brick walls hold as much mortar as brick, a coat is pale too
            if (ps == s_bitsRed && Next() < (kind == Kind.Render ? 0.45f : 0.25f)) ps = s_bitsGrey;
            if (ps == null) return;
            var ep = new ParticleSystem.EmitParams
            {
                position = at, velocity = velocity, startLifetime = R(2.4f, 5.5f),
                startSize3D = wood ? new Vector3(size * R(0.25f, 0.5f), size * R(2.2f, 5f), size * R(0.2f, 0.4f)) : new Vector3(size * R(0.8f, 1.4f), size * R(0.5f, 0.9f), size * R(0.7f, 1.3f)),
                rotation3D = new Vector3(R(0f, 360f), R(0f, 360f), R(0f, 360f)),
                angularVelocity3D = new Vector3(R(-500f, 500f), R(-500f, 500f), R(-500f, 500f)),
                randomSeed = s_seq * 2654435761u, applyShapeToPosition = false,
            };
            ps.Emit(ep, 1);
            BitsSent++;
        }

        /// <summary>Bits knocked off the face of a wall (B423: a blast at its foot), thrown out and up in an arc.</summary>
        public static void Splinters(Kind kind, Vector3 at, Vector3 outward, int n)
        {
            if (kind == Kind.Metal) return;
            for (int i = 0; i < n; i++)
            {
                float big = Next();
                Bit(kind, at + outward * 0.06f + new Vector3(R(-0.35f, 0.35f), R(-0.2f, 0.5f), R(-0.35f, 0.35f)) * 0.6f,
                    outward * R(1.5f, 6.5f) + new Vector3(R(-3f, 3f), R(1.5f, 7f), R(-3f, 3f)), 0.025f + 0.075f * big * big);
            }
        }

        private static void Flake(int n, Vector3 through, float thick)
        {
            if (s_flakes == null) return;
            for (int i = 0; i < n; i++)
            {
                Vector3 d = (i & 1) == 0 ? through : -through;
                float s = R(0.015f, 0.055f);
                var ep = new ParticleSystem.EmitParams
                {
                    position = Place() + d * (thick * 0.5f + 0.02f), velocity = (d * R(0.5f, 1.6f) + Ball() * 0.7f + Vector3.up * 0.2f) * R(0.8f, 2.2f),
                    startLifetime = R(2.5f, 5f), startSize3D = new Vector3(s, s * 0.12f, s * R(0.6f, 1.2f)),
                    rotation3D = new Vector3(R(0f, 360f), R(0f, 360f), R(0f, 360f)),
                    angularVelocity3D = new Vector3(R(-420f, 420f), R(-420f, 420f), R(-420f, 420f)),
                    randomSeed = s_seq * 2654435761u, applyShapeToPosition = false,
                };
                s_flakes.Emit(ep, 1);
                BitsSent++;
            }
        }

        // ------------------------------------------------------------------------------------------------ the systems

        private static ParticleSystem New(string name, int most)
        {
            var go = new GameObject(name);
            go.transform.SetParent(s_root.transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);   // AddComponent starts it; the settings need it stopped
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;
            main.startRotation = 0f;
            main.maxParticles = most;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            return ps;
        }

        private static ParticleSystem Puffs(LR2FxLibrary lib, string name, int most, float grow, GradientAlphaKey[] alpha)
        {
            var ps = New(name, most);
            float air = LR2World.AirDensity;
            var pm = ps.main;
            pm.gravityModifier = LR2World.DustGravityModifier(0f);
            float effDrag = Drag * air;
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            // a hard start that dies down at once; the wind takes the puff over as it slows (the modifier acts on both, so the
            // wind's curve undoes it)
            var slow = new Keyframe[8];
            var wind = new Keyframe[8];
            for (int i = 0; i < 8; i++)
            {
                float u = Mathf.Pow(i / 7f, 2f), d = 1f + effDrag * u;
                slow[i] = new Keyframe(u, 1f / d, -effDrag / (d * d), -effDrag / (d * d));
                wind[i] = new Keyframe(u, Mathf.Clamp01(u * 3f) * d / (1f + effDrag));
            }
            vel.x = new ParticleSystem.MinMaxCurve(0f, new AnimationCurve(wind));
            vel.y = new ParticleSystem.MinMaxCurve(0f, new AnimationCurve(wind));
            vel.z = new ParticleSystem.MinMaxCurve(0f, new AnimationCurve(wind));
            vel.speedModifier = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(slow));
            var noise = ps.noise;
            noise.enabled = true;
            noise.damping = true;
            noise.quality = ParticleSystemNoiseQuality.Medium;
            noise.strength = new ParticleSystem.MinMaxCurve(0.6f, new AnimationCurve(new Keyframe(0f, 0.1f), new Keyframe(0.3f, 0.7f), new Keyframe(1f, 1f)));
            noise.frequency = 0.7f;
            noise.scrollSpeed = 0.4f;
            noise.octaveCount = 2;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f, 0f, 14f), new Keyframe(0.1f, 1f + grow * 0.45f, 5f, 3f), new Keyframe(1f, 1f + grow, 0.8f, 0f)));
            var color = ps.colorOverLifetime;
            color.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, alpha);
            color.color = g;
            var sheet = ps.textureSheetAnimation;
            sheet.enabled = true;
            sheet.mode = ParticleSystemAnimationMode.Grid;
            sheet.numTilesX = Mathf.Max(1, lib.smokeLitTiles.x);
            sheet.numTilesY = Mathf.Max(1, lib.smokeLitTiles.y);
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            // one picture of the sheet per puff (startFrame picks only the first in the Unity 7 beta, see LR2Blast)
            sheet.startFrame = new ParticleSystem.MinMaxCurve(0f);
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0.999f);
            sheet.cycleCount = 1;
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = s_dustMat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sortMode = ParticleSystemSortMode.Distance;
            r.maxParticleSize = 0.9f;
            r.sortingFudge = 1f;                 // behind the smoke of the guns and the sparks of the hits
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        private static void Blow(ParticleSystem ps, float speed)
        {
            if (ps == null) return;
            var vel = ps.velocityOverLifetime;
            var x = vel.x;
            // the curve ends at 1 times the modifier's inverse: at the end of its life a puff goes with the wind
            x.curveMultiplier = speed * (1f + Drag);
            vel.x = x;
        }

        private static ParticleSystem Bits(string name, Material mat, int most, bool wood)
        {
            if (mat == null) return null;
            var ps = New(name, most);
            Stone(ps, mat, 1f, 0.32f);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            if (wood) r.mesh = Box();
            else r.SetMeshes(new[] { CellWall.RubbleMesh(0), CellWall.RubbleMesh(1), CellWall.RubbleMesh(2), CellWall.RubbleMesh(3) });
            ps.Play();
            return ps;
        }

        private static ParticleSystem Flakes(Material mat)
        {
            if (mat == null) return null;
            var ps = New("Flakes", 170);
            Stone(ps, mat, 0.28f, 0.05f);
            var lv = ps.limitVelocityOverLifetime;
            lv.enabled = true;
            lv.limit = 1.1f;
            lv.dampen = 0.12f;
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.5f;
            noise.frequency = 1.3f;
            noise.quality = ParticleSystemNoiseQuality.Low;
            ps.GetComponent<ParticleSystemRenderer>().mesh = Box();
            ps.Play();
            return ps;
        }

        /// <summary>Small solid pieces: they fall, bounce once or twice and lie until they shrink away.</summary>
        private static void Stone(ParticleSystem ps, Material mat, float gravity, float bounce)
        {
            var main = ps.main;
            main.startSize3D = true;
            main.startRotation3D = true;
            main.gravityModifier = gravity;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f, 0f, 0f), new Keyframe(0.88f, 1f, 0f, 0f), new Keyframe(1f, 0f, 0f, 0f)));
            var col = ps.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.World;
            col.mode = ParticleSystemCollisionMode.Collision3D;
            // a ray for each piece: the cheaper grid lets small fast ones through the floor (B350, B351)
            col.quality = ParticleSystemCollisionQuality.High;
            col.collidesWith = LR2Layers.EnvironmentMask;
            col.bounce = bounce;
            col.dampen = 0.45f;
            col.lifetimeLoss = 0f;
            col.radiusScale = 0.45f;
            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.separateAxes = true;
            // the spin comes with each piece and dies down
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.alignment = ParticleSystemRenderSpace.World;
            r.enableGPUInstancing = false;       // HDRP/Lit has no instancing path for particles
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = true;
        }

        private static Mesh s_box;
        private static Mesh Box()
        {
            if (s_box != null) return s_box;
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            tmp.SetActive(false); // it lives to the end of the frame: never drawn (no material of its own) and nothing hits it
            s_box = tmp.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(tmp);
            return s_box;
        }

        private static int Count(ParticleSystem ps) => ps != null ? ps.particleCount : 0;

        // numbers of its own, so the game's random numbers do not move
        private static float Next()
        {
            uint h = s_seq++ * 0x9e3779b9u;
            h ^= h >> 15; h *= 0x2c1b3c6du; h ^= h >> 12; h *= 0x297a2d39u; h ^= h >> 15;
            return (h >> 8) * (1f / 16777216f);
        }

        private static float R(float a, float b) => a + (b - a) * Next();
        /// <summary>Many small, few large.</summary>
        private static float Skewed(float a, float b) { float x = Next(); return a + (b - a) * x * x * x; }

        private static Vector3 Ball()
        {
            float z = Next() * 2f - 1f, a = Next() * Mathf.PI * 2f, r = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z)) * Mathf.Pow(Next(), 0.3333f);
            return new Vector3(r * Mathf.Cos(a), z, r * Mathf.Sin(a));
        }
    }
}
