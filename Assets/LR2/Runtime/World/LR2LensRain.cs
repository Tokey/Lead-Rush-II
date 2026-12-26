using LR2.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace LR2.World
{
    /// <summary>
    /// B306 (user 12-18: "the on screen droplets should look real like water falling on windshield instead of whats currently
    /// there"): rain on the lens of the body camera. Drops land where the rain meets the lens, more of them when the view looks
    /// up. Small ones stay and dry. A drop that grows heavy runs down in spurts, takes the drops in its way with it and leaves a
    /// row of beads behind. Under a roof nothing new lands and what is there dries within a few seconds.
    ///
    /// Every drop is drawn as a small lens (shader Hidden/LR2/LensRain): it shows the picture behind it upside down, with a dark
    /// rim and a glint. The pass runs after the post effects, on the finished picture, and before the frame presenter takes that
    /// picture (a custom pass volume with a higher priority runs first) and before the HUD.
    ///
    /// Live play only; automated runs get it with <c>-lr2Look</c> or <c>-lr2LensRain</c>. Off: <c>-lr2NoLensRain</c>. Its numbers
    /// come from an own generator, never from UnityEngine.Random.
    /// </summary>
    public sealed class LR2LensRain : MonoBehaviour
    {
        public const string OffFlag = "-lr2NoLensRain";
        private static bool Fine => LR2LightLook.Drops;
        private const int Max = 176;

        public static LR2LensRain Instance { get; private set; }
        /// <summary>A filmed shot without drops on the lens.</summary>
        public static bool Hidden;
        public static bool Enabled => s_enabled ??= !LR2RunFlags.HasFlag(OffFlag) && SystemInfo.supportsComputeShaders &&
            (!LR2RunFlags.IsAutomatedRun || LR2RunFlags.HasFlag("-lr2LensRain") || LR2RunFlags.HasFlag("-lr2Look"));
            // on by default since 12-19 (B306): the DLSS 5 add-on's in-game captures on Foundry showed the drops working
            // (refraction, rims, glints, running drops); scripted runs get it on request only, like the rest of the new look
        private static bool? s_enabled;
        /// <summary>True while drops are on the lens (the old flat drops of the weather are left out then).</summary>
        public static bool Active => Instance != null && Instance._material != null;
        /// <summary>For checks: drops on the lens now, and how many of them run.</summary>
        public static string Describe() => Instance == null ? "lens rain off"
            : $"lens rain: {Instance._count} drops, {Instance._running} running, landed {Instance._landed}";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { s_enabled = null; Instance = null; }

        public static void Ensure()
        {
            if (Instance != null || !Enabled) return;
            var shader = Shader.Find("Hidden/LR2/LensRain");
            if (shader == null) { s_enabled = false; Debug.Log("[LR2] Lens rain: shader missing, off"); return; }
            var go = new GameObject("[LR2 Lens Rain]");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<LR2LensRain>();
            Instance._material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }

        private struct GpuDrop { public Vector4 place, look; }

        private struct Drop
        {
            public float x, y, r;           // 0..1 of the picture (y up), radius as a share of its height
            public float alpha, seed;
            public float life, age;         // seconds it stays, seconds it has been there
            public float wait, run, speed;  // seconds until it runs, seconds it still runs, shares of the height per second
            public float sway, sinceBead;
            public bool bead;               // left behind by a running drop: small, never runs
            public float tall, pinch;       // its own shape: no two drops on a glass are the same
        }

        private readonly Drop[] _drops = new Drop[Max];
        private readonly GpuDrop[] _gpu = new GpuDrop[Max];
        private int _count, _running, _landed;
        private ComputeBuffer _buffer;
        private Material _material;
        private RenderTexture _copy;
        private CustomPassVolume _volume;
        private System.Random _noise = new System.Random(30618);
        private float _due, _aspect = 16f / 9f;

        private static readonly int IdDrops = Shader.PropertyToID("_LR2Drops"), IdSource = Shader.PropertyToID("_LR2RainSource"),
            IdCopy = Shader.PropertyToID("_LR2RainCopy"), IdSize = Shader.PropertyToID("_LR2RainSize");

        private sealed class Pass : CustomPass
        {
            protected override void Execute(CustomPassContext ctx) { if (Instance != null) Instance.Draw(ctx); }
        }

        private void Awake()
        {
            _buffer = new ComputeBuffer(Max, 32, ComputeBufferType.Structured);
            _volume = gameObject.AddComponent<CustomPassVolume>();
            _volume.isGlobal = true;
            _volume.injectionPoint = CustomPassInjectionPoint.AfterPostProcess;
            _volume.priority = 10f;     // before the frame presenter's picture pass (priority 0): higher runs first
            _volume.customPasses.Add(new Pass { name = "LR2 lens rain", targetColorBuffer = CustomPass.TargetBuffer.None,
                targetDepthBuffer = CustomPass.TargetBuffer.None, clearFlags = ClearFlag.None });
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            _buffer?.Release();
            _buffer = null;
            if (_copy != null) { _copy.Release(); Destroy(_copy); }
            if (_material != null) Destroy(_material);
        }

        private float Rnd(float a, float b) => a + (b - a) * (float)_noise.NextDouble();

        private void Update()
        {
            var weather = WeatherSystem.Instance;
            var cam = Camera.main;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (cam != null && cam.pixelHeight > 0) _aspect = (float)cam.pixelWidth / cam.pixelHeight;
            bool replay = KillcamDirector.IsPlaying;
            float rain = weather != null && !replay ? weather.EffectiveRain : 0f;
            bool open = weather != null && !weather.CameraIndoors;
            // the rain falls onto a lens that looks up, and past one that looks down
            float tilt = cam != null ? Mathf.Clamp01(cam.transform.forward.y * 1.3f + 0.55f) : 0.5f;
            // 12-26: thirty round drops a second stood over every storm picture like soap bubbles in the sky
            float perSecond = open && rain > 0.1f ? Mathf.Lerp(Fine ? 1f : 3f, Fine ? 9f : 30f, Mathf.InverseLerp(0.1f, 1f, rain)) * Mathf.Lerp(0.35f, 1.6f, tilt) : 0f;
            _due += perSecond * dt;
            while (_due >= 1f) { _due -= 1f; Land(); }
            if (perSecond <= 0f) _due = 0f;

            // under a roof, in a replay or after the rain the lens dries: fast at first, the big drops last
            float dry = perSecond > 0f ? 0f : replay ? 6f : 0.55f;
            _running = 0;
            for (int i = _count - 1; i >= 0; i--)
            {
                ref Drop d = ref _drops[i];
                d.age += dt;
                if (dry > 0f) d.alpha -= dt * dry * (d.bead ? 1.6f : 1f) * Mathf.Lerp(1.4f, 0.6f, Mathf.InverseLerp(0.004f, 0.02f, d.r));
                float left = d.life - d.age;
                if (left < 0f || d.alpha <= 0.01f || d.y < -0.08f) { Remove(i); continue; }
                if (left < 1.2f) d.r *= 1f - dt * 0.5f;         // the last of it dries inward
                if (d.bead) continue;

                if (d.run > 0f)
                {
                    _running++;
                    d.run -= dt;
                    float step = d.speed * dt;
                    d.y -= step;
                    d.x += Mathf.Sin(d.seed * 40f + d.y * 55f) * d.sway * step;
                    d.sinceBead += step;
                    if (d.sinceBead > d.r * (Fine ? 4f : 1.5f) && _count < Max - 8)
                    {
                        // what it leaves on the glass: a bead, and the drop is that much smaller
                        d.sinceBead = 0f;
                        float br = d.r * Rnd(0.16f, 0.3f);
                        float bx = d.x + Rnd(-0.25f, 0.25f) * d.r / _aspect, by = d.y + d.r * Rnd(0.9f, 1.3f);
                        d.r = Mathf.Sqrt(Mathf.Max(1e-7f, d.r * d.r - br * br * 0.6f));
                        Add(new Drop { x = bx, y = by, r = br, alpha = d.alpha * 0.9f, seed = Rnd(0f, 1f), life = Fine ? Rnd(0.6f, 2f) : Rnd(2.2f, 5.5f), bead = true, tall = Fine ? Rnd(0.8f, 1.8f) : 1f });
                        d = ref _drops[i];
                    }
                    Gather(i);
                    float stops = Fine ? 0.0030f : 0.0065f;
                    if (d.run <= 0f || d.r < stops) { d.run = 0f; d.wait = d.r < stops ? 1e9f : Rnd(0.15f, Fine ? 0.5f : 1.3f); }
                }
                else if (d.r > (Fine ? 0.0042f : 0.0095f))
                {
                    // heavy enough to run: it waits, lets go, and stops again where the glass holds it
                    d.wait -= dt * Mathf.Lerp(0.6f, 2.2f, Mathf.InverseLerp(Fine ? 0.0042f : 0.0095f, 0.022f, d.r));
                    if (d.wait <= 0f)
                    {
                        d.run = Rnd(0.25f, 0.9f);
                        d.speed = (Fine ? Mathf.Lerp(0.35f, 0.9f, Mathf.InverseLerp(0.0042f, 0.014f, d.r)) : Mathf.Lerp(0.10f, 0.55f, Mathf.InverseLerp(0.0095f, 0.024f, d.r))) * Rnd(0.75f, 1.3f);
                        if (Fine) d.run = Rnd(0.5f, 1.6f);
                        d.life = Mathf.Max(d.life, d.age + 6f);
                    }
                }
            }
            // what running drops took with them: removing it inside the loop moved the last drop into its place, and the loop lost its own
            for (int i = _count - 1; i >= 0; i--) if (_drops[i].alpha <= 0.01f) Remove(i);
            Upload();
        }

        /// <summary>A new drop from the rain. One that lands on a drop joins it.</summary>
        private void Land()
        {
            _landed++;
            float u = Rnd(0f, 1f);
            float r = Fine ? 0.0024f + 0.0062f * u * u : 0.0035f + 0.0115f * u * u * u;       // most are small
            // 12-19 (user: "make water droplet on the screen be less in the middle because it may hamper with vision"): a drop that
            // would land near the crosshair lands elsewhere nine times in ten (inside about a tenth of the screen height, fading out
            // by 0.45), and the few that stay there are smaller. Drops that run down still cross the middle.
            float x = 0f, y = 0f, keep = 1f;
            for (int tries = 0; tries < 6; tries++)
            {
                x = Rnd(0.01f, 0.99f); y = Rnd(0.02f, 1.02f);
                float cx = (x - 0.5f) * _aspect, cy = y - 0.5f;
                keep = Mathf.Lerp(0.1f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.12f, 0.45f, Mathf.Sqrt(cx * cx + cy * cy))));
                if (Rnd(0f, 1f) < keep) break;
            }
            r *= Mathf.Lerp(0.55f, 1f, keep);
            for (int i = 0; i < _count; i++)
            {
                ref Drop o = ref _drops[i];
                if (o.bead) continue;
                float dx = (o.x - x) * _aspect, dy = o.y - y, reach = (o.r + r) * 0.85f;
                if (dx * dx + dy * dy > reach * reach) continue;
                o.r = Mathf.Min(Fine ? 0.014f : 0.03f, Mathf.Sqrt(o.r * o.r + r * r));
                o.alpha = 1f;
                o.life = Mathf.Max(o.life, o.age + Rnd(5f, 11f));
                return;
            }
            var drop = new Drop { x = x, y = y, r = r, alpha = 1f, seed = Rnd(0f, 1f), life = Rnd(5f, 14f), wait = Rnd(0.3f, 2.5f), sway = Rnd(0.15f, 0.6f), tall = 1f };
            if (Fine)
            {
                // most let go at once and slide off; what is too small to run dries soon
                drop.wait = Rnd(0.02f, 0.4f); drop.life = r > 0.0042f ? Rnd(3f, 7f) : Rnd(1f, 3f);
                drop.alpha = Rnd(0.55f, 0.9f); drop.tall = Rnd(0.75f, 1.6f); drop.pinch = Rnd(0f, 0.55f); drop.sway = Rnd(0.2f, 0.8f);
            }
            Add(drop);
        }

        /// <summary>A running drop takes the drops it touches with it. They only go dry here; Update removes them after its loop.</summary>
        private void Gather(int i)
        {
            ref Drop d = ref _drops[i];
            for (int k = _count - 1; k >= 0; k--)
            {
                if (k == i) continue;
                ref Drop o = ref _drops[k];
                if (o.run > 0f || o.alpha <= 0.01f || o.age < 0.25f && o.bead) continue;
                float dx = (o.x - d.x) * _aspect, dy = o.y - d.y;
                if (dy > d.r * 0.4f) continue;              // only what lies in its way
                float reach = (d.r + o.r) * 0.8f;
                if (dx * dx + dy * dy > reach * reach) continue;
                d.r = Mathf.Min(0.03f, Mathf.Sqrt(d.r * d.r + o.r * o.r));
                o.alpha = 0f;
            }
        }

        private void Add(Drop d)
        {
            if (_count >= Max)
            {
                // the oldest bead makes room
                int oldest = -1;
                for (int i = 0; i < _count; i++)
                    if (_drops[i].bead && (oldest < 0 || _drops[i].age > _drops[oldest].age)) oldest = i;
                if (oldest < 0) return;
                Remove(oldest);
            }
            _drops[_count++] = d;
        }

        private void Remove(int i) { _drops[i] = _drops[--_count]; }

        private void Upload()
        {
            for (int i = 0; i < _count; i++)
            {
                ref Drop d = ref _drops[i];
                float moving = d.run > 0f ? Mathf.Clamp01(d.speed / 0.4f) : 0f;
                float fadeIn = Mathf.Clamp01(d.age / 0.05f), fadeOut = Mathf.Clamp01((d.life - d.age) / 0.8f);
                _gpu[i].place = new Vector4(d.x, d.y, d.r, d.tall + 0.55f * moving);
                _gpu[i].look = new Vector4(Mathf.Clamp01(d.alpha) * fadeIn * fadeOut, d.seed, Mathf.Max(moving, d.pinch), d.bead ? 1f : 0f);
            }
            if (_count > 0 && _buffer != null) _buffer.SetData(_gpu, 0, 0, _count);
        }

        private void Draw(CustomPassContext ctx)
        {
            if (_count == 0 || _material == null || _buffer == null) return;
            if (LR2.Game.SideBySideView.Instance != null || Hidden) return;
            var cam = ctx.hdCamera.camera;
            if (cam == null || cam.cameraType != CameraType.Game || cam != Camera.main) return;   // picture runs draw the view into a texture
            int w = cam.pixelWidth, h = cam.pixelHeight;
            if (w < 16 || h < 16) return;
            if (_copy == null || _copy.width != w || _copy.height != h)
            {
                if (_copy != null) { _copy.Release(); Destroy(_copy); }
                _copy = new RenderTexture(w, h, 0, UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat)
                    { name = "LR2 lens rain copy", hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point, useMipMap = false };
                _copy.Create();
            }
            var cmd = ctx.cmd;
            var full = new Rect(0, 0, w, h);
            cmd.SetGlobalVector(IdSize, new Vector4(w, h, 1f / w, 1f / h));
            cmd.SetGlobalTexture(IdSource, ctx.cameraColorBuffer);
            cmd.SetRenderTarget(_copy);
            cmd.SetViewport(full);
            cmd.DrawProcedural(Matrix4x4.identity, _material, 0, MeshTopology.Triangles, 3);
            cmd.SetGlobalTexture(IdCopy, _copy);
            cmd.SetGlobalBuffer(IdDrops, _buffer);
            CoreUtils.SetRenderTarget(cmd, ctx.cameraColorBuffer, ClearFlag.None);
            cmd.SetViewport(full);
            cmd.DrawProcedural(Matrix4x4.identity, _material, 1, MeshTopology.Triangles, 6 * _count);
        }
    }
}
