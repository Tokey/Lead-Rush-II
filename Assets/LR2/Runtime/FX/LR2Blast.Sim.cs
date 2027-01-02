using LR2.Core;
using LR2.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// B420: the fire of a drum, of spilled liquid and the hard dirt of a grenade from simulated sheets (<see cref="LR2BlastSheets"/>). A few
    /// large cards turned to the eye and drawn by LR2/FireSheet: lit from six sides by the sun, the sky, lightning and the fire itself, the fire
    /// added over the smoke in the same pass. A drum is not one ball: a large one thrown to one side, a second low to the other, a small late
    /// one high up, flames that roll along the floor, tongues of burning liquid flung out, then the black column. Under a ceiling the fire
    /// rolls out along it. <c>-lr2NoSimBlast</c> gives the look before.
    /// </summary>
    public static partial class LR2Blast
    {
        public static bool Sim => s_sim ??= !LR2RunFlags.HasFlag("-lr2NoSimBlast");
        private static bool? s_sim;
        private static Cards s_cards;

        private static Cards TheCards()
        {
            if (s_cards != null) return s_cards;
            var shader = LR2BlastSheets.Shader;
            if (shader == null) return null;
            s_cards = s_root.AddComponent<Cards>();
            s_cards.Build(shader);
            return s_cards;
        }

        private static bool SimReady => Sim && LR2BlastSheets.Ready && TheCards() != null;

        /// <summary>Height of the ceiling over a place, very far when it is under the open sky.</summary>
        private static float Ceiling(Vector3 foot)
        {
            // two of three rays upward, so that a beam or a hole does not decide
            float low = 1e4f, next = 1e4f;
            for (int i = 0; i < 3; i++)
            {
                Vector3 from = foot + new Vector3(i == 1 ? 1.2f : i == 2 ? -0.7f : 0f, 1.3f, i == 1 ? 0.6f : i == 2 ? -1.1f : 0f);
                if (!Physics.Raycast(from, Vector3.up, out var hit, 8f, LR2Layers.EnvironmentMask, QueryTriggerInteraction.Ignore)) continue;
                if (hit.point.y < low) { next = low; low = hit.point.y; }
                else if (hit.point.y < next) next = hit.point.y;
            }
            return next;
        }

        private static Vector3 Flat(float angle) => new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));

        /// <summary>The fireball of a drum or a gas bottle and the black column after it.</summary>
        private static void SimFuel(Vector3 foot, float k, float wind)
        {
            var cards = TheCards();
            float root = Mathf.Sqrt(k), roof = Ceiling(foot);
            bool indoors = roof < 1e3f;
            float gain = indoors ? 0.85f : 1f;
            // the drum tears open to one side: everything is heavier there
            float turn = Next() * Mathf.PI * 2f;
            cards.NewGroup();

            // the hard core of the first moment
            var core = cards.Ball(LR2BlastSheets.Burst, foot + Vector3.up * 0.2f, 0f, 2.3f * root, 1.05f, gain, roof);
            core.Throw(Flat(turn + 0.4f) * 3f + Vector3.up, 0.2f, 0.7f);

            // the ball: thrown out of the open side, leaning away from the drum
            var main = cards.Ball(Next() < 0.5f ? LR2BlastSheets.FuelA : LR2BlastSheets.FuelB, foot + Flat(turn) * 0.2f, 0.015f, 1.18f * root, 1f, gain, roof);
            main.Throw(Flat(turn) * (3.4f * root) + Vector3.up * 0.3f, 0.38f, 0.55f);
            main.rise = 0.2f; main.speed = 0.8f; main.life = main.sheet.Seconds / 0.8f;
            cards.Lamp(main, (indoors ? 160000f : 1100000f) * k, 36f);
            // a second one, smaller and a moment later, low to the other side
            var low = cards.Ball(LR2BlastSheets.FuelB, foot, 0.05f, 0.74f * root, 1.15f, gain * 0.9f, roof);
            low.Throw(Flat(turn + R(2.3f, 2.9f)) * (6.2f * root), 0.33f, 1.25f);
            low.wideK = 1.15f; low.highK = 0.82f; low.rise = 0.1f; low.speed = 0.95f; low.life = low.sheet.Seconds / 0.95f;
            // a third, small, shot up and aside, still young when the others turn black
            var high = cards.Ball(LR2BlastSheets.FuelA, foot + Vector3.up * 0.9f, 0.14f, 0.58f * root, 1.25f, gain, roof);
            high.Throw(Flat(turn - R(1f, 1.8f)) * (3.5f * root) + Vector3.up * (7f * root), 0.3f, 0.8f);
            high.rise = 0.8f;

            // fire that rolls low along the floor, three ways, not evenly
            for (int i = 0; i < 3; i++)
            {
                float a = turn + (i == 0 ? R(-0.6f, 0.2f) : i == 1 ? R(1.3f, 2f) : R(3.6f, 4.6f));
                var roll = cards.Ball(i == 1 ? LR2BlastSheets.FuelA : LR2BlastSheets.FuelB, foot + Flat(a) * 0.4f + Vector3.down * 0.15f, R(0.02f, 0.08f), R(0.46f, 0.66f) * root, R(1f, 1.3f), gain, roof);
                roll.Throw(Flat(a) * (R(5.5f, 9f) * root), 0.3f, 0f);
                roll.wideK = R(0.9f, 1.05f); roll.highK = R(0.76f, 0.92f); roll.erodeTo = 0.5f;
            }

            // under a ceiling the fire strikes it and rolls outward along it
            if (indoors)
                for (int i = 0; i < 7; i++)
                {
                    float a = turn + (i + R(-0.35f, 0.35f)) / 7f * Mathf.PI * 2f, big = R(0.42f, 0.62f) * root;
                    var roll = cards.Ball(i % 2 == 0 ? LR2BlastSheets.FuelA : LR2BlastSheets.FuelB, new Vector3(foot.x, roof - 1.3f, foot.z) + Flat(a) * 0.5f, R(0.05f, 0.16f), big, R(0.85f, 1.05f), gain, roof);
                    roll.Throw(Flat(a) * (R(4f, 8.5f) * root), 0.55f, 0f);
                    roll.Centred(a < turn + Mathf.PI ? R(0.8f, 1.5f) : -R(0.8f, 1.5f));
                    roll.highK = 0.9f; roll.wideK = 0.95f; roll.erodeTo = 0.5f;
                }

            // burning liquid flung out in tongues
            for (int i = 0; i < 5; i++)
            {
                float a = turn + (i < 3 ? R(-1.2f, 1.2f) : R(2f, 4.3f));
                Vector3 way = (Flat(a) + Vector3.up * (i % 3 == 0 ? R(1.1f, 2.4f) : R(0.1f, 0.8f))).normalized;
                if (indoors) way.y = Mathf.Min(way.y, 0.35f);
                cards.Jet(foot + Vector3.up * (0.45f * k) + way * 0.3f, way.normalized, R(1.8f, 3.6f) * root, R(0.4f, 0.7f) * root, R(0f, 0.07f), R(0.3f, 0.62f), gain);
            }

            // the black column: out of the ball, rising, sheared and thinned by the wind
            cards.Column(foot + Vector3.up * 0.1f, 0.6f, 5.2f * root, 11f, wind, roof, indoors ? 11000f : 130000f);
        }

        /// <summary>A grenade has no fuel: a flash of two or three frames, then dirt and dust thrown hard to some sides.</summary>
        private static void SimFrag(Vector3 foot)
        {
            if (s_noCards) return;
            float roof = Ceiling(foot);
            var cards = TheCards();
            cards.NewGroup();
            var flash = cards.Ball(LR2BlastSheets.Burst, foot + Vector3.up * 0.1f, 0f, 1.15f, 3f, roof < 1e3f ? 0.6f : 1.1f, roof);
            flash.life = 0.075f; flash.first = 3f; flash.albedo = new Color(0.05f, 0.045f, 0.04f);
            float turn = Next() * Mathf.PI * 2f;
            // earth and dust: one big head off to a side, one shot up, small ones low and wide apart; none the mirror of another
            float wind = 0.35f + LR2.World.WeatherSystem.Wind * 0.9f;
            // under a roof the heads are lower: two more fill the room
            for (int i = 0; i < (NearEase && roof < 1e3f ? 6 : 4); i++)
            {
                float a = turn + (i == 0 ? 0f : i == 1 ? R(0.5f, 1.3f) : i == 2 ? R(2.2f, 3f) : i == 3 ? R(4f, 5f) : i == 4 ? R(1.6f, 2f) : R(5.2f, 5.8f)), up = i == 1 ? R(6f, 9f) : i == 0 ? R(0.8f, 2.2f) : R(0.1f, 0.7f);
                var dirt = cards.Ball(i % 2 == 0 || (i == 1 && NearEase && roof < 1e3f) ? LR2BlastSheets.FuelB : i == 1 && NearEase ? LR2BlastSheets.FuelA : LR2BlastSheets.Burst, foot + Vector3.down * 0.12f + Flat(a) * 0.2f, 0.012f + i * R(0.004f, 0.02f),
                    i == 0 ? R(1.5f, 1.8f) : i == 1 ? R(1f, 1.3f) : R(0.9f, 1.25f), 1f, 0f, roof);
                bool fuel = dirt.sheet != LR2BlastSheets.Burst;      // the sheet of the burst is one smooth pale balloon when it is large
                // the late, dark pictures of the fuel ball are a folded cloud already
                dirt.speed = fuel ? 0.55f : 0.34f; dirt.first = fuel ? R(30f, 38f) : R(4f, 8f); dirt.life = R(0.9f, 1.8f);
                if (fuel) dirt.scale *= 0.42f;
                dirt.albedo = i == 1 ? new Color(0.13f, 0.105f, 0.08f) : new Color(0.095f, 0.07f, 0.048f);
                dirt.Throw(Flat(a) * (i == 0 ? R(3f, 6f) : i == 1 ? R(1f, 2.5f) : R(5f, 7.5f)) + Vector3.up * up, 0.24f, i == 0 ? 0.45f : i == 1 ? 0.3f : 0f);
                // the two small ones stay low by the floor, never a loose round puff in the air
                dirt.highK = i == 1 ? 1.2f : i == 0 ? R(0.75f, 0.95f) : R(0.65f, 0.75f); dirt.wideK = i == 1 ? 0.75f : i == 0 ? R(0.95f, 1.15f) : R(1.05f, 1.2f);
                dirt.erodeFrom = 0.02f; dirt.erodeTo = i < 2 ? 0.68f : 0.8f; dirt.thin = i < 2 ? 0.93f : 0.8f;
                // B423: close to the eye the cloud is gone sooner and is brown earth, not soot
                // the heads stand and roll for some two seconds, turning over slowly as they drift off with the wind
                if (NearEase)
                {
                    dirt.life = (i < 2 ? R(2.4f, 3f) : R(1.7f, 2.3f)) * (1f - 0.3f * s_thin);
                    if (roof < 1e3f)
                    {
                        dirt.velocity.y *= 0.2f;      // no room to go up: it rolls out instead of lying in layers under the ceiling
                        // the tall fountain shrunk to the room was a small tree with crown and stem: there it is a broad head like the others
                        if (i == 1) { dirt.scale *= 1.35f; dirt.wideK = 1.2f; dirt.highK = 0.85f; dirt.albedo = new Color(0.105f, 0.08f, 0.056f); }
                    }
                    else if (i == 1) { dirt.scale *= 1.7f; dirt.velocity.y *= 0.4f; dirt.highK = 1.35f; dirt.wideK = 0.85f; }      // the one shot up is the height of the cloud; its foot stays in the others
                    dirt.speed = fuel ? 0.42f : 0.3f; dirt.wind = wind * (i == 1 ? 1.3f : 0.8f); dirt.rise = i == 1 ? 0.2f : i == 0 ? 0.1f : 0f;
                    dirt.erodeTo = i < 2 ? 0.6f : 0.72f; dirt.clear = 2f;
                }
                dirt.albedo *= 1f + (1.4f + 1.5f * s_dark) * s_lift;
                dirt.embers = NearEase ? 2600f + 6500f * s_dark : 0f; dirt.gloom = s_dark;
                dirt.thin *= 1f - 0.3f * s_thin;
                if (s_dark > 0f)
                {
                    // paler than by day, or its shaded side is a black hole in the picture; and brown
                    float even = 1f + (i == 1 ? 0.15f : 1f) * s_dark;
                    dirt.albedo = new Color(dirt.albedo.r * even, dirt.albedo.g * even * (1f - 0.08f * s_dark), dirt.albedo.b * even * (1f - 0.2f * s_dark));
                }
                // in the sun it is dark enough by itself being earth: browner, thinner, and in the shade of a wall without the sun
                float tone = (roof < 1e3f ? 1f : fuel ? 0.85f : i == 1 ? 0.64f : 0.7f) * R(0.85f, 1.1f);      // the sheet of the burst has brighter rims
                dirt.albedo = Color.Lerp(dirt.albedo, new Color(dirt.albedo.r * tone, dirt.albedo.g * ((fuel ? 0.83f : 0.87f) * tone), dirt.albedo.b * ((fuel ? 0.62f : 0.67f) * tone)), s_sunny);
                dirt.albedo *= 1f + 0.9f * s_shade;
                dirt.sun = s_sunned; dirt.folds = 0.35f * s_sunny - (fuel ? 0.5f : 0.8f) * s_dark;      // dark hollows, only the rims in the sun
            }
        }

        /// <summary>Burning liquid at a spot: a standing flame of the pool sheet.</summary>
        private static void SimPool(Vector3 at, float seconds, float wide)
        {
            if (!SimReady) return;
            TheCards().Pool(at, seconds, wide);
        }

        /// <summary>A new drum: what burns on the floor from now on is one liquid.</summary>
        private static void PuddleStart() { if (SimReady) s_cards.NewPuddle(); }

        /// <summary>Burning liquid lies here; spots near each other run into one another.</summary>
        private static void PuddleSpot(Vector3 at, float radius, float seconds) { if (s_cards != null) s_cards.Spot(at, radius, seconds); }

        /// <summary>B440: Emits one card from the existing LR2/FireSheet system for a great explosion (0=Burst, 1=FuelA, 2=FuelB, 3=Column, 4=Pool).</summary>
        internal static bool EmitGreatCard(int kind, Vector3 foot, float delay, float scale, float life, float wind, float gain, Vector3 vel, float drag, Color albedo, float rise, float wideK = 1f, float highK = 1f)
        {
            if (!Enabled || !Grit || !Ensure() || !SimReady) return false;
            var cards = TheCards();
            float roof = 1e4f;      // it tears any roof away; its own hull above it is none either
            if (kind == 3)
            {
                cards.Column(foot, delay, scale, life, wind, roof, gain);
                return true;
            }
            if (kind == 4)
            {
                cards.Pool(foot, life, scale);
                return true;
            }
            var sheet = kind == 0 ? LR2BlastSheets.Burst : kind == 1 ? LR2BlastSheets.FuelA : LR2BlastSheets.FuelB;
            var c = cards.Ball(sheet, foot, delay, scale, 1f, gain, roof);
            c.life = Mathf.Max(0.2f, life);
            c.speed = Mathf.Max(0.05f, sheet.Seconds / c.life);
            c.velocity = vel;
            c.drag = Mathf.Max(0.1f, drag);
            c.lean = vel.sqrMagnitude > 1e-4f ? vel.normalized : Vector3.up;
            c.tilt = vel.sqrMagnitude > 1e-4f ? 0.25f : 0f;
            c.albedo = albedo;
            c.rise = rise;
            c.wind = wind;
            c.wideK = wideK;
            c.highK = highK;
            c.erodeFrom = 0.02f;
            c.erodeTo = 0.48f;
            return true;
        }

        /// <summary>B440: Emits a dust puff directly into the existing baked blast ring system.</summary>
        internal static void EmitGreatDust(Vector3 at, Vector3 vel, float life, float size, Color color, bool ring = true)
        {
            if (!Enabled || !Grit || !Ensure()) return;
            var show = TheShow();
            show.Ready();
            Send(ring ? show.Ring : show.Smoke, at, vel, life, size, color, R(0f, 6.28f));
        }

        /// <summary>B440: Emits a hot spark/ember directly into the existing blast sparks system.</summary>
        internal static void EmitGreatSpark(Vector3 at, Vector3 vel, float life, float size, Color color)
        {
            if (!Enabled || !Grit || !Ensure()) return;
            var show = TheShow();
            show.Ready();
            Send(show.Sparks, at, vel, life, size, color);
        }

        // ------------------------------------------------------------------------------------------------ the cards

        [DefaultExecutionOrder(10000)]
        private sealed class Cards : MonoBehaviour
        {
            private const int Most = 84, Made = 36, Across = 7, Up = 10, Points = Across * Up;
            private enum Kind : byte { Ball, Column, Pool, Jet }

            public sealed class Card
            {
                public bool live, mirror, shown, centred;
                internal byte kind;
                public LR2BlastSheets.Sheet sheet;
                public Vector3 foot, velocity, lean;
                public float born, life, scale, speed, first, gain, roof, rise, phase, wind, distance, thin, drag, tilt, spin, wideK, highK, erodeFrom, erodeTo, seed, sun, folds, clear, embers, gloom;
                public int group;
                public Color albedo;
                internal GameObject go;
                internal MeshRenderer renderer;
                internal Mesh mesh;
                internal Material material;
                internal Light light;
                internal float lumens;
                internal readonly Vector3[] at = new Vector3[Points];
                internal readonly Vector2[] uv = new Vector2[Points];
                internal readonly Color[] colour = new Color[Points];

                /// <summary>Thrown with this velocity, slowed within <paramref name="time"/> seconds; its top leans that way.</summary>
                public void Throw(Vector3 v, float time, float leaning) { velocity = v; drag = time; lean = v.normalized; tilt = leaning; }
                /// <summary>Turns about its middle, not about its foot: a roll along a ceiling.</summary>
                public void Centred(float turning) { centred = true; spin = turning; }
            }

            /// <summary>The two fires that light the smoke of one blast: the ball and what burns at its foot.</summary>
            private struct Glows { public Vector4 ballAt, footAt; public Vector3 ball, foot; }

            private readonly Card[] _cards = new Card[Most];
            private readonly Card[] _order = new Card[Most];
            private readonly Glows[] _groups = new Glows[4];
            private int _group;
            private Shader _shader;
            private float _gain = 1f, _lampGain = 1f;
            private bool _holding;

            private static readonly int PlusId = Shader.PropertyToID("_Plus"), MinusId = Shader.PropertyToID("_Minus"), GlowId = Shader.PropertyToID("_Glow"),
                MoveId = Shader.PropertyToID("_Move"), DetailId = Shader.PropertyToID("_Detail"), CellAId = Shader.PropertyToID("_CellA"), CellBId = Shader.PropertyToID("_CellB"),
                StepId = Shader.PropertyToID("_Step"), RightId = Shader.PropertyToID("_AxisR"), UpId = Shader.PropertyToID("_AxisU"), FrontId = Shader.PropertyToID("_AxisF"),
                AlbedoId = Shader.PropertyToID("_Albedo"), FireId = Shader.PropertyToID("_FireTint"), ShapeId = Shader.PropertyToID("_Shape"), LookId = Shader.PropertyToID("_Look"),
                LampAId = Shader.PropertyToID("_LampA"), LampAColorId = Shader.PropertyToID("_LampAColor"), LampBId = Shader.PropertyToID("_LampB"), LampBColorId = Shader.PropertyToID("_LampBColor"),
                FadeId = Shader.PropertyToID("_Fade"), ExtraId = Shader.PropertyToID("_Extra"), HistoryId = Shader.PropertyToID("_NoHistory");

            private sealed class Puddled
            {
                public GameObject go;
                public MeshRenderer renderer;
                public Mesh mesh;
                public Material material;
                public MaterialPropertyBlock block;
                public readonly Vector4[] spots = new Vector4[16], drawn = new Vector4[16];
                public readonly float[] born = new float[16], seconds = new float[16];
                public int count;
                public float floor, seed;
                public bool live;
            }

            private readonly Puddled[] _puddles = new Puddled[4];
            private int _puddle = -1;
            private static readonly int SpotsId = Shader.PropertyToID("_LR2Spots"), SpotCountId = Shader.PropertyToID("_LR2SpotCount"), PuddleId = Shader.PropertyToID("_Puddle");

            public void NewPuddle()
            {
                _puddle = (_puddle + 1) % _puddles.Length;
                var p = _puddles[_puddle];
                if (p == null)
                {
                    p = _puddles[_puddle] = new Puddled { go = new GameObject("Blast puddle"), block = new MaterialPropertyBlock() };
                    p.go.transform.SetParent(transform, false);
                    p.mesh = new Mesh { name = "LR2 blast puddle", hideFlags = HideFlags.DontSave };
                    p.mesh.MarkDynamic();
                    p.mesh.vertices = new Vector3[4];
                    p.mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
                    p.mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
                    p.mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
                    p.go.AddComponent<MeshFilter>().sharedMesh = p.mesh;
                    p.renderer = p.go.AddComponent<MeshRenderer>();
                    p.renderer.shadowCastingMode = ShadowCastingMode.Off;
                    p.renderer.receiveShadows = false;
                    p.renderer.lightProbeUsage = LightProbeUsage.Off;
                    p.renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                    p.renderer.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                    p.material = new Material(_shader) { name = "LR2 blast puddle", hideFlags = HideFlags.DontSave, renderQueue = (int)RenderQueue.Transparent + 11 };
                    p.material.SetTexture(DetailId, LR2BlastSheets.Detail);
                    p.material.SetFloat(PuddleId, 1f);
                    p.renderer.sharedMaterial = p.material;
                }
                p.count = 0; p.live = false; p.seed = Next() * 7f;
                p.renderer.enabled = false;
            }

            public void Spot(Vector3 at, float radius, float seconds)
            {
                if (_puddle < 0) return;
                var p = _puddles[_puddle];
                if (p.count == 0) p.floor = at.y;
                else if (Mathf.Abs(at.y - p.floor) > 0.1f) return;      // on a step or a box: not the same pool
                if (p.count >= p.spots.Length) return;
                p.spots[p.count] = new Vector4(at.x, at.z, radius, 1f);
                p.born[p.count] = Time.time; p.seconds[p.count] = seconds;
                p.count++; p.live = true;
            }

            private void Puddles(float now)
            {
                foreach (var p in _puddles)
                {
                    if (p == null || !p.live) continue;
                    float x0 = 1e9f, x1 = -1e9f, z0 = 1e9f, z1 = -1e9f;
                    bool any = false;
                    for (int i = 0; i < p.spots.Length; i++)
                    {
                        var s = p.spots[i];
                        float age = i < p.count ? now - p.born[i] : 0f, left = i < p.count ? 1f - age / p.seconds[i] : 0f;
                        if (left <= 0f) { p.drawn[i] = Vector4.zero; continue; }
                        any = true;
                        // it spreads in the first moment and draws back as it burns out
                        float r = s.z * (0.45f + 0.75f * Smooth(0f, 0.45f, age)) * (0.55f + 0.45f * Mathf.Sqrt(left));
                        p.drawn[i] = new Vector4(s.x, s.y, r, Smooth(0f, 0.35f, left));
                        x0 = Mathf.Min(x0, s.x - r * 1.9f); x1 = Mathf.Max(x1, s.x + r * 1.9f);
                        z0 = Mathf.Min(z0, s.y - r * 1.9f); z1 = Mathf.Max(z1, s.y + r * 1.9f);
                    }
                    if (!any) { p.live = false; p.renderer.enabled = false; continue; }
                    float y = p.floor + 0.02f;
                    var v = _quad;
                    v[0] = new Vector3(x0, y, z0); v[1] = new Vector3(x1, y, z0); v[2] = new Vector3(x0, y, z1); v[3] = new Vector3(x1, y, z1);
                    p.mesh.SetVertices(v);
                    p.mesh.bounds = new Bounds(new Vector3((x0 + x1) * 0.5f, y, (z0 + z1) * 0.5f), new Vector3(x1 - x0, 0.1f, z1 - z0));
                    p.block.SetVectorArray(SpotsId, p.drawn);
                    p.block.SetFloat(SpotCountId, p.spots.Length);
                    p.renderer.SetPropertyBlock(p.block);
                    float flicker = 0.85f + 0.1f * Mathf.Sin(now * 19f + p.seed) + 0.05f * Mathf.Sin(now * 47f);
                    p.material.SetVector(FireId, new Vector4(1.5f * flicker * _gain, 0.78f * flicker * _gain, 0.3f * flicker * _gain, 0f));
                    p.material.SetVector(FadeId, new Vector4(0f, 0f, now + p.seed, 0f));
                    p.renderer.enabled = true;
                }
            }

            private readonly Vector3[] _quad = new Vector3[4];

            public void Build(Shader shader)
            {
                _shader = shader;
                _gain = LR2RunFlags.Number("-lr2SimGain", 1f);
                _lampGain = LR2RunFlags.Number("-lr2SimLamp", 0.35f);
            }

            /// <summary>Makes some of the cards a blast uses ahead of it. True while there are more to make.</summary>
            public bool Prepare(int most)
            {
                for (int i = 0; i < Made && most > 0; i++)
                    if (_cards[i] == null) { _cards[i] = Make(i); most--; }
                if (most > 0 && _puddle < 0) { for (int i = 0; i < _puddles.Length; i++) NewPuddle(); _puddle = -1; }
                return most <= 0;
            }

            /// <summary>Each kind of card once, too small to be seen.</summary>
            public void Draw(Vector3 at)
            {
                var ball = Ball(LR2BlastSheets.FuelA, at, 0f, 1e-6f, 1f, 0f, 1e4f);
                ball.life = 0.05f; ball.albedo = Color.clear;
            }

            public void NewGroup() { _group = (_group + 1) % _groups.Length; _groups[_group] = default; }

            private Card Make(int i)
            {
                var c = new Card();
                c.go = new GameObject("Blast card " + i);
                c.go.transform.SetParent(transform, false);
                c.mesh = new Mesh { name = "LR2 blast card", hideFlags = HideFlags.DontSave };
                c.mesh.MarkDynamic();
                var tri = new int[(Across - 1) * (Up - 1) * 6];
                int n = 0;
                for (int y = 0; y < Up - 1; y++)
                for (int x = 0; x < Across - 1; x++)
                {
                    int a = y * Across + x, b = a + Across;
                    tri[n++] = a; tri[n++] = b; tri[n++] = a + 1; tri[n++] = a + 1; tri[n++] = b; tri[n++] = b + 1;
                }
                c.mesh.vertices = c.at;
                c.mesh.triangles = tri;
                c.go.AddComponent<MeshFilter>().sharedMesh = c.mesh;
                c.renderer = c.go.AddComponent<MeshRenderer>();
                c.renderer.shadowCastingMode = ShadowCastingMode.Off;
                c.renderer.receiveShadows = false;
                c.renderer.lightProbeUsage = LightProbeUsage.Off;
                c.renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                c.renderer.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                c.material = new Material(_shader) { name = "LR2 blast card", hideFlags = HideFlags.DontSave };
                c.material.SetTexture(DetailId, LR2BlastSheets.Detail);
                c.renderer.sharedMaterial = c.material;
                c.renderer.enabled = false;
                return c;
            }

            private Card Take(LR2BlastSheets.Sheet s, Kind kind)
            {
                int free = -1, oldest = 0;
                for (int i = 0; i < Most; i++)
                {
                    if (_cards[i] == null) { _cards[i] = Make(i); free = i; break; }
                    if (!_cards[i].live) { free = i; break; }
                    if (_cards[i].born < _cards[oldest].born) oldest = i;
                }
                var c = _cards[free < 0 ? oldest : free];
                if (c.light != null) c.light.enabled = false;
                c.lumens = 0f; c.live = true; c.born = Time.time; c.rise = 0f; c.wind = 0f; c.phase = 0f; c.mirror = false; c.roof = 1e4f; c.speed = 1f; c.first = 2f;
                c.velocity = Vector3.zero; c.lean = Vector3.up; c.drag = 0.3f; c.tilt = 0f; c.spin = 0f; c.centred = false; c.wideK = c.highK = 1f; c.thin = 1f;
                c.sun = 1f; c.folds = 0f; c.clear = c.embers = c.gloom = 0f; c.erodeFrom = 0.03f; c.erodeTo = 0.3f; c.gain = 1f; c.group = _group; c.kind = (byte)kind; c.sheet = s; c.seed = Next() * 7f;
                c.albedo = new Color(0.052f, 0.048f, 0.045f);
                c.material.SetTexture(PlusId, s.Plus);
                c.material.SetTexture(MinusId, s.Minus != null ? s.Minus : (Texture)Texture2D.blackTexture);
                c.material.SetTexture(GlowId, s.Glow != null ? s.Glow : (Texture)Texture2D.blackTexture);
                c.material.SetTexture(MoveId, s.Move);
                // what changes fast is drawn without the history of the frames before it: no smear
                c.material.SetFloat(HistoryId, kind == Kind.Column || kind == Kind.Pool ? 0f : 2f);
                return c;
            }

            public Card Ball(LR2BlastSheets.Sheet s, Vector3 foot, float delay, float scale, float speed, float gain, float roof)
            {
                var c = Take(s, Kind.Ball);
                c.foot = foot; c.born = Time.time + delay; c.scale = scale; c.speed = speed; c.gain = gain;
                c.life = s.Seconds / speed; c.roof = roof; c.mirror = Next() < 0.5f;
                return c;
            }

            public void Column(Vector3 foot, float delay, float wide, float life, float wind, float roof, float lumens)
            {
                var s = LR2BlastSheets.Column;
                var c = Take(s, Kind.Column);
                c.foot = foot; c.born = Time.time + delay; c.scale = wide / s.Width[0]; c.speed = 1.6f; c.albedo = new Color(0.075f, 0.07f, 0.066f);
                c.life = life; c.roof = roof; c.phase = Next() * s.Frames; c.wind = wind;
                // the burning fuel under it, as a lamp: the smoke is lit from below by it, and the ground and walls with it
                Lamp(c, lumens, 20f);
            }

            public void Pool(Vector3 at, float seconds, float wide)
            {
                var s = LR2BlastSheets.Pool;
                var c = Take(s, Kind.Pool);
                c.foot = at; c.scale = wide / s.Width[0]; c.speed = R(0.9f, 1.15f); c.life = seconds; c.phase = Next() * s.Frames; c.mirror = Next() < 0.5f;
                c.albedo = new Color(0.05f, 0.045f, 0.04f);
            }

            public void Jet(Vector3 from, Vector3 way, float length, float wide, float delay, float life, float gain)
            {
                var s = LR2BlastSheets.Burst;
                var c = Take(s, Kind.Jet);
                c.foot = from; c.lean = way; c.highK = length; c.wideK = wide; c.born = Time.time + delay; c.life = life; c.gain = gain;
                c.speed = 1f; c.phase = R(3f, 9f); c.mirror = Next() < 0.5f; c.albedo = new Color(0.05f, 0.045f, 0.04f);
            }

            public void Lamp(Card c, float lumens, float range)
            {
                if (c.light == null)
                {
                    var go = new GameObject("Blast card light");
                    go.transform.SetParent(transform, false);
                    c.light = go.AddComponent<Light>();
                    c.light.type = LightType.Point; c.light.shadows = LightShadows.None; c.light.lightUnit = LightUnit.Lumen;
                    if (!go.TryGetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>(out _)) go.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
                    LR2DustLights.Own(c.light);      // and the dust near by is lit by it
                }
                c.lumens = lumens; c.light.range = range; c.light.intensity = 0f; c.light.enabled = true;
            }

            private Camera _shapedFor;

            private void OnEnable()
            {
                Application.onBeforeRender += Draw;
                if (LR2.Core.LR2Tweaks.On("CardsPerCamera")) RenderPipelineManager.beginCameraRendering += FaceCamera;
            }

            private void OnDisable()
            {
                Application.onBeforeRender -= Draw;
                RenderPipelineManager.beginCameraRendering -= FaceCamera;
                if (_holding) { _holding = false; LR2DustLights.Release(); }
            }

            private void OnDestroy()
            {
                foreach (var c in _cards)
                {
                    if (c == null) continue;
                    Destroy(c.mesh); Destroy(c.material);
                }
                foreach (var p in _puddles)
                    if (p != null) { Destroy(p.mesh); Destroy(p.material); }
                if (s_cards == this) s_cards = null;
            }

            private void Draw()
            {
                var cam = Camera.main;
                if (cam == null) return;
                _shapedFor = cam;
                Vector3 eye = cam.transform.position;
                float now = Time.time;
                int n = 0;
                bool lit = false;
                Vector3 under = default;
                for (int i = 0; i < Most; i++)
                {
                    var c = _cards[i];
                    if (c == null || !c.live) continue;
                    float t = now - c.born;
                    if (t >= c.life) { c.live = false; Hide(c); continue; }
                    if (t < 0f) { Hide(c); continue; }
                    Shape(c, t, eye);
                    if (c.light != null && c.light.enabled) { lit = true; under = c.foot; }
                    // the far ones first
                    int at = n++;
                    while (at > 0 && _order[at - 1].distance < c.distance) { _order[at] = _order[at - 1]; at--; }
                    _order[at] = c;
                }
                Puddles(now);
                // the fires light the smoke and dust of the others too (LR2DustLights hands the lamps to their shaders)
                if (lit) { LR2DustLights.Hold(under); _holding = true; }
                else if (_holding) { _holding = false; LR2DustLights.Release(); }
                for (int i = 0; i < n; i++)
                {
                    int queue = (int)RenderQueue.Transparent + 13 + Mathf.Min(i, 25);
                    var c = _order[i];
                    if (c.material.renderQueue != queue) c.material.renderQueue = queue;
                }
            }

            /// <summary>The cards were turned once a frame to the main camera: a second view (side by side, a scope) saw them
            /// aslant. Turned again for each game camera that draws after another one.</summary>
            private void FaceCamera(ScriptableRenderContext context, Camera cam)
            {
                if (cam == _shapedFor || cam.cameraType != CameraType.Game) return;
                _shapedFor = cam;
                Vector3 eye = cam.transform.position;
                float now = Time.time;
                for (int i = 0; i < Most; i++)
                {
                    var c = _cards[i];
                    if (c == null || !c.live || !c.shown) continue;
                    float t = now - c.born;
                    if (t >= 0f && t < c.life) Shape(c, t, eye);
                }
            }

            private static void Hide(Card c)
            {
                if (c.shown) { c.renderer.enabled = false; c.shown = false; }
                if (c.light != null && (!c.live || c.lumens > 0f)) c.light.enabled = false;
            }

            private static float Smooth(float a, float b, float v)
            {
                float x = Mathf.Clamp01((v - a) / (b - a));
                return x * x * (3f - 2f * x);
            }

            private static Vector4 Cell(LR2BlastSheets.Sheet s, int frame)
            {
                int col = frame % s.Columns, row = frame / s.Columns;
                return new Vector4(col / (float)s.Columns, 1f - (row + 1f) / s.Rows, 1f / s.Columns, 1f / s.Rows);
            }

            private void Shape(Card c, float t, Vector3 eye)
            {
                var s = c.sheet;
                var kind = (Kind)c.kind;
                // the pictures
                float fps = s.Frames / s.Seconds, place, u0 = t / c.life;
                int a, b;
                if (kind == Kind.Ball)
                {
                    // the first pictures are a grainy ball: the flash covers that moment, so it starts some on
                    place = Mathf.Min(c.first + t * c.speed * fps, s.Frames - 1.001f);
                    a = (int)place; b = a + 1;
                }
                else if (kind == Kind.Jet)
                {
                    place = Mathf.Min(c.phase + u0 * 20f, s.Frames - 1.001f);
                    a = (int)place; b = a + 1;
                }
                else
                {
                    place = c.phase + t * c.speed * fps;
                    a = (int)place % s.Frames; b = (a + 1) % s.Frames;
                }
                float f = place - (int)place;
                float wide = Mathf.Lerp(s.Width[a], s.Width[b], f) * c.scale, high = Mathf.Lerp(s.Height[a], s.Height[b], f) * c.scale;

                Vector3 flat = eye - c.foot; flat.y = 0f;
                float far = flat.magnitude;
                bool roofed = c.roof < 1e3f;
                float dark = 1f - Mathf.InverseLerp(6000f, 15000f, LR2ParticleLightSync.OpenLux);      // 0 in the golden sun, 1 in a storm
                float body = 1f, fire = 1f, erode = c.erodeFrom, footCut = 0f, sharpen = 0.8f, detail = 0.5f, tiles = 3f, warp = 0.012f;
                float contrast = 1.7f, soft = 0.45f, soot = 0f, fireContrast = 0.025f;
                Vector3 tint = new Vector3(1f, 0.76f, 0.46f);       // the grade turns a bright orange yellow: green and blue are held back
                Vector3 pivot = c.foot;
                float u = t / c.life;
                if (kind == Kind.Ball)
                {
                    pivot += c.velocity * (c.drag * (1f - Mathf.Exp(-t / c.drag)));
                    if (c.wind != 0f) pivot += new Vector3(0.85f, 0f, 0.5f) * (c.wind * t * t / (t + 0.6f));
                    pivot.y += c.rise * t * t * 0.7f + c.rise * t * 0.3f;
                    erode = Mathf.Lerp(c.erodeFrom, c.erodeTo, Smooth(0.2f, 1f, u));
                    body = c.thin * (1f - Smooth(0.7f, 1f, u));
                    // white-hot as it bursts out (not under a roof), then the orange folds; late folds still glow, petrol cools slowly
                    fire = (1f - Smooth(0.75f, 1f, u)) * (1f + 1.6f * Smooth(0.12f, 0.55f, u) + (roofed ? -0.45f : 1.2f) * Mathf.Exp(-t / 0.1f));
                    float burst = (1.75f - 0.65f * Mathf.Exp(-t / 0.07f)) * (1f - 0.12f * Smooth(0.3f, 1f, u));
                    wide *= burst * c.wideK; high *= burst * c.highK;
                    if (s == LR2BlastSheets.Burst)
                    {
                        // the punch of the first moment only: its later pictures lie as a flat dark veil over the ball
                        if (c.gain > 0f) body *= 1f - Smooth(0.25f, 0.65f, u);
                        fire *= 1f - Smooth(0.3f, 0.85f, u);
                    }
                    fire *= c.gain;
                    soot = 0.11f * (1f - Smooth(0.3f, 0.7f, u)) * c.gain;
                    detail = 0.55f; warp = 0.014f; tiles = Mathf.Clamp(wide * 0.45f, 1.5f, 3.8f);
                    if (c.gain <= 0f) { fire = 0f; contrast = 1.8f; tint = Vector3.zero; detail = 0.75f; wide *= 1f + 0.45f * u; high *= 1f + 0.2f * u; }
                    if (roofed && c.clear > 0f)
                    {
                        float room = Mathf.Max(1.4f, c.roof - pivot.y + 0.1f) * Mathf.Lerp(0.72f, 1.05f, Mathf.InverseLerp(0.65f, 1.2f, c.highK));      // each head another height
                        if (high > room) { wide *= room / high; high = room; }      // smaller, not pressed flat
                    }
                    // near the eye it clears early: the view is free again after about a second
                    float clear = Mathf.Clamp01((far - wide * 0.45f) / Mathf.Max(1f, wide * 0.55f));
                    if (c.clear > 0f) clear = Mathf.InverseLerp(1f, 2.6f, far);      // B423: the dirt of a grenade only at the very feet
                    float end = Mathf.Lerp(0.9f, c.life + 0.5f, clear);
                    float gone = 1f - Smooth(end - 0.55f, end, t);
                    // the fire goes before the smoke: a thin red glow alone would be magenta against the sky
                    body *= gone; fire *= gone * gone;
                }
                else if (kind == Kind.Column)
                {
                    float grown = 1f + t * 0.085f;
                    wide *= grown; high *= grown * Mathf.Lerp(0.5f, 1.15f, Smooth(0f, 3f, t));
                    body = Smooth(0f, 0.7f, t) * (1f - Smooth(c.life * 0.4f, c.life, t));
                    body *= Mathf.Lerp(0.3f, 1f, Smooth(2f, 6.5f, far));
                    erode = 0.02f + 0.3f * Smooth(c.life * 0.3f, c.life, t);
                    pivot.y += Mathf.Max(0f, t - 3.5f) * 0.4f;
                    // its foot stands in the fire: torn, never a straight cut
                    footCut = 0.14f; soft = 0.8f; fire = 0f; detail = 0.55f; tiles = 2f; warp = 0.007f; contrast = 1.9f; sharpen = 0.55f;
                }
                else if (kind == Kind.Pool)
                {
                    float left = 1f - u;
                    float size = 0.35f + 0.65f * Mathf.Sqrt(left);
                    wide *= size; high *= size * (0.9f + 0.1f * Mathf.Sin(t * 5.3f + c.phase));
                    body = Smooth(0f, 0.25f, t) * Smooth(0f, 0.25f, left);
                    fire = body * (0.9f + 0.1f * Mathf.Sin(t * 23f + c.phase * 3f)) * 0.55f;
                    footCut = 0.12f; soft = 0.2f; tiles = 2f; detail = 0.62f; warp = 0.028f;
                }
                else
                {
                    // a tongue of burning liquid: shoots out, stretches, breaks and is gone
                    float out_ = 1f - Mathf.Exp(-t / 0.09f);
                    float length = c.highK;
                    pivot += c.lean * (length * 0.75f * u) + Vector3.down * (2.2f * t * t);
                    high = length * (0.25f + 0.75f * out_) * (1f - 0.35f * u);
                    wide = c.wideK * (0.6f + 0.7f * u);
                    // fire with very little soot: a dense jet card stays behind as a black leaf shape when its fire is out
                    body = 0.5f * (1f - Smooth(0.2f, 0.7f, u));
                    fire = (1f - Smooth(0.45f, 0.95f, u)) * 0.9f * c.gain;
                    erode = 0.03f + 0.45f * u;
                    footCut = 0.22f; soft = 0.25f; tiles = 2.2f; detail = 0.85f; warp = 0.04f;
                }

                // turned to the eye; the column and the standing flames stay upright
                Vector3 pivotToEye = pivot + Vector3.up * (high * 0.35f) - eye;
                float distance = pivotToEye.magnitude;
                Vector3 view = pivotToEye / Mathf.Max(0.01f, distance);
                Vector3 right = Vector3.Cross(Vector3.up, view);
                right = right.sqrMagnitude > 1e-4f ? right.normalized : Vector3.right;
                Vector3 up = Vector3.Cross(view, right);
                bool mirror = c.mirror;
                float pivotV = s.PivotV;
                if (kind == Kind.Column)
                {
                    up = Vector3.Normalize(Vector3.Lerp(Vector3.up, up, 0.45f));
                    mirror = right.x * c.wind < 0f;       // the sheet leans to the right
                }
                else if (kind == Kind.Pool) up = Vector3.Normalize(Vector3.Lerp(Vector3.up, up, 0.45f));
                else if (kind == Kind.Jet)
                {
                    // along its way, as much of it as is seen
                    Vector3 seen = c.lean - view * Vector3.Dot(c.lean, view);
                    float share = seen.magnitude;
                    up = share > 0.05f ? seen / share : up;
                    high *= Mathf.Max(0.35f, share);
                    right = Vector3.Cross(up, view).normalized;
                    pivotV = 0.16f;
                }
                else if (c.centred)
                {
                    float turned = c.spin * c.drag * (1f - Mathf.Exp(-t / c.drag)) + c.seed;
                    up = up * Mathf.Cos(turned) + right * Mathf.Sin(turned);
                    right = Vector3.Cross(up, view);
                    pivotV = 0.42f;
                }
                else if (c.tilt > 0f)
                {
                    up = Vector3.Normalize(up + right * (Vector3.Dot(c.lean, right) * c.tilt));
                    right = Vector3.Cross(up, view);
                }
                float side = mirror ? 1f - s.PivotU : s.PivotU;
                Vector3 middle = pivot + up * ((0.5f - pivotV) * high) + right * ((0.5f - side) * wide);
                c.distance = (middle - eye).sqrMagnitude;

                // the wind takes the upper part of the column away and tears it
                Vector3 drift = Vector3.zero;
                if (kind == Kind.Column) drift = new Vector3(0.85f, 0f, 0.5f) * (c.wind * (0.12f + 0.012f * t));
                float press = c.roof - 0.25f;
                Vector3 min = middle, max = middle;
                for (int y = 0; y < Up; y++)
                for (int x = 0; x < Across; x++)
                {
                    float x01 = x / (Across - 1f), y01 = y / (Up - 1f);
                    float across = (x01 - 0.5f) * wide, extra = 0f, much = 1f;
                    Vector3 p;
                    if (kind == Kind.Column)
                    {
                        across *= Mathf.Lerp(0.8f, 1.35f, y01);
                        p = middle + right * across + up * ((y01 - 0.5f) * high) + drift * (Mathf.Pow(y01, 1.7f) * high * 0.45f);
                        extra = 0.4f * Smooth(0.5f, 1f, y01);
                        much = 1f - Smooth(0.82f, 1f, y01);
                    }
                    else p = middle + right * across + up * ((y01 - 0.5f) * high);
                    if (roofed && c.clear <= 0f)      // the dirt of a grenade is sized to the room already: pressed, all heads end in one flat line
                    {
                        // under a ceiling: what would pass through is pushed down softly, not stretched, and fades at the top
                        float knee = press - 1f;
                        if (p.y > knee) p.y = knee + 1.1f * (1f - Mathf.Exp(-(p.y - knee) / 1.4f));
                    }
                    min = Vector3.Min(min, p); max = Vector3.Max(max, p);
                    int i = y * Across + x;
                    c.at[i] = p;
                    c.uv[i] = new Vector2(mirror ? 1f - x01 : x01, y01);
                    // r: more erosion, g: fire, b: the map's lamps, a: how much is there
                    c.colour[i] = new Color(extra, 1f, kind == Kind.Column || c.gain <= 0f ? 1f : 0f, body * much);
                }
                c.mesh.SetVertices(c.at);
                c.mesh.SetUVs(0, c.uv);
                c.mesh.SetColors(c.colour);
                var bounds = new Bounds();
                bounds.SetMinMax(min, max);
                c.mesh.bounds = bounds;
                if (!c.shown) { c.renderer.enabled = true; c.shown = true; }

                // its own lamp
                ref var glows = ref _groups[c.group];
                if (c.light != null && c.lumens > 0f)
                {
                    if (kind == Kind.Column)
                    {
                        float much = Smooth(0f, 0.4f, t) * Mathf.Lerp(1f, 0.3f, Smooth(1.5f, 7f, t)) * (1f - Smooth(c.life * 0.55f, c.life, t));
                        c.light.enabled = much > 0.01f;
                        c.light.color = new Color(1f, 0.46f, 0.15f);
                        c.light.intensity = c.lumens * much * (0.82f + 0.11f * Mathf.Sin(t * 23f + c.phase) + 0.07f * Mathf.Sin(t * 57f));
                        Vector3 toEye = new Vector3(-view.x, 0f, -view.z).normalized;
                        c.light.transform.position = c.foot + Vector3.up * Mathf.Min(1.5f, Mathf.Max(0.8f, press - c.foot.y - 0.4f)) + toEye * 0.9f;
                        var at = c.light.transform.position;
                        glows.footAt = new Vector4(at.x, at.y, at.z, 20f);
                        Color col = c.light.color.linear * (c.light.intensity * _lampGain);
                        glows.foot = new Vector3(col.r, col.g, col.b);
                    }
                    else
                    {
                        Vector3 lamp = Vector3.Lerp(s.Lamp[a], s.Lamp[b], f);
                        float much = 0.21f * lamp.x + 0.72f * lamp.y + 0.07f * lamp.z;
                        if (much < 0.004f) { c.light.enabled = false; glows.ball = Vector3.zero; }
                        else
                        {
                            c.light.enabled = true;
                            c.light.color = Color.Lerp(new Color(1f, 0.52f, 0.2f), new Color(1f, 0.8f, 0.55f), Mathf.Clamp01(much * 2f - 0.8f));
                            c.light.intensity = c.lumens * Mathf.Sqrt(much) * fire * (0.9f + 0.1f * Mathf.Sin(t * 41f));
                            Vector3 where = pivot + Vector3.up * Mathf.Min(high * 0.35f, Mathf.Max(0.8f, press - pivot.y - 0.3f));
                            c.light.transform.position = where;
                            glows.ballAt = new Vector4(where.x, where.y, where.z, 36f);
                            Color col = c.light.color.linear * (c.light.intensity * _lampGain);
                            glows.ball = new Vector3(col.r, col.g, col.b);
                        }
                    }
                }

                var m = c.material;
                m.SetVector(CellAId, Cell(s, a));
                m.SetVector(CellBId, Cell(s, b));
                m.SetVector(StepId, new Vector4(f, s.Motion, s.Minus == null ? 1f : 0f, s.Glow == null || fire <= 0f ? 1f : 0f));
                m.SetVector(RightId, mirror ? -right : right);
                m.SetVector(UpId, up);
                m.SetVector(FrontId, -view);
                // under a dark sky soot of its true shade is a hole in the picture: greyer there, so that its folds show
                float shade = roofed ? 0.8f : 1f + (kind == Kind.Ball && c.gain <= 0f ? 0.1f : 0.5f) * dark;
                // under a dark sky the cloud is pale only while its embers glow; after that a pale one stood like a paper cut-out in the night
                float cool = c.gloom * Smooth(0.3f, 1.1f, t);
                shade *= 1f - 0.52f * cool;
                contrast += 0.75f * cool;
                m.SetVector(AlbedoId, new Vector4(c.albedo.r * shade, c.albedo.g * shade, c.albedo.b * shade, 1f));
                float power = s.Emission * (kind == Kind.Ball ? 1.45f : kind == Kind.Pool ? 0.6f : 1.1f) * fire * _gain;
                m.SetVector(FireId, new Vector4(tint.x * power, tint.y * power, tint.z * power, fireContrast));
                m.SetVector(ShapeId, new Vector4(erode, sharpen * (1f - 0.6f * cool), detail, tiles));
                float sun = roofed ? 0.05f : c.sun / Mathf.Max(0.3f, LR2ParticleLightSync.SunShare);
                m.SetVector(LookId, new Vector4(contrast + c.folds, sun, roofed ? (c.clear > 0f ? 1.5f : 0.7f) : 1.1f + 1.4f * dark, warp));
                // a fire does not light its own flames: only the soot after it, and more when the dark comes
                float lamps = kind == Kind.Ball ? Smooth(0.25f, 0.55f, u) * (roofed ? 0.02f : 0.55f + 0.45f * dark) : kind == Kind.Column ? (roofed ? 0.03f : 0.8f) : 0f;
                m.SetVector(LampAId, glows.ballAt);
                m.SetVector(LampAColorId, glows.ball * (kind == Kind.Ball ? lamps * 0.25f : lamps * 0.3f));
                if (c.embers > 0f)
                {
                    // the hot gas inside a grenade's cloud: it glows through the folds for the first half second
                    Vector3 heart = c.foot + Vector3.up * 0.7f - view * 0.5f;
                    m.SetVector(LampBId, new Vector4(heart.x, heart.y, heart.z, 9f));
                    m.SetVector(LampBColorId, new Vector3(1f, 0.42f, 0.13f) * (c.embers * Mathf.Exp(-t / 0.38f)));
                }
                else
                {
                    m.SetVector(LampBId, glows.footAt);
                    m.SetVector(LampBColorId, glows.foot * lamps);
                }
                m.SetVector(FadeId, new Vector4(soft, kind == Kind.Pool ? 0.3f : c.clear > 0f ? c.clear : 0.9f, t + c.seed * 3f, c.seed));
                m.SetVector(ExtraId, new Vector4(soot, footCut, 0f, kind == Kind.Pool ? 1f : 0f));
            }
        }
    }
}
