using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// B420 (the owner 12-28: "the graphics and explosion are still unrealistic and not as wartorn gritty as i want it to be"): the blasts
    /// as footage of high explosive in a town shows them. Grenade: a blinding torn flash whose light falls on everything round it, a short
    /// dirty ball of fire torn by black smoke, a fan of grey-brown earth and dust, a low ring of dust racing along the ground, a dark column
    /// leaning with the wind, lumps of concrete and earth that fly with their own dust trails and bounce, sparks that skip on the floor,
    /// paper, ash and grit coming down for some seconds, and dust shaken off the walls near by. Drum or gas cylinder: a yellow-white
    /// heart, rolling flame with dark folds, black oily smoke that climbs, burning liquid on the floor and burning drops on arcs.
    /// Looks only: no collider, no sound, no damage. <c>-lr2NoGritBlast</c> gives the look before this.
    /// </summary>
    public static partial class LR2Blast
    {
        public static bool Grit => s_grit ??= !LR2RunFlags.HasFlag("-lr2NoGritBlast") && !LR2RunFlags.HasFlag("-lr2OldFx") && !LR2RunFlags.HasFlag("-lr2OldBurst");
        private static bool? s_grit;

        private static Show s_show;
        private static Material s_sparkMat;
        private static Material s_smokeMat, s_flameMat, s_blazeMat, s_lickMat, s_starMat, s_chipMat, s_scrapMat;
        private static Mesh s_scrapMesh, s_shellMesh, s_lidMesh;
        private static Mesh[] s_chipMeshes;
        private static Texture2D s_stoneTex;
        private static Material s_plateMat;

        private static void ResetGrit()
        {
            s_grit = null; s_show = null; s_sparkMat = null;
            s_smokeMat = s_flameMat = s_blazeMat = s_lickMat = s_starMat = s_chipMat = s_scrapMat = null;
            s_scrapMesh = s_shellMesh = s_lidMesh = null; s_chipMeshes = null; s_stoneTex = null; s_plateMat = null;
            s_nearEase = null; NearDone();
        }

        private static Show TheShow()
        {
            if (s_show != null) return s_show;
            s_show = s_root.AddComponent<Show>();
            s_show.Build(LR2FxLibrary.Instance);
            return s_show;
        }

        // ------------------------------------------------------------------------------------------------ grenade

        /// <summary>The light of the next grenade blast, as a share of a hand grenade's: a launched 40 mm shell holds far less charge.</summary>
        public static float ChargeLight { get; set; } = 1f;

        private static void GritFrag(Vector3 pos)
        {
            var show = TheShow();
            show.Ready();
            float floor = Floor(pos);
            Vector3 foot = new Vector3(pos.x, floor, pos.z), mid = foot + Vector3.up * 0.45f;
            float wind = 1.4f + LR2.World.WeatherSystem.Wind * 3f;

            // the light first: it is what sells the blast
            Vector3 lamp = foot + Vector3.up * 1.5f;
            ExplosionFlash.SpawnBlast(lamp, 9000000f * ChargeLight * Roofed(foot), 70f, 0.22f * Mathf.Lerp(0.6f, 1f, ChargeLight), true, ChargeLight);
            ExplosionFlash.Claim(pos + Vector3.up * 2.4f);      // where LR2Grenade asks for its own
            ExplosionFlash.Claim(pos);
            bool sim = SimReady;
            show.Warm(mid + Vector3.up * 0.6f, sim ? 90000f : 160000f, 22f, sim ? 0.16f : 0.45f);
            Near(Closeness(mid), foot);
            // embers in the heart of it: the cloud close by glows from inside and is no black wall
            if (s_near > 0f) show.Warm(mid + Vector3.up * 0.3f, 45000f * s_near, 12f, 1.1f);

            // two frames of torn, blinding light
            for (int i = 0; i < 3; i++) Send(show.Stars, mid + Vector3.up * 0.3f, Vector3.zero, R(0.035f, 0.055f), R(3.6f, 5f), Color.white, R(0f, 6.28f));
            for (int i = 0; i < 9; i++) Send(show.Stars, mid + Dir(0f, 1.4f) * R(0.3f, 1.3f), Dir(0f, 1.4f) * R(4f, 14f), R(0.03f, 0.075f), R(0.9f, 2.4f), Color.white, R(0f, 6.28f));

            // high explosive does not burn: a flash and a few small licks inside the first frames, then dirt (no flames without air)
            bool hasAirFire = LR2World.SupportsFireAt(pos);
            if (sim && hasAirFire) SimFrag(foot);
            for (int i = 0; hasAirFire && i < (sim ? 4 : 18); i++)
            {
                Vector3 d = Dir(0.05f, 1.4f);
                float big = sim ? R(0.3f, 0.7f) : R(0.6f, 1.45f);
                Send(show.Flames, Above(mid + d * R(0.1f, 0.6f), floor, big), d * R(5f, 18f), sim ? R(0.035f, 0.06f) : R(0.08f, 0.24f), big, new Color(0.75f, R(0.42f, 0.6f), 0.34f, R(0.8f, 1f)), R(0f, 6.28f));
            }
            // black smoke that tears it from the start
            for (int i = 0; i < 18; i++)
            {
                Vector3 d = Dir(0f, 1.6f);
                Send(show.Folds, mid + d * R(0.3f, 1.4f), d * R(4f, 36f), R(0.35f, 0.9f), R(0.35f, 1.05f), Grey(0.06f + 0.06f * s_lift, 0.14f + 0.1f * s_lift, 0.18f + 0.1f * s_near, R(0.55f, 0.8f)));
            }
            // the dark heart that stays
            for (int i = 0; i < 10; i++)
            {
                Vector3 d = Dir(0.2f, 2.2f);
                Send(show.Smoke, mid + d * R(0.3f, 1.6f), d * R(6f, 44f), R(1.4f, 2.8f), R(0.45f, 1.15f), Grey(0.14f + 0.1f * s_lift, 0.26f + 0.12f * s_lift, 0.18f + 0.06f * s_near, R(0.55f, 0.8f)));
            }
            // the fan of earth and dust: strings of puffs along one line each, so the cloud is all spikes
            for (int i = 0; i < (sim ? 11 : 16); i++)
            {
                Vector3 d = Dir(0.35f, 2.6f);
                float fast = R(14f, 58f);
                bool earth = i % 2 == 0;
                int puffs = 3 + (int)(Next() * 6f);
                for (int j = 0; j < puffs; j++)
                {
                    float k = 1f - j * 0.11f;
                    Send(show.Smoke, mid + d * 0.2f, d * (fast * k) + new Vector3(R(-1f, 1f), R(-0.5f, 1f), R(-1f, 1f)), R(1.2f, 2.6f), R(0.45f, 0.8f) * (1f + j * 0.2f),
                        earth ? Grey(0.12f, 0.2f, 0.28f, R(0.8f, 0.95f)) : Grey(0.28f, 0.4f, 0.14f, R(0.55f, 0.8f)));
                }
            }
            // the ring that races along the ground, two waves of it
            for (int i = 0; i < 120; i++)
            {
                float a = (i + Next()) / 120f * Mathf.PI * 2f * 2f;
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float far = i < 60 ? R(60f, 90f) : R(28f, 55f);
                Send(show.Ring, foot + d * R(0.3f, 0.8f) + Vector3.up * R(0.18f, 0.4f), d * far + Vector3.up * R(0f, 0.8f), R(0.9f, 2.1f), R(0.3f, 0.6f),
                    Grey(0.34f, 0.5f, 0.18f, R(0.5f, 0.8f)));
            }
            // hot metal flies in bunches, some ways thick and some not at all, every piece at its own pace
            for (int i = 0; i < 9; i++)
            {
                Vector3 way = Dir(0.02f, 1.8f);
                int count = 1 + (int)(Next() * Next() * 9f);
                float fast = R(18f, 70f);
                for (int j = 0; j < count; j++)
                {
                    Vector3 d = (way + new Vector3(R(-0.16f, 0.16f), R(-0.1f, 0.14f), R(-0.16f, 0.16f))).normalized;
                    Send(s_sparks, mid + d * R(0.2f, 0.9f), d * (fast * R(0.45f, 1.3f)), R(0.035f, 0.17f), R(0.018f, 0.07f), new Color(1f, R(0.55f, 0.9f), R(0.25f, 0.6f), 1f));
                }
            }
            // and splinters that skip on the floor
            for (int i = 0; i < (sim ? 34 : 70); i++)
            {
                Vector3 d = Dir(0.05f, 1.3f);
                Send(show.Sparks, mid + d * 0.2f, d * R(7f, 24f), R(0.35f, 1.5f), R(0.03f, 0.06f), Color.white);
            }
            // grit
            for (int i = 0; i < 70; i++)
            {
                Vector3 d = Dir(0.5f, 2.2f);
                Send(s_clods, foot + d * 0.3f + Vector3.up * 0.1f, d * R(6f, 17f), R(0.8f, 1.8f), R(0.025f, 0.07f), Grey(0.06f, 0.14f, 0.14f, 1f));
            }
            // lumps with dust trails
            for (int i = 0; i < 22; i++)
            {
                float a = (i + Next()) / 22f * Mathf.PI * 2f, up = R(0.35f, 1.5f);
                Vector3 d = new Vector3(Mathf.Cos(a), up, Mathf.Sin(a)).normalized;
                show.Lump(mid, d * R(7f, 13f), R(0.07f, 0.17f) * (i % 7 == 0 ? 1.7f : 1f), i % 2 == 0);
            }
            // thin dust that stays over the place for some seconds, low and drifting
            for (int i = 0; i < 14; i++)
            {
                Vector3 d = Dir(0f, 0.5f);
                Send(show.Black, foot + d * R(0.4f, 2.8f) + Vector3.up * R(0.15f, 0.9f), new Vector3(wind * R(0.08f, 0.28f) + d.x * 0.25f, R(0.02f, 0.22f), d.z * 0.25f),
                    R(4.5f, 8f), R(0.6f, 1.3f), Grey(0.26f, 0.4f, 0.16f, R(0.2f, 0.42f)), R(0f, 6.28f));
            }
            // the column that leans with the wind, fed for half a second, and what comes down again
            show.Column(mid, 0.6f, Mathf.RoundToInt(NearEase ? 46f - 14f * s_thin : 42f), wind, false, 1f);
            show.Litter(foot, 90, 5.5f);
            show.WallDust(mid, 9f, NearEase);
            NearDone();
        }

        // ------------------------------------------------------------------------------------------------ drum and cylinder

        private static void GritFuel(Vector3 pos, float k)
        {
            var show = TheShow();
            show.Ready();
            float floor = Floor(pos), root = Mathf.Sqrt(k);
            Vector3 foot = new Vector3(pos.x, floor, pos.z), mid = foot + Vector3.up * (0.6f * k);
            float wind = 1.2f + LR2.World.WeatherSystem.Wind * 2.6f;
            ExplosionFlash.SpawnBlast(foot + Vector3.up * 1.7f, 2600000f * k * Roofed(foot), 55f, 0.3f, true);
            ExplosionFlash.Claim(pos + Vector3.up * 0.6f);
            bool hasAirFire = LR2World.SupportsFireAt(pos);
            bool sim = SimReady && hasAirFire, roofed = Roofed(foot) < 1f;
            if (sim) { PuddleStart(); SimFuel(foot, k, wind); }
            else show.Warm(mid + Vector3.up * 1.2f, 420000f * k, 28f, 2.2f);

            for (int i = 0; i < (sim && roofed ? 1 : 4); i++) Send(show.Stars, mid, Vector3.zero, R(0.035f, 0.06f), R(1.8f, 3f) * root, Color.white, R(0f, 6.28f));
            // the white heart: gone to orange in a few frames
            for (int i = 0; i < (sim ? 0 : 6); i++)
            {
                Vector3 d = Dir(0.2f, 1.7f);
                Send(show.Heart, mid + d * (0.2f * k), d * (R(2f, 7f) * root) + Vector3.up * R(1f, 3f), R(0.3f, 0.55f), R(0.7f, 1.2f) * root, Color.white, R(0f, 6.28f));
            }
            // the rolling flame: thrown out, slowed, rising; lumps of many sizes
            // (not with the simulated ball, and no flames without air)
            for (int i = 0; hasAirFire && i < (sim ? 0 : 40); i++)
            {
                Vector3 d = Dir(0.1f, sim ? 0.7f : 1.8f);
                float big = Next(), wide = (0.55f + 1.15f * big * big) * root * (sim ? 0.55f : 1f);
                Send(show.Blaze, Above(mid + d * (R(0.2f, 0.7f) * k), floor, wide), d * (R(5f, 18f) * root) + Vector3.up * R(0.5f, 4f), R(0.55f, 1.3f), wide,
                    Shade(R(0.65f, 1.15f)), R(0f, 6.28f));
            }
            // burning fuel thrown past the ball as long needles, they break its round outline
            if (sim)
                for (int i = 0; i < 40; i++)
                {
                    Vector3 d = Dir(0.1f, 2f);
                    Send(s_sparks, mid + d * 0.5f, d * (R(20f, 50f) * root), R(0.12f, 0.4f), R(0.05f, 0.1f), new Color(1f, 0.6f, 0.25f, 1f));
                }
            // under a ceiling: flames run out along it, and soot stays up there
            float roof = roofed ? Ceiling(foot) : 1e4f;
            if (roof < 1e3f)
            {
                for (int i = 0; i < (sim ? 0 : 26); i++)
                {
                    float a = (i + Next()) / 26f * Mathf.PI * 2f, big = R(0.5f, 1.1f);
                    Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    Send(show.Blaze, new Vector3(foot.x, roof - big * 0.45f, foot.z) + d * R(0.2f, 1.4f), d * (R(8f, 26f) * root), R(0.35f, 1f), big, Shade(R(0.6f, 1.05f)), R(0f, 6.28f));
                }
                for (int i = 0; i < 18; i++)
                {
                    float a = (i + Next()) / 18f * Mathf.PI * 2f, big = R(0.6f, 1.1f);
                    Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    Send(show.Black, new Vector3(foot.x, roof - big * 0.6f, foot.z) + d * R(0.3f, 2.2f), d * R(0.3f, 1.4f), R(4f, 7f), big, Grey(0.06f, 0.13f, 0.08f, R(0.5f, 0.75f)), R(0f, 6.28f));
                }
            }
            // flame that keeps welling up for half a second
            if (!sim) show.Well(mid, 0.6f, k);
            // oily soot inside and around it
            // many small ones, spread wide: a few large ones ran together into one black disc
            for (int i = 0; i < (sim ? 0 : 24); i++)
            {
                Vector3 d = Dir(0.1f, 2.2f);
                Send(show.Veins, mid + d * (R(0.7f, 1.6f) * k), d * (R(3f, 9f) * root) + Vector3.up * R(0.5f, 2.5f), R(0.55f, 1.2f), R(0.3f, 0.65f) * root, Grey(0.04f, 0.11f, 0.22f, R(0.2f, 0.42f)), R(0f, 6.28f));
            }
            // the black column
            if (!sim) show.Column(mid + Vector3.up * 0.5f, 2.6f, (int)(58 * Mathf.Clamp(k, 0.7f, 1.3f)), wind, true, root);
            if (hasAirFire)
            {
                // burning liquid on the floor, burning drops
                // a few ragged puddles, not a ring: the largest under the drum, the others where it was thrown, mostly to one side
                float longest = R(7f, 9f);
                show.Spill(foot, longest, 9);
                SimPool(foot, longest, 1.7f * root);
                float thrown = Next() * Mathf.PI * 2f;
                for (int i = 0; i < 4; i++)
                {
                    float a = thrown + (i < 3 ? R(-1.3f, 1.3f) : R(2.2f, 4f)), r = R(0.8f, 2.8f) * root;
                    Vector3 spot = foot + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                    float burns = R(2.5f, 6.5f);
                    show.Spill(spot, burns, 2 + (int)(Next() * 5f));
                    SimPool(spot, burns, R(0.55f, 1.1f));
                }
                show.Warm(foot + Vector3.up * 0.5f, 45000f * k, 10f, 7.5f);
            }
            // burning liquid in arcs, more of it to one side; it lights where it lands and burns on
            float side = Next() * Mathf.PI * 2f;
            for (int i = 0; i < 16; i++)
            {
                Vector3 d = Dir(0.6f, 2.4f);
                if (sim && i < 10) d = new Vector3(Mathf.Cos(side + R(-0.7f, 0.7f)), R(0.35f, 1.6f), Mathf.Sin(side + R(-0.7f, 0.7f))).normalized;
                show.Drop(mid, d * (R(4f, 10f) * root), R(0.03f, 0.075f));
            }
            // the drum comes apart: curved plates of its shell and its lid tumble away
            if (sim)
            {
                for (int i = 0; i < 7; i++)
                {
                    float a = side + R(-1.6f, 1.6f) + (i > 4 ? Mathf.PI : 0f);
                    show.Plate(mid, new Vector3(Mathf.Cos(a) * R(2f, 7f), R(2.5f, 8f), Mathf.Sin(a) * R(2f, 7f)), R(0.13f, 0.32f), false);
                }
                show.Plate(mid + Vector3.up * 0.4f, new Vector3(R(-2f, 2f), R(8f, 12f), R(-2f, 2f)), 0.5f, true);
            }
            for (int i = 0; i < 50; i++)
            {
                Vector3 d = Dir(0.1f, 1.6f);
                Send(show.Sparks, mid + d * 0.2f, d * R(6f, 22f), R(0.4f, 1.6f), R(0.018f, 0.04f), Color.white);
            }
            // the earth round it
            // the thin ring of dust the pressure lifts off the floor, fast and low
            for (int i = 0; i < 84; i++)
            {
                float a = (i + Next()) / 84f * Mathf.PI * 2f;
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Send(show.Ring, foot + d * R(0.5f, 1.1f) + Vector3.up * R(0.14f, 0.3f), d * (R(45f, 85f) * root), R(0.7f, 1.6f), R(0.3f, 0.52f), Grey(0.3f, 0.44f, 0.16f, R(0.28f, 0.5f)));
            }
            for (int i = 0; i < 10; i++)
            {
                Vector3 d = Dir(0.7f, 2.4f);
                show.Lump(mid, d * R(6f, 12f), R(0.04f, 0.1f), false);
            }
            show.Litter(foot, 70, 4.5f);
            show.WallDust(mid, 8f);
        }

        private static Color Shade(float v) => new Color(v, v, v, 1f);

        /// <summary>A flame card does not fade into the floor in this blend: it would be cut in a straight line.</summary>
        private static Vector3 Above(Vector3 at, float floor, float size) { at.y = Mathf.Max(at.y, floor + size * 0.5f); return at; }

        /// <summary>Between walls and a ceiling the light of a flash comes back from all sides: at full strength the whole view was white.</summary>
        private static float Roofed(Vector3 foot) =>
            Physics.Raycast(foot + Vector3.up * 0.5f, Vector3.up, 7f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? 0.22f : 1f;

        private static float Floor(Vector3 pos) =>
            Physics.Raycast(pos + Vector3.up * 0.4f, Vector3.down, out var hit, 4f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) ? hit.point.y : pos.y;

        // ------------------------------------------------------------------------------------------------ what moves over time

        /// <summary>The systems of the new look, and what needs more than one frame: lumps and drops with their trails, the feeding of
        /// the column, litter coming down, liquid burning on the floor, the glow of fire. Lives with the particle systems, goes with the map.</summary>
        private sealed class Show : MonoBehaviour
        {
            public ParticleSystem Stars, Flames, Blaze, Heart, Licks, Folds, Smoke, Veins, Ring, Sparks, Black;
            private ParticleSystem _chips, _scraps;
            private bool _dressed;

            private const int MaxLumps = 110, MaxScraps = 420, MaxFeeds = 10, MaxPools = 96, MaxGlows = 8, MaxPlates = 40;
            private struct Sheeted { public Vector3 at, v, turn, rest; public float size, born; public bool live, lid; public int bounces; }
            private readonly Sheeted[] _plates = new Sheeted[MaxPlates];
            private ParticleSystem _shells, _lids;
            private ParticleSystem.Particle[] _shellDraw, _lidDraw;
            private int _plate;
            private bool _platesShown;
            private struct Lumped { public Vector3 at, v, axis; public float size, turn, angle, born, next; public bool trail, fire, live; public int bounces; }
            private struct Scrap { public Vector3 at, v; public float born, life, size, phase; public Color32 colour; public bool live; }
            private struct Feed { public Vector3 at; public float born, seconds, next, every, wind, scale, near, thin, lift, sunny, sunned, shade; public int kind; public bool live; }
            private struct Puddle { public Vector3 at; public float born, seconds, next, size; public bool live; }
            private struct Shine { public Light light; public float born, seconds, lumens; }

            private readonly Lumped[] _lumps = new Lumped[MaxLumps];
            private readonly Scrap[] _litter = new Scrap[MaxScraps];
            private readonly Feed[] _feeds = new Feed[MaxFeeds];
            private readonly Puddle[] _pools = new Puddle[MaxPools];
            private readonly Shine[] _glows = new Shine[MaxGlows];
            private ParticleSystem.Particle[] _chipDraw, _scrapDraw;
            private int _lump, _scrap, _feed, _pool, _glow;
            private bool _chipsShown, _scrapsShown;

            public void Build(LR2FxLibrary lib)
            {
                LR2BlastTex.Begin();
                Smoke = Lit(lib, "Grit Smoke", 900, DustDrag, 2.8f, 0.8f, 0.04f, false, 4200001u);
                Ring = Lit(lib, "Grit Ring", 520, DustDrag, 3.4f, 1.2f, 0.01f, false, 4200002u);
                Folds = Lit(lib, "Grit Folds", 300, 9f, 1.7f, 0.8f, 0.2f, false, 4200003u);
                Veins = Lit(lib, "Grit Veins", 240, 9f, 2.2f, 1f, 0.3f, false, 4200004u);
                var shade = Veins.colorOverLifetime;
                shade.color = Fade(new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0f, 0.08f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f));
                var low = Ring.noise; low.strength = 0.45f;
                Black = Soot(lib, 4200005u);
                var bm = Black.main; bm.maxParticles = 420;
                var rise = Black.sizeOverLifetime;
                rise.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f, 0f, 3f), new Keyframe(0.35f, 2f, 1.8f, 1.8f), new Keyframe(1f, 3.1f, 1.2f, 0f)));
                var thin = Black.colorOverLifetime;
                thin.color = Fade(new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.04f), new GradientAlphaKey(0.85f, 0.45f), new GradientAlphaKey(0f, 1f));
                Veins.GetComponent<ParticleSystemRenderer>().sortingFudge = -4f;
                Folds.GetComponent<ParticleSystemRenderer>().sortingFudge = -4.5f;

                Sparks = Glow(Brighter(ref s_sparkMat, lib.embers, 5f), "Grit Sparks", 500, true, 4200006u, Vector2Int.one);
                var sm = Sparks.main; sm.gravityModifier = 1f;
                var hit = Sparks.collision;
                hit.enabled = true;
                hit.type = ParticleSystemCollisionType.World;
                hit.mode = ParticleSystemCollisionMode.Collision3D;
                hit.quality = ParticleSystemCollisionQuality.High;
                hit.collidesWith = LR2Layers.EnvironmentMask;
                hit.bounce = 0.42f;
                hit.dampen = 0.3f;
                hit.maxCollisionShapes = 32;

                Stars = New("Grit Stars", 80, 4200007u);
                Flames = New("Grit Flame", 700, 4200008u);
                Heart = New("Grit Heart", 90, 4200009u);
                Blaze = New("Grit Blaze", 500, 4200012u);
                Licks = New("Grit Licks", 500, 4200013u);
                Flame(Flames, -2.5f);
                Flame(Blaze, -2.5f);
                Flame(Heart, -3f);
                Standing(Licks);
                var light = Stars.GetComponent<ParticleSystemRenderer>();
                light.maxParticleSize = 2f; light.sortingFudge = -6f;
                var sheet = Stars.textureSheetAnimation;
                sheet.enabled = true;
                sheet.numTilesX = sheet.numTilesY = LR2BlastTex.FlashTiles;
                sheet.startFrame = new ParticleSystem.MinMaxCurve(0f);
                sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0.999f);
                Stars.Play(); Flames.Play(); Heart.Play(); Blaze.Play(); Licks.Play();

                var shader = Shader.Find("HDRP/Lit");
                if (shader != null)
                {
                    if (s_chipMat == null) { s_chipMat = Matte(shader, "LR2 blast lumps", new Color(0.44f, 0.38f, 0.32f)); s_chipMat.SetTexture("_BaseColorMap", s_stoneTex = Stone()); }
                    if (s_scrapMat == null) s_scrapMat = Matte(shader, "LR2 blast litter", new Color(0.19f, 0.16f, 0.11f));
                }
                s_chipMeshes ??= new[] { Chip(11u), Chip(23u), Chip(37u), Chip(58u) };
                if (s_scrapMesh == null) s_scrapMesh = Leaf();
                _chips = Solid("Grit Lumps", MaxLumps, s_chipMeshes[0], s_chipMat, 4200010u);
                _chips.GetComponent<ParticleSystemRenderer>().SetMeshes(s_chipMeshes);
                if (shader != null && s_plateMat == null) { s_plateMat = Matte(shader, "LR2 blast drum plate", new Color(0.16f, 0.055f, 0.035f)); s_plateMat.SetFloat("_Metallic", 0.6f); s_plateMat.SetFloat("_Smoothness", 0.38f); }
                if (s_shellMesh == null) s_shellMesh = ShellPlate();
                if (s_lidMesh == null) s_lidMesh = Lid();
                _shells = Solid("Grit Drum Plates", MaxPlates, s_shellMesh, s_plateMat, 4200014u);
                _lids = Solid("Grit Drum Lids", 8, s_lidMesh, s_plateMat, 4200015u);
                _shellDraw = new ParticleSystem.Particle[MaxPlates];
                _lidDraw = new ParticleSystem.Particle[8];
                _scraps = Solid("Grit Litter", MaxScraps, s_scrapMesh, s_scrapMat, 4200011u);
                _chipDraw = new ParticleSystem.Particle[MaxLumps];
                _scrapDraw = new ParticleSystem.Particle[MaxScraps];
                for (int i = 0; i < MaxGlows; i++)
                {
                    var go = new GameObject("Grit Glow");
                    go.transform.SetParent(transform, false);
                    var l = go.AddComponent<Light>();
                    l.type = LightType.Point; l.shadows = LightShadows.None; l.lightUnit = LightUnit.Lumen; l.intensity = 0f;
                    l.color = new Color(1f, 0.55f, 0.2f);
                    if (!go.TryGetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>(out _)) go.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
                    l.enabled = false;
                    _glows[i].light = l;
                    if (Sim) LR2.World.LR2DustLights.Own(l);      // the simulated smoke is lit by the fire under it
                }
            }

            /// <summary>Puts the baked pictures on, once they are there (until then the pictures of the library).</summary>
            public void Ready()
            {
                if (_dressed) return;
                var lib = LR2FxLibrary.Instance;
                bool baked = LR2BlastTex.Get(out var smoke, out var flame, out var star);
                if (baked)
                {
                    if (s_smokeMat == null)
                    {
                        s_smokeMat = new Material(lib.smokeLit) { name = "LR2 blast smoke", hideFlags = HideFlags.DontSave };
                        s_smokeMat.mainTexture = smoke;
                        s_smokeMat.SetTexture("_MainTex", smoke);
                        s_smokeMat.SetFloat("_SoftFade", 0.35f);
                        s_smokeMat.SetFloat("_LampScale", 0.8f);
                        if (NearEase) s_smokeMat.SetFloat("_NearFade", 2f);      // B423: no puff sits on the eye
                    }
                    if (s_flameMat == null && lib.fire != null)
                    {
                        s_flameMat = new Material(lib.fire) { name = "LR2 blast flame", hideFlags = HideFlags.DontSave };
                        s_flameMat.SetTexture("_MainTex", flame);
                        s_flameMat.SetColor("_Color", Color.white);
                        s_flameMat.SetFloat("_Intensity", 2.1f);
                        s_flameMat.SetFloat("_Cover", 0f);
                        s_flameMat.SetFloat("_PremultiplyAlpha", 1f);
                        s_flameMat.SetFloat("_SoftFade", 0.3f);
                    }
                    if (s_blazeMat == null && s_flameMat != null)
                    {
                        s_blazeMat = new Material(s_flameMat) { name = "LR2 blast fuel fire", hideFlags = HideFlags.DontSave };
                        s_blazeMat.SetTexture("_MainTex", LR2BlastTex.Blaze);
                        s_blazeMat.SetFloat("_Intensity", 1.1f);
                        s_blazeMat.SetFloat("_SoftFade", 0.45f);
                        s_lickMat = new Material(s_blazeMat) { name = "LR2 blast puddle fire", hideFlags = HideFlags.DontSave };
                        s_lickMat.SetTexture("_MainTex", LR2BlastTex.Lick);
                        s_lickMat.SetFloat("_Intensity", 0.85f);
                        s_lickMat.SetFloat("_SoftFade", 0.12f);
                    }
                    if (s_starMat == null && lib.fireGlow != null)
                    {
                        s_starMat = new Material(lib.fireGlow) { name = "LR2 blast flash", hideFlags = HideFlags.DontSave };
                        s_starMat.SetTexture("_MainTex", star);
                        s_starMat.SetFloat("_Intensity", 15f);
                        s_starMat.SetFloat("_SoftFade", 0.7f);
                    }
                    // The smoke of the fires behind the walls is drawn after everything else (its shader's queue, +10) and lay on top of the
                    // smoke of a blast in front of it: the blast's own copies are drawn after it.
                    foreach (var m in new[] { s_smokeMat, s_flameMat, s_blazeMat, s_lickMat, s_starMat, s_sparkMat })
                        if (m != null) m.renderQueue = (int)RenderQueue.Transparent + 12;
                    // the simulated cards take the places above that (+13 on, far to near): flashes, sparks and small flames go over them
                    if (Sim)
                        foreach (var m in new[] { s_flameMat, s_blazeMat, s_lickMat, s_starMat, s_sparkMat })
                            if (m != null) m.renderQueue = (int)RenderQueue.Transparent + 40;
                    _dressed = true;
                }
                foreach (var ps in new[] { Smoke, Ring, Folds, Veins, Black })
                {
                    var pr = ps.GetComponent<ParticleSystemRenderer>();
                    pr.sharedMaterial = baked ? s_smokeMat : lib.smokeLit;
                    var sheet = ps.textureSheetAnimation;
                    sheet.numTilesX = baked ? LR2BlastTex.SmokeTiles : Mathf.Max(1, lib.smokeLitTiles.x);
                    sheet.numTilesY = baked ? LR2BlastTex.SmokeTiles : Mathf.Max(1, lib.smokeLitTiles.y);
                    pr.renderMode = ParticleSystemRenderMode.Billboard;
                    pr.maxParticleSize = 1.3f;
                }
                foreach (var ps in new[] { Flames, Heart, Blaze, Licks })
                {
                    var fuel = ps == Licks ? s_lickMat : ps == Flames ? s_flameMat : s_blazeMat;
                    ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = baked && fuel != null ? fuel : lib.fire;
                    var sheet = ps.textureSheetAnimation;
                    sheet.numTilesX = baked ? LR2BlastTex.FlameCols : Mathf.Max(1, lib.fireTiles.x);
                    sheet.numTilesY = baked ? LR2BlastTex.FlameRows : Mathf.Max(1, lib.fireTiles.y);
                    sheet.animation = baked ? ParticleSystemAnimationType.SingleRow : ParticleSystemAnimationType.WholeSheet;
                    if (baked) sheet.rowMode = ParticleSystemAnimationRowMode.Random;
                }
                Stars.GetComponent<ParticleSystemRenderer>().sharedMaterial = baked && s_starMat != null ? s_starMat : lib.fireGlow;
                var st = Stars.textureSheetAnimation;
                st.enabled = baked;
            }

            private static ParticleSystem.MinMaxGradient Fade(params GradientAlphaKey[] alpha)
            {
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, alpha);
                return g;
            }

            private static void Flame(ParticleSystem ps, float front)
            {
                var vel = ps.velocityOverLifetime;
                vel.enabled = true;
                vel.speedModifier = new ParticleSystem.MinMaxCurve(1f, DragCurve(FireDrag));
                var force = ps.forceOverLifetime;
                force.enabled = true;
                force.space = ParticleSystemSimulationSpace.World;
                force.y = new ParticleSystem.MinMaxCurve(4f);
                var size = ps.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, SwellCurve(FireDrag, 1.1f, 0.6f));
                var color = ps.colorOverLifetime;
                color.enabled = true;
                color.color = Fade(new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.65f), new GradientAlphaKey(0f, 1f));
                var sheet = ps.textureSheetAnimation;
                sheet.enabled = true;
                sheet.startFrame = new ParticleSystem.MinMaxCurve(0f);
                sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 0.999f));
                var pr = ps.GetComponent<ParticleSystemRenderer>();
                pr.maxParticleSize = 1.5f;
                pr.sortingFudge = front;
            }

            /// <summary>The flames on spilled liquid: they stand, rise a little and go.</summary>
            private static void Standing(ParticleSystem ps)
            {
                var color = ps.colorOverLifetime;
                color.enabled = true;
                color.color = Fade(new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0.85f, 0.6f), new GradientAlphaKey(0f, 1f));
                var size = ps.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.75f), new Keyframe(0.4f, 1f), new Keyframe(1f, 1.15f)));
                var sheet = ps.textureSheetAnimation;
                sheet.enabled = true;
                sheet.startFrame = new ParticleSystem.MinMaxCurve(0f);
                sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 0.999f));
                var pr = ps.GetComponent<ParticleSystemRenderer>();
                pr.maxParticleSize = 1.5f;
                pr.sortingFudge = -2f;
            }

            private static Material Matte(Shader shader, string name, Color colour)
            {
                var m = new Material(shader) { name = name, hideFlags = HideFlags.DontSave };
                m.SetColor("_BaseColor", colour);
                m.SetFloat("_Smoothness", 0.12f);
                m.SetFloat("_Metallic", 0f);
                return m;
            }

            private ParticleSystem Solid(string name, int most, Mesh mesh, Material mat, uint seed)
            {
                var ps = New(name, most, seed);
                var main = ps.main;
                main.startSize3D = true;
                var pr = ps.GetComponent<ParticleSystemRenderer>();
                pr.renderMode = ParticleSystemRenderMode.Mesh;
                pr.mesh = mesh;
                pr.alignment = ParticleSystemRenderSpace.World;
                pr.enableGPUInstancing = false;
                pr.sharedMaterial = mat;
                pr.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                pr.shadowCastingMode = ShadowCastingMode.Off;
                pr.receiveShadows = true;
                return ps;
            }

            /// <summary>A lump of broken concrete, about 1 across: a ball cut by a few planes at random angles, the cut faces rough.</summary>
            private static Mesh Chip(uint seed)
            {
                const int n = 5, cuts = 9;
                var random = new Unity.Mathematics.Random(seed * 7919u + 1u);
                var side = new Vector3[cuts];
                var far = new float[cuts];
                for (int i = 0; i < cuts; i++)
                {
                    side[i] = (Vector3)random.NextFloat3Direction();
                    far[i] = random.NextFloat(0.24f, 0.44f);
                }
                Vector3 off = (Vector3)random.NextFloat3(0f, 40f), stretch = new Vector3(1.15f, random.NextFloat(0.65f, 0.95f), random.NextFloat(0.8f, 1.05f));
                Vector3 At(Vector3 d)
                {
                    d.Normalize();
                    float r = 0.55f;
                    for (int i = 0; i < cuts; i++) { float c = Vector3.Dot(d, side[i]); if (c > 0.05f) r = Mathf.Min(r, far[i] / c); }
                    Vector3 q = d * 5f + off;
                    float rough = Mathf.PerlinNoise(q.x + q.z * 0.7f, q.y - q.z * 0.6f) - 0.5f, fine = Mathf.PerlinNoise(q.x * 2.7f - q.z, q.y * 2.7f + q.z * 1.9f) - 0.5f;
                    return Vector3.Scale(d * (r * (1f + rough * 0.26f + fine * 0.14f)), stretch);
                }
                var v = new Vector3[8 * n * n * 3];
                var uv = new Vector2[v.Length];
                var index = new int[v.Length];
                int k = 0;
                void Face(Vector3 a, Vector3 b, Vector3 c)
                {
                    a = At(a); b = At(b); c = At(c);
                    Vector3 up = Vector3.Cross(b - a, c - a);
                    if (Vector3.Dot(up, a + b + c) < 0f) (b, c) = (c, b);
                    up = new Vector3(Mathf.Abs(up.x), Mathf.Abs(up.y), Mathf.Abs(up.z));
                    foreach (var p in new[] { a, b, c })
                    {
                        uv[k] = up.x > up.y && up.x > up.z ? new Vector2(p.y, p.z) : up.y > up.z ? new Vector2(p.x, p.z) : new Vector2(p.x, p.y);
                        v[k] = p; index[k] = k; k++;
                    }
                }
                for (int o = 0; o < 8; o++)
                {
                    Vector3 x = (o & 1) == 0 ? Vector3.right : Vector3.left, y = (o & 2) == 0 ? Vector3.up : Vector3.down, z = (o & 4) == 0 ? Vector3.forward : Vector3.back;
                    Vector3 P(int i, int j) => x * (n - i - j) + y * i + z * j;
                    for (int i = 0; i < n; i++)
                    for (int j = 0; j < n - i; j++)
                    {
                        Face(P(i, j), P(i + 1, j), P(i, j + 1));
                        if (j < n - i - 1) Face(P(i + 1, j), P(i + 1, j + 1), P(i, j + 1));
                    }
                }
                var mesh = new Mesh { name = "LR2 blast lump", hideFlags = HideFlags.DontSave, vertices = v, uv = uv, triangles = index };
                mesh.RecalculateNormals();
                return mesh;
            }

            /// <summary>The inside of concrete: grey with dark pores and pale stones in it, multiplied by the colour of the material.</summary>
            private static Texture2D Stone()
            {
                const int size = 64;
                var random = new Unity.Mathematics.Random(90417u);
                var px = new Color32[size * size];
                for (int i = 0; i < px.Length; i++)
                {
                    float x = i % size / (float)size, y = i / size / (float)size;
                    float g = 0.5f + (Mathf.PerlinNoise(x * 6f, y * 6f) - 0.5f) * 0.5f + random.NextFloat(-0.09f, 0.09f);
                    px[i] = new Color(g, g * 0.985f, g * 0.95f, 1f);
                }
                for (int s = 0; s < 70; s++)
                {
                    int cx = random.NextInt(size), cy = random.NextInt(size);
                    float r = random.NextFloat(0.8f, 3.4f), g = s % 3 == 0 ? 0.2f : random.NextFloat(0.55f, 0.95f);
                    for (int dy = -4; dy <= 4; dy++)
                    for (int dx = -4; dx <= 4; dx++)
                        if (dx * dx + dy * dy < r * r) px[((cy + dy + size) % size) * size + (cx + dx + size) % size] = new Color(g, g * 0.97f, g * 0.92f, 1f);
                }
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "LR2 broken concrete", hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Repeat };
                tex.SetPixels32(px);
                tex.Apply(true, true);
                return tex;
            }

            /// <summary>A piece of a drum's shell, 1 across: bent as the drum was, its edges torn, both sides.</summary>
            private static Mesh ShellPlate()
            {
                const int w = 7, h = 4;
                var v = new Vector3[w * h * 2];
                var t = new int[(w - 1) * (h - 1) * 12];
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = x / (w - 1f) - 0.5f, q = y / (h - 1f) - 0.5f;
                    bool edge = x == 0 || y == 0 || x == w - 1 || y == h - 1;
                    float torn = edge ? 0.62f + 0.62f * ((x * 7 + y * 13) % 5 / 4f) : 1f;
                    float a = u * 1.7f * (edge ? torn : 1f);
                    var p = new Vector3(Mathf.Sin(a) * 0.62f, (Mathf.Cos(a) - 0.75f) * 0.34f + q * u * 0.25f, q * 0.9f * torn);
                    v[y * w + x] = p; v[w * h + y * w + x] = p;
                }
                int n = 0;
                for (int side = 0; side < 2; side++)
                for (int y = 0; y < h - 1; y++)
                for (int x = 0; x < w - 1; x++)
                {
                    int a = side * w * h + y * w + x, b = a + w;
                    if (side == 0) { t[n++] = a; t[n++] = b; t[n++] = a + 1; t[n++] = a + 1; t[n++] = b; t[n++] = b + 1; }
                    else { t[n++] = a; t[n++] = a + 1; t[n++] = b; t[n++] = a + 1; t[n++] = b + 1; t[n++] = b; }
                }
                var mesh = new Mesh { name = "LR2 drum plate", hideFlags = HideFlags.DontSave, vertices = v, triangles = t };
                mesh.RecalculateNormals();
                return mesh;
            }

            /// <summary>The lid of a drum, 1 across: a dished disc with its rim, one side dented.</summary>
            private static Mesh Lid()
            {
                const int around = 18;
                var v = new Vector3[(around * 2 + 1) * 2];
                var t = new int[around * 9 * 2];
                for (int side = 0; side < 2; side++)
                {
                    int o = side * (around * 2 + 1);
                    v[o] = new Vector3(0f, 0.03f, 0f);
                    for (int i = 0; i < around; i++)
                    {
                        float a = i / (float)around * Mathf.PI * 2f, dent = i > 3 && i < 8 ? 0.82f : 1f;
                        v[o + 1 + i] = new Vector3(Mathf.Cos(a) * 0.46f * dent, 0f, Mathf.Sin(a) * 0.46f * dent);
                        v[o + 1 + around + i] = new Vector3(Mathf.Cos(a) * 0.5f * dent, 0.07f * dent, Mathf.Sin(a) * 0.5f * dent);
                    }
                }
                int n = 0;
                for (int side = 0; side < 2; side++)
                {
                    int o = side * (around * 2 + 1);
                    for (int i = 0; i < around; i++)
                    {
                        int a = o + 1 + i, b = o + 1 + (i + 1) % around, c = a + around, d = b + around;
                        int[] tri = { o, b, a, a, b, c, b, d, c };
                        if (side == 1) System.Array.Reverse(tri);
                        foreach (int k in tri) t[n++] = k;
                    }
                }
                var mesh = new Mesh { name = "LR2 drum lid", hideFlags = HideFlags.DontSave, vertices = v, triangles = t };
                mesh.RecalculateNormals();
                return mesh;
            }

            public void Plate(Vector3 at, Vector3 v, float size, bool lid)
            {
                _plates[_plate] = new Sheeted { at = at, v = v, size = size, lid = lid, born = Time.time, live = true,
                    turn = new Vector3(R(-600f, 600f), R(-300f, 300f), R(-600f, 600f)), rest = new Vector3(0f, R(0f, 360f), 0f) };
                _plate = (_plate + 1) % MaxPlates;
            }

            /// <summary>The plates fly, ring off the floor once or twice and lie flat; after some seconds they are gone (no collider: nothing
            /// that looks solid stays long where a player walks).</summary>
            private void Plates(float now, float dt)
            {
                int n = 0, m = 0;
                for (int i = 0; i < MaxPlates; i++)
                {
                    ref var c = ref _plates[i];
                    if (!c.live) continue;
                    float age = now - c.born;
                    if (age > 10f) { c.live = false; continue; }
                    if (c.v.sqrMagnitude > 0.003f)
                    {
                        c.v.y -= LR2World.Gravity * dt;
                        Vector3 step = c.v * dt;
                        float length = step.magnitude;
                        if (length > 1e-4f && Physics.Raycast(c.at, step / length, out var hit, length + 0.03f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                        {
                            c.at = hit.point + hit.normal * 0.025f;
                            float into = Vector3.Dot(c.v, hit.normal);
                            c.v = (c.v - hit.normal * into) * 0.55f - hit.normal * (into * 0.3f);
                            c.turn *= 0.55f;
                            c.bounces++;
                            if (hit.normal.y > 0.6f && (c.v.sqrMagnitude < 2.2f || c.bounces > 3)) c.v = Vector3.zero;
                        }
                        else c.at += step;
                        c.rest += c.turn * dt;
                    }
                    else
                    {
                        // lies down
                        c.rest = new Vector3(Mathf.MoveTowardsAngle(c.rest.x, 0f, 720f * dt), c.rest.y, Mathf.MoveTowardsAngle(c.rest.z, 0f, 720f * dt));
                    }
                    var one = new ParticleSystem.Particle
                    {
                        position = c.at, rotation3D = c.rest, startSize3D = Vector3.one * (c.size * Mathf.Clamp01(10f - age)),
                        startColor = new Color32(255, 255, 255, 255), startLifetime = 100f, remainingLifetime = 50f,
                    };
                    if (c.lid) { if (m < _lidDraw.Length) _lidDraw[m++] = one; }
                    else _shellDraw[n++] = one;
                }
                if (n + m > 0 || _platesShown) { _shells.SetParticles(_shellDraw, n); _lids.SetParticles(_lidDraw, m); }
                _platesShown = n + m > 0;
            }

            /// <summary>A torn scrap, both sides.</summary>
            private static Mesh Leaf()
            {
                Vector3[] p = { new Vector3(-0.5f, 0f, -0.3f), new Vector3(0.45f, 0.08f, -0.45f), new Vector3(0.5f, 0f, 0.25f), new Vector3(-0.15f, -0.06f, 0.48f) };
                var v = new[] { p[0], p[1], p[2], p[3], p[0], p[1], p[2], p[3] };
                var mesh = new Mesh { name = "LR2 blast scrap", hideFlags = HideFlags.DontSave, vertices = v, triangles = new[] { 0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7 } };
                mesh.RecalculateNormals();
                return mesh;
            }

            /// <summary>One of each, a thousandth of a millimetre and clear: drawn once, seen by nobody.</summary>
            public void Draw(Vector3 at)
            {
                foreach (var ps in new[] { Stars, Flames, Blaze, Heart, Licks, Folds, Smoke, Veins, Ring, Sparks, Black, s_sparks, s_clods })
                    if (ps != null) Send(ps, at, Vector3.zero, 0.05f, 1e-6f, Color.clear);
                foreach (var ps in new[] { _chips, _scraps, _shells, _lids })
                    if (ps != null) ps.Emit(new ParticleSystem.EmitParams { position = at, startSize = 1e-6f, startLifetime = 0.05f, startColor = Color.clear }, 1);
            }

            private void OnDestroy()
            {
                for (int i = 0; i < MaxGlows; i++) _glows[i].light = null;
                if (s_show == this) s_show = null;
            }

            // -------------------------------------------------------------------------------- what is asked for

            public void Warm(Vector3 at, float lumens, float range, float seconds)
            {
                ref var g = ref _glows[_glow]; _glow = (_glow + 1) % MaxGlows;
                if (g.light == null) return;
                g.born = Time.time; g.seconds = seconds; g.lumens = lumens;
                g.light.transform.position = at; g.light.range = range; g.light.enabled = true; g.light.intensity = lumens;
            }

            public void Lump(Vector3 at, Vector3 v, float size, bool trail) => Put(at, v, size, trail, false);
            public void Drop(Vector3 at, Vector3 v, float size) => Put(at, v, size, true, true);

            private void Put(Vector3 at, Vector3 v, float size, bool trail, bool fire)
            {
                _lumps[_lump] = new Lumped { at = at, v = v, axis = new Vector3(R(0f, 360f), R(0f, 360f), R(0f, 360f)), turn = R(-700f, 700f), size = size, trail = trail, fire = fire, born = Time.time, next = Time.time + R(0f, 0.03f), live = true };
                _lump = (_lump + 1) % MaxLumps;
            }

            // without air nothing wells up or stands as a column: what the blast throws out is gone at once
            public void Column(Vector3 at, float seconds, int puffs, float wind, bool oil, float scale)
            {
                if (LR2World.AirDensity < 0.05f) return;
                Add(new Feed { at = at, born = Time.time, seconds = seconds, next = Time.time + 0.03f, every = seconds / puffs, wind = wind, scale = scale, near = s_near, thin = s_thin, lift = s_lift, sunny = s_sunny, sunned = s_sunned, shade = s_shade, kind = oil ? 1 : 0, live = true });
            }

            public void Well(Vector3 at, float seconds, float k)
            {
                if (LR2World.AirDensity < 0.05f) return;
                Add(new Feed { at = at, born = Time.time, seconds = seconds, next = Time.time + 0.05f, every = 0.016f, scale = k, kind = 2, live = true });
            }

            private void Add(Feed f) { _feeds[_feed] = f; _feed = (_feed + 1) % MaxFeeds; }

            public void Pool(Vector3 at, float seconds, float size)
            {
                if (!Physics.Raycast(at + Vector3.up * 0.8f, Vector3.down, out var hit, 2.5f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) return;
                _pools[_pool] = new Puddle { at = hit.point + Vector3.up * 0.03f, born = Time.time, seconds = seconds, next = Time.time + R(0.05f, 0.4f), size = size, live = true };
                if (hit.normal.y > 0.9f) PuddleSpot(hit.point, size, seconds);
                _pool = (_pool + 1) % MaxPools;
            }

            /// <summary>A puddle of burning liquid: spots that run into each other along a crooked way. The outer ones burn out first.</summary>
            public void Spill(Vector3 at, float seconds, int spots)
            {
                float way = Next() * Mathf.PI * 2f;
                Vector3 p = at;
                for (int i = 0; i < spots; i++)
                {
                    float far = i / (float)spots;
                    Pool(p, seconds * (1f - far * R(0.3f, 0.65f)), R(0.22f, 0.44f) * (1f - far * 0.35f));
                    if (i % 4 == 3) p = at;
                    way += R(-1.2f, 1.2f);
                    p += new Vector3(Mathf.Cos(way), 0f, Mathf.Sin(way)) * R(0.2f, 0.4f);
                }
            }

            public void Litter(Vector3 foot, int count, float wide)
            {
                for (int i = 0; i < count; i++)
                {
                    float a = Next() * Mathf.PI * 2f, r = Mathf.Sqrt(Next()) * wide;
                    int kind = i % 5;               // 0: paper, 1 and 2: ash, 3 and 4: grit
                    float size = kind == 0 ? R(0.05f, 0.12f) : kind < 3 ? R(0.025f, 0.06f) : R(0.012f, 0.03f);
                    Color32 c = kind == 0 ? Color.Lerp(new Color(0.55f, 0.5f, 0.4f), new Color(0.2f, 0.16f, 0.11f), Next()) : kind < 3 ? (Color)new Color(0.05f, 0.045f, 0.04f) : new Color(0.16f, 0.12f, 0.09f);
                    // thrown up with the blast, and coming down again over some seconds
                    _litter[_scrap] = new Scrap
                    {
                        at = foot + new Vector3(Mathf.Cos(a) * r * 0.5f, R(0.3f, 1.2f), Mathf.Sin(a) * r * 0.5f),
                        v = new Vector3(Mathf.Cos(a) * r * 1.6f, R(4f, kind >= 3 ? 16f : 12f), Mathf.Sin(a) * r * 1.6f),
                        born = Time.time, life = R(2.4f, 4.2f), size = size, phase = R(0f, 6.28f), colour = c, live = true,
                    };
                    _scrap = (_scrap + 1) % MaxScraps;
                }
            }

            /// <summary>Dust shaken off what stands near: it slides down the face.</summary>
            public void WallDust(Vector3 from, float reach, bool splinters = false)
            {
                for (int i = 0; i < 20; i++)
                {
                    float a = (i + Next()) / 20f * Mathf.PI * 2f;
                    Vector3 d = new Vector3(Mathf.Cos(a), R(-0.02f, 0.45f), Mathf.Sin(a)).normalized;
                    if (!Physics.Raycast(from, d, out var hit, reach, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore) || Mathf.Abs(hit.normal.y) > 0.5f) continue;
                    Vector3 side = Vector3.Cross(Vector3.up, hit.normal);
                    float near = 1f - hit.distance / reach;
                    // bits of the wall itself, knocked off by a blast at its foot
                    if (splinters && hit.distance < 3.2f && LR2WallDust.Enabled)
                        LR2WallDust.Splinters(LR2.World.CellWall.DustKindOf(hit.transform, LR2.Combat.SurfaceType.Concrete), hit.point, hit.normal, 5);
                    for (int j = 0; j < 5; j++)
                        Send(Black, hit.point + hit.normal * 0.18f + side * R(-0.8f, 0.8f) + Vector3.up * R(-0.3f, 0.8f), hit.normal * R(0.1f, 0.4f) + Vector3.down * R(0.35f, 1.1f),
                            R(1.4f, 3f), R(0.18f, 0.42f), Grey(0.3f, 0.44f, 0.14f, R(0.3f, 0.6f) * (0.5f + near)));
                }
            }

            // -------------------------------------------------------------------------------- every frame

            private void Update()
            {
                float now = Time.time, dt = Mathf.Min(Time.deltaTime, 0.05f);
                if (dt <= 0f) return;
                for (int i = 0; i < MaxGlows; i++)
                {
                    ref var g = ref _glows[i];
                    if (g.light == null || !g.light.enabled) continue;
                    float u = (now - g.born) / g.seconds;
                    if (u >= 1f) { g.light.enabled = false; continue; }
                    float flicker = 0.82f + 0.12f * Mathf.Sin(now * 31f + i * 2.1f) + 0.06f * Mathf.Sin(now * 77f + i);
                    g.light.intensity = g.lumens * (1f - u) * (1f - u) * flicker;
                }
                for (int i = 0; i < MaxFeeds; i++)
                {
                    ref var f = ref _feeds[i];
                    if (!f.live) continue;
                    while (f.next <= now && f.next < f.born + f.seconds)
                    {
                        float u = (f.next - f.born) / f.seconds;
                        f.next += f.every;
                        s_near = f.near; s_thin = f.thin; s_sunny = f.sunny; s_sunned = f.sunned; s_shade = f.shade;
                        Feeding(f, u);
                        NearDone();
                    }
                    if (now >= f.born + f.seconds) f.live = false;
                }
                for (int i = 0; i < MaxPools; i++)
                {
                    ref var p = ref _pools[i];
                    if (!p.live || p.next > now) continue;
                    float left = 1f - (now - p.born) / p.seconds;
                    if (left <= 0f) { p.live = false; continue; }
                    p.next = now + R(0.06f, 0.11f);
                    float s = p.size * (0.3f + 0.7f * Mathf.Sqrt(left));
                    // the low body of the fire, wide enough to join with its neighbours
                    Tongue(p.at + new Vector3(R(-s, s) * 0.5f, s * R(0.35f, 0.65f), R(-s, s) * 0.5f), new Vector3(R(-0.1f, 0.2f), R(0.05f, 0.35f), R(-0.1f, 0.1f)), R(0.3f, 0.55f), s * R(2.2f, 3.4f), s * R(1.2f, 2.2f), R(0.55f, 0.9f));
                    // and now and then a tongue that licks up out of it
                    if (Next() < 0.34f * left + 0.08f)
                    {
                        float tall = s * R(1.8f, 6f);
                        Tongue(p.at + new Vector3(R(-s, s), tall * 0.34f, R(-s, s)), new Vector3(R(-0.1f, 0.4f), R(0.4f, 1.5f), R(-0.2f, 0.2f)), R(0.2f, 0.45f), s * R(0.9f, 1.7f), tall, R(0.75f, 1.15f));
                    }
                }
                Lumps(now, dt);
                Plates(now, dt);
                Scraps(now, dt);
            }

            private void Tongue(Vector3 at, Vector3 v, float life, float wide, float tall, float shade)
            {
                var ep = new ParticleSystem.EmitParams
                {
                    position = at, velocity = v, startLifetime = life, startSize3D = new Vector3(wide, tall, wide), startColor = Shade(shade),
                    rotation = R(-0.14f, 0.14f), randomSeed = s_seq * 2654435761u, applyShapeToPosition = false,
                };
                Licks.Emit(ep, 1);
            }

            private void Feeding(in Feed f, float u)
            {
                if (f.kind == 2)
                {
                    Vector3 d = Dir(0.4f, 2.4f);
                    Send(Blaze, f.at + d * (R(0.1f, 0.9f) * f.scale), d * R(2f, 8f) + Vector3.up * R(1f, 5f), R(0.45f, 0.95f), R(0.5f, 1.1f) * Mathf.Sqrt(f.scale) * (1f - u * 0.5f), Shade(R(0.55f, 0.9f)), R(0f, 6.28f));
                    return;
                }
                bool oil = f.kind == 1;
                // the first of it goes highest; the foot is fed last and stays thick
                float rise = oil ? R(2.2f, 3.4f) * (1.15f - u * 0.45f) : R(1.4f, 3.6f) * (1.2f - u * 0.8f);
                float wide = oil ? 0.55f * f.scale : 1.15f;       // a narrow foot of dust piled into one round ball
                Vector3 at = f.at + new Vector3(R(-wide, wide), R(-0.3f, 0.6f) + (oil ? 0f : R(0f, 0.6f)), R(-wide, wide));
                var v = new Vector3(f.wind * R(0.25f, 0.6f) + R(-0.3f, 0.3f), rise, R(-0.3f, 0.3f));
                float life = oil ? R(5f, 7.5f) : R(3.2f, 6f);
                float size = oil ? R(0.85f, 1.3f) * f.scale : R(0.6f, 1.6f);
                Color c = oil ? Grey(0.05f * Paler, 0.15f * Paler, 0.1f, R(0.85f, 1f)) : Grey(0.16f + 0.08f * f.lift, 0.32f + 0.1f * f.lift, 0.15f, R(0.7f, 0.9f));
                // what goes up first is the thinnest, so the head of the column frays instead of standing as round balls
                c.a *= Mathf.Clamp01(0.55f + u * 1.6f);
                // some of it hardly rises and stays thin and low: the cloud ran out in one straight line above the floor
                if (!oil && Next() < 0.34f)
                {
                    v.y *= R(0.02f, 0.3f); v.x += R(-0.5f, 0.5f); v.z += R(-0.5f, 0.5f);
                    at.y = f.at.y + R(-0.45f, 0.35f);
                    c.a *= R(0.35f, 0.7f);
                }
                Send(Black, at, v, life, size, c, R(0f, 6.28f));
                // fire licks up into the foot of the oily smoke for a while
                if (oil && u < 0.45f && Next() < 0.6f) Send(Blaze, at, v * 1.4f, R(0.45f, 0.9f), R(0.5f, 1f) * f.scale, Shade(R(0.4f, 0.7f)), R(0f, 6.28f));
            }

            private void Lumps(float now, float dt)
            {
                int n = 0;
                for (int i = 0; i < MaxLumps; i++)
                {
                    ref var c = ref _lumps[i];
                    if (!c.live) continue;
                    float age = now - c.born;
                    if (age > (c.fire ? 3f : 9f)) { c.live = false; continue; }
                    float speed = c.v.magnitude;
                    if (speed > 0.05f)
                    {
                        c.v.y -= LR2World.Gravity * dt;
                        Vector3 step = c.v * dt;
                        float length = step.magnitude;
                        if (length > 1e-4f && Physics.Raycast(c.at, step / length, out var hit, length + c.size * 0.3f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                        {
                            c.at = hit.point + hit.normal * (c.size * 0.3f);
                            float into = Vector3.Dot(c.v, hit.normal);
                            c.v = (c.v - hit.normal * into) * 0.6f - hit.normal * (into * 0.28f);
                            c.turn *= 0.6f;
                            c.bounces++;
                            if (c.fire) { Pool(c.at, R(0.6f, 1.8f), c.size * 2.2f); c.live = false; continue; }
                            if (-into > 2f) for (int j = 0; j < 3; j++) Send(Smoke, c.at, new Vector3(R(-5f, 5f), R(2f, 8f), R(-5f, 5f)), R(0.6f, 1.4f), R(0.12f, 0.28f), Grey(0.26f, 0.38f, 0.15f, 0.6f));
                            if (hit.normal.y > 0.6f && c.v.sqrMagnitude < 1.2f) c.v = Vector3.zero;
                        }
                        else c.at += step;
                        if (c.trail && !c.fire && c.bounces < 2 && speed > 3f)
                        {
                            int puffs = Mathf.Min(6, (int)(length / 0.16f) + 1);
                            for (int j = 0; j < puffs; j++)
                                Send(Black, c.at - step * (j / (float)puffs), c.v * 0.05f, R(0.45f, 1.1f) * Mathf.Clamp01(1.3f - (now - c.born)), c.size * R(1.5f, 2.6f), Grey(0.2f, 0.32f, 0.16f, R(0.3f, 0.48f)), R(0f, 6.28f));
                        }
                        if (c.trail && c.fire && c.bounces < 2 && speed > 1f)
                        {
                            int bits = Mathf.Min(4, (int)(length / 0.07f) + 1);
                            for (int j = 0; j < bits; j++)
                                Send(Blaze, c.at - step * (j / (float)bits), c.v * 0.2f, R(0.06f, 0.15f), c.size * R(1.2f, 2.4f), Shade(R(0.55f, 1f)), R(0f, 6.28f));
                        }
                    }
                    float shrink = c.fire ? 1f : Mathf.Clamp01((9f - age) / 1.5f);
                    // added up frame by frame: turn * age jumped back at every bounce, where the turn gets slower
                    if (speed > 0.05f) c.angle += c.turn * dt;
                    float turned = c.angle;
                    var shown = new ParticleSystem.Particle
                    {
                        position = c.at, rotation3D = c.axis + new Vector3(turned, turned * 0.6f, 0f), startSize3D = Vector3.one * (c.size * 1.6f * shrink),
                        startColor = c.fire ? new Color32(60, 30, 14, 255) : new Color32(255, 255, 255, 255), startLifetime = 100f, remainingLifetime = 50f,
                    };
                    shown.SetMeshIndex(i & 3);
                    _chipDraw[n++] = shown;
                }
                if (n > 0 || _chipsShown) _chips.SetParticles(_chipDraw, n);
                _chipsShown = n > 0;
            }

            private void Scraps(float now, float dt)
            {
                int n = 0;
                float wind = 0.3f + LR2.World.WeatherSystem.Wind * 1.6f;
                for (int i = 0; i < MaxScraps; i++)
                {
                    ref var s = ref _litter[i];
                    if (!s.live) continue;
                    float age = now - s.born, left = s.life - age;
                    if (left <= 0f) { s.live = false; continue; }
                    // air stops it fast, then it sinks at its own pace and flutters
                    float fall = s.size > 0.045f ? 0.9f : s.size > 0.022f ? 1.4f : 4f;
                    var rest = new Vector3(wind + Mathf.Sin(age * 5f + s.phase) * 0.8f, -fall + Mathf.Sin(age * 9f + s.phase * 2f) * fall * 0.4f, Mathf.Cos(age * 4f + s.phase) * 0.8f);
                    s.v = Vector3.Lerp(s.v, rest, 1f - Mathf.Exp(-dt * (s.size > 0.022f ? 3.5f : 1.8f)));
                    s.at += s.v * dt;
                    float spin = s.phase * 60f + age * 300f * (s.size > 0.045f ? 0.6f : 1.4f);
                    _scrapDraw[n++] = new ParticleSystem.Particle
                    {
                        position = s.at, rotation3D = new Vector3(spin, spin * 0.7f + s.phase * 57f, Mathf.Sin(age * 6f + s.phase) * 60f),
                        startSize3D = Vector3.one * (s.size * Mathf.Clamp01(left * 2f)), startColor = s.colour, startLifetime = 100f, remainingLifetime = 50f,
                    };
                }
                if (n > 0 || _scrapsShown) _scraps.SetParticles(_scrapDraw, n);
                _scrapsShown = n > 0;
            }
        }
    }
}
