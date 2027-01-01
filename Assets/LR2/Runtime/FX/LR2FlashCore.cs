using UnityEngine;
using UnityEngine.Rendering;

namespace LR2.FX
{
    /// <summary>
    /// The burning gas right at the muzzle: one hot lump and two smaller ones ahead of it, a different picture, size and turn on
    /// every shot, gone in two or three frames. The flash of the prefab showed from the side as the same thin V each time. One
    /// particle system for every gun in the scene, world space; its own number sequence.
    /// </summary>
    public static class LR2FlashCore
    {
        private static ParticleSystem s_ps, s_star;
        private static readonly System.Random Rnd = new System.Random(5113);

        private static float R(float a, float b) => a + (b - a) * (float)Rnd.NextDouble();

        public static void Emit(Transform muzzle, float size)
        {
            if (muzzle == null) return;
            if (s_ps == null && !Make()) return;      // made again after a change of map
            Vector3 fwd = muzzle.forward, side = muzzle.right, up = muzzle.up;
            Send(muzzle.position + fwd * R(0.03f, 0.06f), R(0.10f, 0.19f) * size, new Color(1f, 0.93f, 0.76f, 1f));
            for (int i = 0; i < 2; i++)
                // small and close to the muzzle: apart from it they read as two orange balls hanging in the air
                Send(muzzle.position + fwd * R(0.045f, 0.075f) + side * R(-0.015f, 0.015f) + up * R(-0.01f, 0.018f), R(0.03f, 0.06f) * size,
                    new Color(1f, 0.62f, 0.28f, 0.8f));
            if (s_star == null || LR2RealFx.FireBall) return;
            // the points of the star: five or six short tongues of unequal length, a new set on every shot
            int points = 5 + Rnd.Next(2);
            float turn = R(0f, 6.283f);
            for (int i = 0; i < points; i++)
            {
                float a = turn + (i + R(-0.3f, 0.3f)) * 6.283f / points;
                Vector3 dir = ((side * Mathf.Cos(a) + up * Mathf.Sin(a)) + fwd * R(0.3f, 1.3f)).normalized;
                float wide = R(0.018f, 0.032f) * size, reach = wide * 1.6f;
                var ep = new ParticleSystem.EmitParams
                {
                    position = muzzle.position + fwd * 0.04f + dir * reach, velocity = dir * 0.05f, startSize = wide, startColor = new Color(1f, 0.8f, 0.48f, 1f),
                    startLifetime = R(0.036f, 0.048f), randomSeed = (uint)Rnd.Next(1, int.MaxValue), applyShapeToPosition = false,
                };
                s_star.Emit(ep, 1);
            }
        }

        private static void Send(Vector3 at, float size, Color color)
        {
            var ep = new ParticleSystem.EmitParams
            {
                position = at, velocity = Vector3.zero, startSize = size, startColor = color, startLifetime = R(0.036f, 0.052f),     // shorter and a frame of 33 ms would never show it
                rotation = R(0f, 360f), randomSeed = (uint)Rnd.Next(1, int.MaxValue), applyShapeToPosition = false,
            };
            s_ps.Emit(ep, 1);
        }

        /// <summary>Soft glows drawn out along their own direction: the points of the star.</summary>
        private static ParticleSystem Star(Material glow)
        {
            var go = new GameObject("[LR2 Flash Star]");
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.useAutoRandomSeed = false;
            ps.randomSeed = 5114u;
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;
            main.maxParticles = 160;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = glow;
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.lengthScale = 3.6f;
            r.velocityScale = 0f;
            r.cameraVelocityScale = 0f;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.maxParticleSize = 0.15f;
            ps.Play();
            return ps;
        }

