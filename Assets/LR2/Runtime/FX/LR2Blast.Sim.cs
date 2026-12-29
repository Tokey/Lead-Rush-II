using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// B420: the fire of a drum, of spilled liquid and the hot heart of a grenade from simulated sheets (<see cref="LR2BlastSheets"/>). A few
    /// large cards turned to the eye, each with two neighbouring pictures mixed, instead of hundreds of small flame cards: the smoke part is
    /// lit by sun, sky, lightning and flashes (LR2/ParticleLit), the fire is added over it (LR2/ParticleUnlit), so no pink rim comes on a blue
    /// sky. A card that would pass through a ceiling is bent under it and spreads. No new shader. <c>-lr2NoSimBlast</c> gives the look before.
    /// </summary>
    public static partial class LR2Blast
    {
        public static bool Sim => s_sim ??= !LR2RunFlags.HasFlag("-lr2NoSimBlast");
        private static bool? s_sim;
        private static Cards s_cards;

        private static Cards TheCards()
        {
            if (s_cards != null) return s_cards;
            Shader body = Shader.Find("LR2/ParticleLit"), fire = Shader.Find("LR2/ParticleUnlit");
            if (body == null || fire == null) return null;
            s_cards = s_root.AddComponent<Cards>();
            s_cards.Build(body, fire);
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

        /// <summary>The fireball of a drum or a gas bottle and the black column after it.</summary>
        private static void SimFuel(Vector3 foot, float k, float wind)
        {
            var cards = TheCards();
            float root = Mathf.Sqrt(k), roof = Ceiling(foot);
            bool indoors = roof < 1e3f;
            float gain = indoors ? 0.6f : 1f;
            float turn = Next() * Mathf.PI * 2f;
            Vector3 side = new Vector3(Mathf.Cos(turn), 0f, Mathf.Sin(turn));

            // the hard core of the first half second
            cards.Ball(LR2BlastSheets.Burst, foot + Vector3.up * 0.2f, 0f, 2.6f * root, 1.05f, gain, roof, 0f, false);
            // the ball itself, and two more beside it, later and smaller, so that it has depth when one walks round it
            var main = cards.Ball(LR2BlastSheets.FuelA, foot, 0.015f, 1.32f * root, 1f, gain, roof, 0.15f, Next() < 0.5f);
            cards.Lamp(main, (indoors ? 160000f : 1100000f) * k, 36f);
            cards.Ball(LR2BlastSheets.FuelB, foot + side * (1.6f * root) + Vector3.up * 0.1f, 0.05f, 0.85f * root, 1.05f, gain * 0.9f, roof, 0.5f, Next() < 0.5f);
            cards.Ball(Next() < 0.5f ? LR2BlastSheets.FuelB : LR2BlastSheets.FuelA, foot - side * (1.7f * root) + Vector3.up * 1.2f, 0.12f, 0.72f * root, 1.1f, gain * 0.85f, roof, 1.3f, Next() < 0.5f);
            // the black column: out of the ball, rising and thinning
            cards.Column(foot + Vector3.up * 0.4f, 0.65f, 5.6f * root, 11f, wind, roof);
        }

        /// <summary>The short hot heart of a grenade.</summary>
        private static void SimFrag(Vector3 foot)
        {
            float roof = Ceiling(foot);
            float gain = roof < 1e3f ? 0.5f : 0.95f;
            TheCards().Thin(TheCards().Ball(LR2BlastSheets.Burst, foot + Vector3.up * 0.05f, 0.012f, 1.75f, 0.8f, gain, roof, 0f, Next() < 0.5f), 0.18f);
        }

        /// <summary>Burning liquid at a spot: a standing flame of the pool sheet.</summary>
        private static void SimPool(Vector3 at, float seconds, float wide)
        {
            if (!SimReady) return;
            TheCards().Pool(at, seconds, wide);
        }

        // ------------------------------------------------------------------------------------------------ the cards

        [DefaultExecutionOrder(10000)]
        private sealed class Cards : MonoBehaviour
        {
            private const int Most = 40, Across = 7, Up = 9, Layer = Across * Up;
            private enum Kind : byte { Ball, Column, Pool }

            private sealed class Card
            {
                public bool live, mirror, shown;
                public Kind kind;
                public LR2BlastSheets.Sheet sheet;
                public Vector3 foot;
                public float born, life, scale, speed, gain, roof, rise, phase, wind, distance, thin, soot, lamps;
                public GameObject go;
                public MeshRenderer renderer;
                public Mesh mesh;
                public Material body, fire;
                public Light light;
                public float lumens;
                public readonly Vector3[] at = new Vector3[Layer * 4];
                public readonly Vector2[] uv = new Vector2[Layer * 4];
                public readonly Color[] colour = new Color[Layer * 4];
                public readonly Material[] pair = new Material[2];
            }

            private readonly Card[] _cards = new Card[Most];
            private readonly Card[] _order = new Card[Most];
            private Shader _body, _fire;
            private float _gain = 1f;
            private bool _holding;

            public void Build(Shader body, Shader fire)
            {
                _body = body; _fire = fire;
                _gain = LR2RunFlags.Number("-lr2SimGain", 1f);
            }

            private Card Make(int i)
            {
                var c = new Card();
                c.go = new GameObject("Blast card " + i);
                c.go.transform.SetParent(transform, false);
                c.mesh = new Mesh { name = "LR2 blast card", hideFlags = HideFlags.DontSave };
                c.mesh.MarkDynamic();
                var tri = new int[(Across - 1) * (Up - 1) * 6 * 2];
                c.mesh.vertices = c.at;
                c.mesh.subMeshCount = 2;
                for (int sub = 0; sub < 2; sub++)
                {
                    int n = 0;
                    for (int l = sub * 2; l < sub * 2 + 2; l++)
                    for (int y = 0; y < Up - 1; y++)
                    for (int x = 0; x < Across - 1; x++)
                    {
                        int a = l * Layer + y * Across + x, b = a + Across;
                        tri[n++] = a; tri[n++] = b; tri[n++] = a + 1; tri[n++] = a + 1; tri[n++] = b; tri[n++] = b + 1;
                    }
                    c.mesh.SetTriangles(tri, sub, false);
                }
                c.go.AddComponent<MeshFilter>().sharedMesh = c.mesh;
                c.renderer = c.go.AddComponent<MeshRenderer>();
                c.renderer.shadowCastingMode = ShadowCastingMode.Off;
                c.renderer.receiveShadows = false;
                c.renderer.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
                c.body = new Material(_body) { name = "LR2 blast card smoke", hideFlags = HideFlags.DontSave };
                c.body.SetFloat("_AlphaScale", 1f);
                c.body.SetFloat("_SoftFade", 0.45f);
                c.body.SetFloat("_NearFade", 0.9f);
                c.body.SetFloat("_LampScale", 0.7f);
                c.fire = new Material(_fire) { name = "LR2 blast card fire", hideFlags = HideFlags.DontSave };
                c.fire.SetFloat("_SrcBlend", (float)BlendMode.One);
                c.fire.SetFloat("_DstBlend", (float)BlendMode.One);
                c.fire.SetFloat("_SoftFade", 0.3f);
                c.pair[0] = c.body; c.pair[1] = c.fire;
                c.renderer.sharedMaterials = c.pair;
                c.renderer.enabled = false;
                return c;
            }

            private Card Take()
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
                c.lumens = 0f; c.live = true; c.born = Time.time; c.rise = 0f; c.wind = 0f; c.phase = 0f; c.mirror = false; c.roof = 1e4f; c.speed = 1f;
                return c;
            }

            private static void Dress(Card c, LR2BlastSheets.Sheet s, Color smoke, Color fire, float intensity, Texture2D light)
            {
                c.sheet = s;
                c.body.SetTexture("_MainTex", s.Body);
                c.soot = smoke.g;
                c.body.SetColor("_Color", smoke);
                c.lamps = 0.1f;
                c.fire.SetTexture("_MainTex", light != null ? (Texture)light : Texture2D.blackTexture);
                c.fire.SetColor("_Color", fire);
                c.fire.SetFloat("_Intensity", intensity);
            }

            /// <summary>Soot, a white-hot core and orange folds: the grade turns a bright orange yellow, so green and blue are held back.</summary>
            private static readonly Color Flame = new Color(1f, 0.76f, 0.46f, 1f);

            public object Ball(LR2BlastSheets.Sheet s, Vector3 foot, float delay, float scale, float speed, float gain, float roof, float rise, bool mirror)
            {
                var c = Take();
                float soot = s == LR2BlastSheets.Burst ? 0.19f : 0.17f;
                Dress(c, s, new Color(soot * 1.05f, soot, soot * 0.93f, 1f), Flame, s.Emission * (s == LR2BlastSheets.Burst ? 1.1f : 1.45f) * gain * _gain, s.Fire);
                c.kind = Kind.Ball; c.foot = foot; c.born = Time.time + delay; c.scale = scale; c.speed = speed; c.gain = gain;
                c.life = s.Seconds / speed; c.roof = roof; c.rise = rise; c.mirror = mirror; c.thin = 0.85f;
                return c;
            }

            public void Thin(object card, float smoke) => ((Card)card).thin = smoke;

            public void Column(Vector3 foot, float delay, float wide, float life, float wind, float roof)
            {
                var s = LR2BlastSheets.Column;
                var c = Take();
                Dress(c, s, new Color(0.215f, 0.205f, 0.195f, 1f), new Color(1f, 0.34f, 0.08f, 1f), 0.16f * _gain, s.Below);
                c.kind = Kind.Column; c.foot = foot; c.born = Time.time + delay; c.scale = wide / s.Width[0]; c.speed = 1.5f;
                c.life = life; c.roof = roof; c.phase = Next() * s.Frames; c.wind = wind; c.gain = 1f;
                // the burning fuel under it, as a lamp: the smoke is lit from below by it, and the ground and walls with it
                Lamp(c, roof < 1e3f ? 30000f : 130000f, 20f);
                c.lamps = 0.16f;
            }

            public void Pool(Vector3 at, float seconds, float wide)
            {
                var s = LR2BlastSheets.Pool;
                var c = Take();
                Dress(c, s, new Color(0.04f, 0.038f, 0.036f, 1f), Flame, s.Emission * 0.8f * _gain, s.Fire);
                c.kind = Kind.Pool; c.foot = at; c.scale = wide / s.Width[0]; c.speed = R(0.9f, 1.15f); c.life = seconds;
                c.phase = Next() * s.Frames; c.mirror = Next() < 0.5f; c.gain = 1f;
            }

            public void Lamp(object card, float lumens, float range)
            {
                var c = (Card)card;
                if (c.light == null)
                {
                    var go = new GameObject("Blast card light");
                    go.transform.SetParent(transform, false);
                    c.light = go.AddComponent<Light>();
                    c.light.type = LightType.Point; c.light.shadows = LightShadows.None; c.light.lightUnit = LightUnit.Lumen;
                    if (!go.TryGetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>(out _)) go.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
                    LR2.World.LR2DustLights.Own(c.light);      // and the smoke near by is lit by it
                }
                c.lumens = lumens; c.light.range = range; c.light.intensity = 0f; c.light.enabled = true;
            }

            private void OnEnable() => Application.onBeforeRender += Draw;
            private void OnDisable()
            {
                Application.onBeforeRender -= Draw;
                if (_holding) { _holding = false; LR2.World.LR2DustLights.Release(); }
            }

            private void OnDestroy()
            {
                foreach (var c in _cards)
                {
                    if (c == null) continue;
                    Destroy(c.mesh); Destroy(c.body); Destroy(c.fire);
                }
                if (s_cards == this) s_cards = null;
            }

            private void Draw()
            {
                var cam = Camera.main;
                if (cam == null) return;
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
                // the fires light the smoke too (LR2DustLights hands the lamps to its shader)
                if (lit) { LR2.World.LR2DustLights.Hold(under); _holding = true; }
                else if (_holding) { _holding = false; LR2.World.LR2DustLights.Release(); }
                for (int i = 0; i < n; i++)
                {
                    int queue = (int)RenderQueue.Transparent + 13 + Mathf.Min(i, 12) * 2;
                    var c = _order[i];
                    if (c.body.renderQueue != queue) { c.body.renderQueue = queue; c.fire.renderQueue = queue + 1; }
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

            private void Shape(Card c, float t, Vector3 eye)
            {
                var s = c.sheet;
                // the pictures
                float fps = s.Frames / s.Seconds, place;
                int a, b;
                if (c.kind == Kind.Ball)
                {
                    // the first pictures are a grainy ball: the flash covers that moment, so it starts two on
                    place = Mathf.Min(2f + t * c.speed * fps, s.Frames - 1.001f);
                    a = (int)place; b = a + 1;
                }
                else
                {
                    place = c.phase + t * c.speed * fps;
                    a = (int)place % s.Frames; b = (a + 1) % s.Frames;
                }
                float f = place - (int)place;
                float wide = Mathf.Lerp(s.Width[a], s.Width[b], f) * c.scale, high = Mathf.Lerp(s.Height[a], s.Height[b], f) * c.scale;

                // how much is there
                Vector3 flat = eye - c.foot; flat.y = 0f;
                float far = flat.magnitude;
                float body = 1f, fire = 1f;
                Vector3 pivot = c.foot;
                if (c.kind == Kind.Ball)
                {
                    float u = t / c.life;
                    body = 1f - Smooth(0.66f, 1f, u);
                    // late folds still glow: the simulated fire cools sooner than petrol does
                    // white-hot as it bursts out (not under a roof), then the orange folds
                    fire = (1f - Smooth(0.8f, 1f, u)) * (1f + 0.6f * Smooth(0.14f, 0.6f, u) + (c.roof < 1e3f ? -0.45f : 1.4f) * Mathf.Exp(-t / 0.11f));
                    float burst = (1.75f - 0.65f * Mathf.Exp(-t / 0.07f)) * (1f - 0.12f * Smooth(0.3f, 1f, u));
                    wide *= burst; high *= burst;
                    if (s == LR2BlastSheets.Burst)
                    {
                        // the punch of the first moment only: its later pictures lie as a flat dark red veil over the ball
                        body = c.thin * (1f - Smooth(0.25f, 0.65f, u));
                        fire = (1f - (c.thin < 0.5f ? Smooth(0.4f, 0.95f, u) : Smooth(0.25f, 0.8f, u))) * (c.roof < 1e3f ? 0.6f : 1f);
                    }
                    pivot.y += c.rise * t * t * 0.7f + c.rise * t * 0.3f;
                    // near the eye it clears early: the view is free again after about a second
                    float clear = Mathf.Clamp01((far - wide * 0.45f) / Mathf.Max(1f, wide * 0.55f));
                    float end = Mathf.Lerp(0.9f, c.life + 0.5f, clear);
                    float gone = 1f - Smooth(end - 0.55f, end, t);
                    // the fire goes before the smoke: a thin red glow alone would be magenta against the sky
                    body *= gone; fire *= gone * gone;
                }
                else if (c.kind == Kind.Column)
                {
                    float grown = 1f + t * 0.075f;
                    wide *= grown; high *= grown * Mathf.Lerp(0.55f, 1f, Smooth(0f, 2.5f, t));
                    body = Smooth(0f, 0.7f, t) * (1f - Smooth(c.life * 0.4f, c.life, t));
                    body *= Mathf.Lerp(0.3f, 1f, Smooth(2f, 6.5f, far));
                    // the fire under it, dying down to what the puddles give
                    fire = body * Mathf.Lerp(1f, 0.3f, Smooth(1.5f, 7f, t)) * (0.85f + 0.15f * Mathf.Sin(t * 17f));
                    pivot.y += Mathf.Max(0f, t - 3.5f) * 0.4f;
                }
                else
                {
                    float left = 1f - t / c.life;
                    float size = 0.35f + 0.65f * Mathf.Sqrt(left);
                    wide *= size; high *= size * (0.9f + 0.1f * Mathf.Sin(t * 5.3f + c.phase));
                    body = Smooth(0f, 0.25f, t) * Smooth(0f, 0.25f, left);
                    fire = body * (0.9f + 0.1f * Mathf.Sin(t * 23f + c.phase * 3f));
                }

                // turned to the eye; the column and the standing flames stay upright
                Vector3 centre = pivot + Vector3.up * ((0.5f - s.PivotV) * high);
                Vector3 view = centre - eye;
                float distance = view.magnitude;
                view /= Mathf.Max(0.01f, distance);
                Vector3 right = Vector3.Cross(Vector3.up, view);
                right = right.sqrMagnitude > 1e-4f ? right.normalized : Vector3.right;
                Vector3 up = Vector3.Cross(view, right);
                if (c.kind != Kind.Ball) up = Vector3.Normalize(Vector3.Lerp(Vector3.up, up, 0.45f));
                bool mirror = c.mirror;
                if (c.kind == Kind.Column) mirror = Vector3.Dot(right, Vector3.right) * c.wind < 0f;       // the sheet leans to the right
                Vector3 middle = pivot + up * ((0.5f - s.PivotV) * high) + right * ((0.5f - (mirror ? 1f - s.PivotU : s.PivotU)) * wide);
                c.distance = (middle - eye).sqrMagnitude;

                Vector3 toEye = new Vector3(-view.x, 0f, -view.z);
                toEye = toEye.sqrMagnitude > 1e-4f ? toEye.normalized : Vector3.forward;
                float press = c.roof - 0.3f;
                int ca = a % s.Columns, ra = a / s.Columns, cb = b % s.Columns, rb = b / s.Columns;
                float du = 1f / s.Columns, dv = 1f / s.Rows;
                // smoke: both pictures whole in the middle of the step, so it never thins between two
                float wa = body * Mathf.Min(1f, 2f * (1f - f)), wb = body * Mathf.Min(1f, 2f * f);
                float dark = 1f - Mathf.InverseLerp(6000f, 15000f, LR2ParticleLightSync.OpenLux);      // 0 in the golden sun, 1 in a storm
                c.body.SetFloat("_AmbientScale", 1f + dark);
                // under a dark sky soot of its true shade is a hole in the picture: greyer there, so that its folds show.
                // Under a roof it stays dark, and the lamps a metre away must not turn it white
                bool roofed = c.roof < 1e3f;
                float soot = c.soot * (roofed ? 0.75f : 1f + 0.35f * dark);
                c.body.SetColor("_Color", new Color(soot * 1.05f, soot, soot * 0.93f, 1f));
                // once the fire of a ball is out, what still burns below lights its soot: under a dark sky that is all there is
                float later = c.kind == Kind.Ball ? Smooth(0.35f, 0.65f, t / c.life) : 1f;
                c.body.SetFloat("_LampScale", roofed ? 0.008f : c.lamps * (1f + 0.4f * dark) + 0.25f * dark * later);
                Vector3 min = middle, max = middle;
                for (int y = 0; y < Up; y++)
                for (int x = 0; x < Across; x++)
                {
                    float x01 = x / (Across - 1f), y01 = y / (Up - 1f);
                    Vector3 p = middle + right * ((x01 - 0.5f) * wide) + up * ((y01 - 0.5f) * high);
                    if (p.y > press)
                    {
                        // under a ceiling: what would pass through lies flat along it and runs outward and toward the eye
                        float over = p.y - press;
                        p.y = press - Mathf.Min(0.25f, over * 0.06f);
                        p += right * ((x01 - 0.5f) * over * 1.5f) + toEye * (over * 0.5f * Mathf.Min(1f, far / 6f));
                    }
                    min = Vector3.Min(min, p); max = Vector3.Max(max, p);
                    float px = mirror ? 1f - x01 : x01;
                    int i = y * Across + x;
                    c.at[i] = c.at[i + Layer] = c.at[i + Layer * 2] = c.at[i + Layer * 3] = p;
                    c.uv[i] = c.uv[i + Layer * 2] = new Vector2((ca + px) * du, 1f - (ra + 1 - y01) * dv);
                    c.uv[i + Layer] = c.uv[i + Layer * 3] = new Vector2((cb + px) * du, 1f - (rb + 1 - y01) * dv);
                    c.colour[i] = new Color(1f, 1f, 1f, wa);
                    c.colour[i + Layer] = new Color(1f, 1f, 1f, wb);
                    // the light adds up to exactly the mix of the two
                    float la = fire * (1f - f), lb = fire * f;
                    if (c.kind == Kind.Column) { float foot = Mathf.Max(0f, 1f - (1.9f - 0.7f * dark) * y01); foot *= foot * (1f + 2f * dark); la *= foot; lb *= foot; }
                    c.colour[i + Layer * 2] = new Color(la, la, la, la);
                    c.colour[i + Layer * 3] = new Color(lb, lb, lb, lb);
                }
                c.mesh.SetVertices(c.at);
                c.mesh.SetUVs(0, c.uv);
                c.mesh.SetColors(c.colour);
                var bounds = new Bounds();
                bounds.SetMinMax(min, max);
                c.mesh.bounds = bounds;
                if (!c.shown) { c.renderer.enabled = true; c.shown = true; }

                if (c.light != null && c.lumens > 0f && c.kind == Kind.Column)
                {
                    float much = Smooth(0f, 0.4f, t) * Mathf.Lerp(1f, 0.3f, Smooth(1.5f, 7f, t)) * (1f - Smooth(c.life * 0.55f, c.life, t));
                    c.light.enabled = much > 0.01f;
                    c.light.color = new Color(1f, 0.46f, 0.15f);
                    c.light.intensity = c.lumens * much * (0.82f + 0.11f * Mathf.Sin(t * 23f + c.phase) + 0.07f * Mathf.Sin(t * 57f));
                    c.light.transform.position = c.foot + Vector3.up * Mathf.Min(1.7f, Mathf.Max(0.8f, press - c.foot.y - 0.4f)) + toEye * 1.3f;
                }
                else if (c.light != null && c.lumens > 0f)
                {
                    Vector3 lamp = Vector3.Lerp(s.Lamp[a], s.Lamp[b], f);
                    float much = 0.21f * lamp.x + 0.72f * lamp.y + 0.07f * lamp.z;
                    if (much < 0.004f) c.light.enabled = false;
                    else
                    {
                        c.light.enabled = true;
                        c.light.color = Color.Lerp(new Color(1f, 0.52f, 0.2f), new Color(1f, 0.8f, 0.55f), Mathf.Clamp01(much * 2f - 0.8f));
                        c.light.intensity = c.lumens * Mathf.Sqrt(much) * fire * (0.9f + 0.1f * Mathf.Sin(t * 41f));
                        Vector3 where = pivot + Vector3.up * Mathf.Min(high * 0.35f, Mathf.Max(0.8f, press - pivot.y - 0.3f));
                        c.light.transform.position = where + toEye * 0.5f;
                    }
                }
            }
        }
    }
}