        private static bool Make()
        {
            var lib = LR2FxLibrary.Instance;
            if (lib == null || lib.fire == null) return false;
            var go = new GameObject("[LR2 Flash Core]");
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.useAutoRandomSeed = false;
            ps.randomSeed = 5113u;
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;
            main.maxParticles = 96;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            LR2FxLibrary.ApplyFlipbook(ps, lib.fireTiles);
            // only the young, white-hot pictures of the sheet, one per lump: played through, a single frame of 33 ms showed
            // the last ones, which are brown smoke
            var sheet = ps.textureSheetAnimation;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0.02f, 0.22f);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = lib.fire;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.maxParticleSize = 0.3f;      // never a wall of light in front of an eye
            ps.Play();
            s_ps = ps;
            if (lib.fireGlow != null) s_star = Star(lib.fireGlow);
            return true;
        }
    }

    /// <summary>
    /// B420 (12-28: "the muzzle and tracers were better before"): the flash as the eye and a camera see it, a large white-hot star
    /// with a warm glow round it, another shape, size and turn on every shot. The flash of the prefab is a few thin shards, and
    /// from the player's eye its front star mostly hid behind the gun. All flashes of the scene are one mesh (one draw) with
    /// pictures made at run time; the light is far above white, so in HDR it stands at the peak of the display. Down the own sight
    /// the star is kept under the aiming mark. Own number sequence.
    /// </summary>
    [DefaultExecutionOrder(910)]    // after the gun is in its final pose
    public sealed class LR2MuzzleStar : MonoBehaviour
    {
        private const int Max = 24, Tiles = 4, Cell = 160, Stars = Tiles * Tiles - 1, Quads = 7;
        private const float Life = 0.046f, FireLife = 0.058f;
        private struct Shot { public Transform muzzle; public float born, size, turn, ads, light; public int tile, frames; public uint seed; }

        private static LR2MuzzleStar s_instance;
        private static readonly System.Random Rnd = new System.Random(6241);
        private static float R(float a, float b) => a + (b - a) * (float)Rnd.NextDouble();

        private readonly Shot[] _shots = new Shot[Max];
        private int _count, _last = -1;
        private readonly Vector3[] _v = new Vector3[Max * Quads * 4];
        private readonly Vector2[] _uv = new Vector2[Max * Quads * 4];
        private readonly Color32[] _c = new Color32[Max * Quads * 4];
        private Mesh _mesh;
        private MeshRenderer _renderer;
        private Material _material;
        private Texture2D _atlas;
        private static Texture2D s_atlas;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_instance = null; }

        public static void Ensure()
        {
            if (s_instance != null) return;
            var lib = LR2FxLibrary.Instance;
            if (lib == null || lib.fireGlow == null) return;
            var go = new GameObject("[LR2 Muzzle Stars]");
            s_instance = go.AddComponent<LR2MuzzleStar>();
            s_instance.Make(lib.fireGlow);
        }

        /// <summary>The camera sits behind the sight of this muzzle. Found from where the muzzle lies (as for the tracers), so it
        /// also holds for the eyes of a replay or a film.</summary>
        public static bool Sighted(Transform muzzle)
        {
            var cam = LR2.Core.LR2Math.CachedMainCamera();
            return cam != null && muzzle != null && Sighted(muzzle, cam.transform);
        }

        private static bool Sighted(Transform muzzle, Transform eye)
        {
            Vector3 rel = muzzle.position - eye.position;
            // straight under the eye: at the hip the muzzle is as near the middle of the view, but a hand to the side
            return rel.sqrMagnitude < 1.6f * 1.6f && Vector3.Dot(muzzle.forward, eye.forward) > 0.99f && Mathf.Abs(Vector3.Dot(rel, eye.right)) < 0.035f && Mathf.Abs(Vector3.Dot(rel, eye.up)) < 0.16f;
        }

        public static void Emit(Transform muzzle, float ads, float scale = 1f, float light = 1f)
        {
            if (muzzle == null) return;
            Ensure();
            if (s_instance != null) s_instance.Add(muzzle, ads, scale, light);
        }

        private void Add(Transform muzzle, float ads, float scale, float light)
        {
            if (_count >= Max) _shots[0] = _shots[--_count];
            int tile = Rnd.Next(Stars);
            if (tile == _last) tile = (tile + 1) % Stars;       // never the same picture twice running
            _last = tile;
            _shots[_count++] = new Shot { muzzle = muzzle, born = Time.time, light = light, seed = (uint)Rnd.Next(1, int.MaxValue), size = R(0.23f, 0.34f) * scale, turn = R(0f, 6.283f), ads = ads, tile = tile };
        }

        private void Make(Material glow)
        {
            // drawn once for the whole run: each map's first gun drew it again, on the main thread
            if (s_atlas == null) s_atlas = LR2RealFx.FireBall ? DrawFire() : Draw();
            _atlas = s_atlas;
            _material = new Material(glow) { name = "LR2 Muzzle Star (runtime)", mainTexture = _atlas };
            _material.SetTexture("_MainTex", _atlas);
            _material.SetColor("_Color", Color.white);
            _material.SetFloat("_Intensity", 26f);
            _material.SetFloat("_SrcBlend", 1f);
            _material.SetFloat("_DstBlend", 1f);
            _material.SetFloat("_PremultiplyAlpha", 0f);
            _material.SetFloat("_LuminanceToAlpha", 0f);
            _material.SetFloat("_Cover", 0f);
            _material.SetFloat("_SoftFade", 0f);
            _material.SetFloat("_ZTest", 4f);
            _mesh = new Mesh { name = "LR2 Muzzle Stars", hideFlags = HideFlags.HideAndDontSave };
            _mesh.MarkDynamic();
            var index = new int[Max * Quads * 6];
            for (int q = 0; q < Max * Quads; q++)
            {
                int i = q * 6, a = q * 4;
                index[i] = a; index[i + 1] = a + 1; index[i + 2] = a + 2; index[i + 3] = a + 2; index[i + 4] = a + 1; index[i + 5] = a + 3;
            }
            _mesh.vertices = _v;
            _mesh.triangles = index;
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 4000f);
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = gameObject.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = _material;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = LightProbeUsage.Off;
            _renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            _renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            _renderer.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.Off;
            _renderer.enabled = false;
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_material != null) Destroy(_material);
            if (s_instance == this) s_instance = null;
        }

        private void OnEnable() => RenderPipelineManager.beginCameraRendering += Face;
        private void OnDisable() => RenderPipelineManager.beginCameraRendering -= Face;

        /// <summary>The flashes grow old, once a frame; drawn in <see cref="Face"/>.</summary>
        private void LateUpdate()
        {
            for (int i = _count - 1; i >= 0; i--)
            {
                ref Shot s = ref _shots[i];
                // at least two pictures, also at a low frame rate
                if (s.muzzle == null || !s.muzzle.gameObject.activeInHierarchy || (Time.time - s.born >= (LR2RealFx.FireBall ? FireLife : Life) && s.frames >= 2)) { _shots[i] = _shots[--_count]; continue; }
                s.frames++;
            }
            _renderer.enabled = _count > 0;
        }

        /// <summary>Turned to the camera that draws now: the player's, a spectator's, the killcam's.</summary>
        private void Face(ScriptableRenderContext context, Camera cam)
        {
            if (_count == 0 || cam == null) return;
            var eye = cam.transform;
            float lux = LR2ParticleLightSync.SceneLux;
            float night = Mathf.InverseLerp(Mathf.Log10(20000f), Mathf.Log10(300f), Mathf.Log10(Mathf.Max(1f, lux)));
            int quads = 0;
            for (int i = _count - 1; i >= 0; i--)
            {
                ref Shot s = ref _shots[i];
                if (s.muzzle == null) continue;
                if (LR2RealFx.FireBall) { Burn(s, eye, night, ref quads); continue; }
                float k = s.frames <= 1 ? 1f : s.frames == 2 ? 0.55f : 0.25f;
                Vector3 at = s.muzzle.position + s.muzzle.forward * 0.09f;
                Vector3 rel = at - eye.position;
                float along = Vector3.Dot(rel, eye.forward), far = rel.magnitude;
                if (along < 0.05f) continue;
                float half = Mathf.Max(s.size * (0.8f + 0.2f * k), far * 0.01f);      // a far one is still a point of light
                bool sighted = far < 1.6f && (s.ads > 0.5f || Sighted(s.muzzle, eye));      // the own gun, seen from behind its sight
                if (far > 1.6f) half *= 1.4f;      // another man's flash, seen from outside: the whole star, larger than the own
                // down the own sight: under the aiming mark, whatever the gun (the mark is in the middle of the view)
                if (sighted) { half = Mathf.Min(half, Mathf.Max(0.02f, (rel - eye.forward * along).magnitude * 0.55f)); k *= 0.4f; }
                Put(quads++, at, eye, half, s.turn + (s.frames > 2 ? 0.15f : 0f), s.tile, k);
                // the warm glow, held small near the eye: from the own gun it lay over the whole view as a yellow veil
                if (!sighted) Put(quads++, at, eye, Mathf.Min(half * 1.6f, far * 0.28f), 0f, Stars, k * Mathf.Lerp(0.03f, 0.08f, night));
            }
            for (int v = quads * 4; v < _v.Length; v++) _v[v] = Vector3.zero;
            _mesh.vertices = _v;
            _mesh.uv = _uv;
            _mesh.colors32 = _c;
            _mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 4000f);
        }

        /// <summary>
        /// One shot as burning gas (real flashes on fast film: a small white glow at the muzzle, then the unburnt gas that catches fire
        /// in the air, a ragged ball of yellow to orange flame that rolls forward, tears and is gone). Round billows of different size
        /// along the bore, each with its own picture and turn: from the side a short fat flame, from behind a ball. Nothing long and
        /// thin, nothing that flies: that is how the eye tells it from a tracer.
        /// </summary>
        private void Burn(in Shot s, Transform eye, float night, ref int quads)
        {
            uint dice = s.seed;
            float Next() { dice = dice * 1664525u + 1013904223u; return (dice >> 8) / 16777216f; }
            Vector3 fwd = s.muzzle.forward, side = s.muzzle.right, up = s.muzzle.up;
            Vector3 rel = s.muzzle.position + fwd * 0.09f - eye.position;
            float along = Vector3.Dot(rel, eye.forward), far = rel.magnitude;
            if (along < 0.05f) return;
            // the muzzle point of the guns lies a little ahead of the metal: seen from outside the fire hung free in the air
            Vector3 mouth = s.muzzle.position - fwd * (far > 1.6f ? 0.10f : 0.03f);
            bool sighted = far < 1.6f && (s.ads > 0.5f || Sighted(s.muzzle, eye));
            int f = Mathf.Min(s.frames, 4);
            float k = (f <= 1 ? 1f : f == 2 ? 0.72f : f == 3 ? 0.34f : 0.16f) * s.light;
            float grown = f <= 1 ? 0.78f : f == 2 ? 1f : f == 3 ? 1.12f : 1.2f;      // the ball swells while it cools
            if (sighted)
            {
                // down the own sight: one small ball under the aiming mark
                float room = Mathf.Max(0.02f, (rel - eye.forward * along).magnitude * 0.55f);
                Put(quads++, s.muzzle.position + fwd * 0.07f, eye, Mathf.Min(s.size * 0.5f * grown, room), s.turn, s.tile, k * 0.08f, 0.3f);
                return;
            }
            float z = Mathf.Max(s.size * (far > 1.6f ? 1.3f : 0.82f), far * 0.011f);
            // against a sunlit yard the fire needs more light of its own to be seen as fire, and so does a far one
            float sun = Mathf.Lerp(2.6f, 1f, night) * (far > 1.6f ? 1.5f : 1f);
            // the white heart, in the first picture only
            Put(quads++, mouth + fwd * (0.03f + z * 0.12f), eye, z * 0.27f, s.turn, s.tile, Mathf.Min(1f, k * (f <= 1 ? 0.7f : 0.07f * sun)), 0f);
            // the billows
            int balls = 4;
            for (int i = 0; i < balls; i++)
            {
                float u = i / (balls - 1f), a = Next() * 6.283f, off = z * (0.08f + 0.14f * Next()) * (0.5f + 0.7f * u);
                float run = z * (0.24f + 0.62f * u) * (0.85f + 0.25f * Next()) * grown;      // near enough to hang together
                float half = z * (0.40f + 0.30f * Next()) * (u > 0.9f ? 0.72f : 1f) * grown;
                Vector3 at = mouth + fwd * run + (side * Mathf.Cos(a) + up * (Mathf.Sin(a) + 0.25f)) * off;
                int tile = (s.tile + 1 + i * 4 + (int)(Next() * 3f)) % Stars;
                Put(quads++, at, eye, half, Next() * 6.283f + f * 0.22f * (Next() - 0.5f), tile, k * sun * Mathf.Lerp(0.05f, 0.034f, u), 0.25f + 0.55f * u + 0.2f * (f - 1));
            }
            Put(quads++, mouth + fwd * z * 0.4f, eye, Mathf.Min(z * 1.5f, far * 0.28f), 0f, Stars, k * Mathf.Lerp(0.02f, 0.03f, night) * (far > 1.6f ? 0.45f : 1f), 0.35f);
        }

        private void Put(int quad, Vector3 at, Transform eye, float half, float turn, int tile, float light, float cooled = 0f)
        {
            Vector3 x = (eye.right * Mathf.Cos(turn) + eye.up * Mathf.Sin(turn)) * half;
            Vector3 y = (eye.up * Mathf.Cos(turn) - eye.right * Mathf.Sin(turn)) * half;
            int a = quad * 4;
            _v[a] = at - x - y; _v[a + 1] = at - x + y; _v[a + 2] = at + x - y; _v[a + 3] = at + x + y;
            float u = (tile % Tiles) / (float)Tiles, w = (tile / Tiles) / (float)Tiles, d = 1f / Tiles;
            _uv[a] = new Vector2(u, w); _uv[a + 1] = new Vector2(u, w + d); _uv[a + 2] = new Vector2(u + d, w); _uv[a + 3] = new Vector2(u + d, w + d);
            byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(light * 255f), 0, 255);
            // gas that has cooled gives less green and hardly any blue: from yellow to a deep orange
            cooled = Mathf.Clamp01(cooled);
            var c = new Color32(b, (byte)(b * Mathf.Lerp(1f, 0.62f, cooled)), (byte)(b * Mathf.Lerp(1f, 0.38f, cooled)), 255);
            _c[a] = c; _c[a + 1] = c; _c[a + 2] = c; _c[a + 3] = c;
        }

        /// <summary>Fifteen balls of burning gas and, in the last place, the soft glow: round lumps run together, the edge torn by
        /// turbulence, folds of darker gas in it. No point and no straight line anywhere.</summary>
        private static Texture2D DrawFire()
        {
            int n = Tiles * Cell;
            var px = new Color32[n * n];
            var lx = new float[7]; var ly = new float[7]; var lr = new float[7];
            for (int tile = 0; tile <= Stars; tile++)
            {
                int lumps = 5 + Rnd.Next(3);
                for (int i = 0; i < lumps; i++)
                {
                    float a = R(0f, 6.283f), d = i == 0 ? 0f : R(0.16f, 0.40f);
                    lx[i] = Mathf.Cos(a) * d; ly[i] = Mathf.Sin(a) * d; lr[i] = i == 0 ? R(0.30f, 0.38f) : R(0.15f, 0.30f);
                }
                float sx = R(0f, 90f), sy = R(0f, 90f);
                int ox = (tile % Tiles) * Cell, oy = (tile / Tiles) * Cell;
                for (int py = 0; py < Cell; py++)
                for (int qx = 0; qx < Cell; qx++)
                {
                    float x = (qx + 0.5f) / Cell * 2f - 1f, y = (py + 0.5f) / Cell * 2f - 1f, r = Mathf.Sqrt(x * x + y * y);
                    Color c = Color.black;
                    if (r < 1f && tile == Stars)
                    {
                        float g = Mathf.Exp(-5f * r * r) * (1f - r);
                        c = new Color(g, g * 0.46f, g * 0.13f, 1f);
                    }
                    else if (r < 1f)
                    {
                        // the gas rolls: the picture is pushed about by a slow and a fast swirl before the lumps are looked up
                        float w1 = Mathf.PerlinNoise(sx + x * 2.1f, sy + y * 2.1f) - 0.5f, w2 = Mathf.PerlinNoise(sx + 40f + x * 2.1f, sy + y * 2.1f) - 0.5f;
                        float w3 = Mathf.PerlinNoise(sx + x * 6.3f, sy + 30f + y * 6.3f) - 0.5f, w4 = Mathf.PerlinNoise(sx + 70f + x * 6.3f, sy + y * 6.3f) - 0.5f;
                        float u = x + w1 * 0.55f + w3 * 0.24f, v = y + w2 * 0.55f + w4 * 0.24f, sum = 0f;
                        for (int i = 0; i < lumps; i++)
                        {
                            float dx = u - lx[i], dy = v - ly[i];
                            sum += Mathf.Exp(-(dx * dx + dy * dy) / (lr[i] * lr[i]));
                        }
                        float grain = Mathf.PerlinNoise(sx + u * 9f, sy + 60f + v * 9f) * 0.6f + Mathf.PerlinNoise(sx + 20f + u * 19f, sy + v * 19f) * 0.4f;
                        float fold = 1f - Mathf.Abs(Mathf.PerlinNoise(sx + 50f + u * 4.5f, sy + 50f + v * 4.5f) * 2f - 1f);      // seams between the billows
                        float body = Mathf.Clamp01((sum * (0.62f + 0.76f * grain) - 0.42f) / 1.05f) * Mathf.Clamp01((1f - r) * 5f);
                        body *= 1f - 0.55f * Mathf.Pow(fold, 5f);
                        float hot = Mathf.Clamp01((body - 0.42f) / 0.5f), e = Mathf.Pow(body, 1.35f);
                        // dark red at the torn edge, orange in the body, yellow-white only where it is thickest
                        c = new Color(e, e * Mathf.Lerp(0.20f, 0.80f, Mathf.Clamp01(body * 0.55f + hot * hot * 0.6f)), e * Mathf.Lerp(0.015f, 0.50f, hot * hot * hot), 1f);
                    }
                    px[(oy + py) * n + ox + qx] = c;
                }
            }
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { name = "LR2 Muzzle Fire", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }

        /// <summary>Fifteen stars and, in the last place, the soft glow. White-yellow in the middle, orange to red at the points.</summary>
        private static Texture2D Draw()
        {
            int n = Tiles * Cell;
            var px = new Color32[n * n];
            var angle = new float[9]; var reach = new float[9]; var wide = new float[9]; var cos = new float[9]; var sin = new float[9];
            var lobe = new float[16];
            for (int tile = 0; tile <= Stars; tile++)
            {
                int points = 5 + Rnd.Next(4);
                float turn = R(0f, 6.283f);
                for (int i = 0; i < points; i++)
                {
                    angle[i] = turn + (i + R(-0.3f, 0.3f)) * 6.283f / points;
                    cos[i] = Mathf.Cos(angle[i]); sin[i] = Mathf.Sin(angle[i]);
                    reach[i] = R(0.45f, 0.97f); wide[i] = R(0.05f, 0.12f);
                }
                for (int i = 0; i < lobe.Length; i++) lobe[i] = R(0.55f, 1.35f);
                int ox = (tile % Tiles) * Cell, oy = (tile / Tiles) * Cell;
                for (int py = 0; py < Cell; py++)
                for (int qx = 0; qx < Cell; qx++)
                {
                    float x = (qx + 0.5f) / Cell * 2f - 1f, y = (py + 0.5f) / Cell * 2f - 1f, r = Mathf.Sqrt(x * x + y * y);
                    Color c = Color.black;
                    if (r < 1f && tile == Stars)
                    {
                        float g = Mathf.Exp(-5f * r * r) * (1f - r);
                        c = new Color(g, g * 0.52f, g * 0.17f, 1f);
                    }
                    else if (r < 1f)
                    {
                        float at = (Mathf.Atan2(y, x) / 6.2832f + 0.5f) * lobe.Length;
                        int i0 = (int)at % lobe.Length;
                        float ragged = Mathf.Lerp(lobe[i0], lobe[(i0 + 1) % lobe.Length], at - (int)at);
                        float core = Mathf.Exp(-r * r / (0.022f * ragged * ragged));
                        float body = 0.5f * Mathf.Exp(-Mathf.Pow(r / (0.27f * ragged), 4f));
                        float ray = 0f;
                        for (int i = 0; i < points; i++)
                        {
                            float a = x * cos[i] + y * sin[i];
                            if (a <= 0f || a >= reach[i]) continue;
                            float left = 1f - a / reach[i], d = (y * cos[i] - x * sin[i]) / (wide[i] * (0.15f + left));
                            ray = Mathf.Max(ray, Mathf.Exp(-d * d) * Mathf.Pow(left, 0.6f));
                        }
                        // burning gas and not a drawn star: it comes in lumps, more so away from the middle
                        float gas = Mathf.PerlinNoise(tile * 7.3f + x * 6.5f, y * 6.5f) * 0.65f + Mathf.PerlinNoise(x * 17f, tile * 3.1f + y * 17f) * 0.35f;
                        float broken = Mathf.Lerp(1f, Mathf.Clamp01((gas - 0.25f) * 2.4f) * 1.25f, Mathf.Clamp01((r - 0.08f) * 3f));
                        float v = Mathf.Clamp01(Mathf.Max(core, Mathf.Max(body, ray * 0.75f) * broken));
                        float e = Mathf.Pow(v, 1.6f);
                        float hot = Mathf.Clamp01((v - 0.45f) / 0.5f);
                        // the points orange to red, only the middle white: far above white all three channels would clip to one yellow
                        c = new Color(e, e * Mathf.Lerp(0.17f, 0.86f, hot * hot), e * Mathf.Lerp(0.012f, 0.62f, hot * hot * hot), 1f);
                    }
                    px[(oy + py) * n + ox + qx] = c;
                }
            }
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { name = "LR2 Muzzle Stars", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }
    }
}
